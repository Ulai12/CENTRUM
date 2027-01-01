using Centrum.Mods;
using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using System.Globalization;
using System.Runtime.InteropServices;
using Windows.UI;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.System;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;
using Velopack;
using Velopack.Exceptions;
using Velopack.Sources;
using Windows.Graphics;
using WinRT.Interop;

namespace Centrum;

public sealed partial class MainWindow : Window
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunRegistryValueName = "CENTRUM";
    private const string LegacyRunRegistryValueName = "Centrum";
    private const string StartupApprovedRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const int SW_HIDE = 0, SW_MINIMIZE = 6, SW_RESTORE = 9;

    private readonly WindowEngine _engine;
    private readonly nint _hwnd;
    private readonly WindowEngine.SubclassProc _subclass;
    private readonly DispatcherQueueTimer _windowRefreshTimer;
    private readonly DispatcherQueueTimer _overviewRefreshTimer;
    private readonly DispatcherQueueTimer _trayHideTimer;
    private readonly HashSet<Button> _motionButtons = new();
    private readonly Dictionary<string, ModDetailsWindow> _modDetailsWindows = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _windowOperationGate = new(1, 1);
    private readonly ThemeSettings _themeSettings;
    private volatile bool _isClosing;

    private List<DetectedWindowRow> _allDetectedWindows = new();
    private DetectedWindowRow? _selectedWindow;
    private string _customSizeEditorProcess = string.Empty;
    private WindowEngine.TargetWindowInfo? _currentTarget;
    private EventWaitHandle? _activateEvent;
    private RegisteredWaitHandle? _activateWaitHandle;
    private nint _trayIcon;
    private bool _trayIconAdded;
    private bool _auto;
    private bool _allowExit;
    private bool _hasHandledLaunch;
    private bool _isHiddenToTray;
    private bool _updateInProgress;
    private bool _windowRefreshInProgress;
    private bool _overviewRefreshInProgress;
    private bool _isInitializing = true;
    private bool? _compactNavigation;
    private int _appliedBackdropIndex = -1;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _nativeModsTimer;
    private bool _nativeReconcileInProgress;
    private TrayFlyoutWindow? _trayFlyout;
    private string _currentPageTag = "overview";
    private bool _languageInitialized;
    private bool _useEnglish;

    public MainWindow()
    {
        InitializeComponent();
        InitializeLanguagePreference();
        LanguageSelector.SelectionChanged += LanguageSelector_SelectionChanged;
        Root.Loaded += (_, _) => AttachButtonMotion(Root);
        AppNavigation.Loaded += (_, _) => InitializeNavigationShell();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        _hwnd = WindowNative.GetWindowHandle(this);
        _themeSettings = ThemeSettings.CreateForWindowId(Win32Interop.GetWindowIdFromWindow(_hwnd));
        _themeSettings.Changed += ThemeSettings_Changed;
        _engine = new WindowEngine(_hwnd, SetStatus);
        BuildModsCatalog();
        RunStartupGitHubMods();
        if (!ModCoreBridge.IsAvailable)
            ModPackageStatusText.Text = "Astuce : vous pouvez ajouter des projets GitHub ou importer des DLL x64 directement.";

        InitializeWindowSize();
        // Positionner la fenêtre avant Activate() : l’utilisateur ne voit jamais son déplacement initial.
        if (_engine.CenterMainOnLaunch && !_engine.StartMinimizedToTray)
            _engine.CenterMainWindow();
        LoadPreferencesIntoUi();
        string displayVersion = GetDisplayVersion();
        AppVersionBadge.Text = displayVersion;
        AboutVersionText.Text = $"CENTRUM · Version {displayVersion} · .NET {Environment.Version.Major}";

        _isInitializing = false;

        Root.SizeChanged += (_, _) => UpdateResponsiveLayout(PageHost.ActualWidth);
        Root.ActualThemeChanged += (_, _) => OnActualThemeChanged();
        PageHost.SizeChanged += (_, e) => UpdateResponsiveLayout(e.NewSize.Width);
        UpdateResponsiveLayout(PageHost.ActualWidth);

        ApplyTitleBarTheme();
        _subclass = WindowProc;
        Native.SetWindowSubclass(_hwnd, _subclass, 1, 0);

        _windowRefreshTimer = DispatcherQueue.CreateTimer();
        _windowRefreshTimer.Interval = TimeSpan.FromSeconds(4);
        _windowRefreshTimer.Tick += async (_, _) => await RefreshOpenWindowsAsync();

        _overviewRefreshTimer = DispatcherQueue.CreateTimer();
        _overviewRefreshTimer.Interval = TimeSpan.FromSeconds(3);
        _overviewRefreshTimer.Tick += async (_, _) => await RefreshOverviewMetricsAsync();

        _trayHideTimer = DispatcherQueue.CreateTimer();
        _trayHideTimer.Interval = TimeSpan.FromMilliseconds(320);
        _trayHideTimer.Tick += (_, _) =>
        {
            _trayHideTimer.Stop();
            if (_isHiddenToTray)
                ShowWindow(_hwnd, SW_HIDE);
        };

        _engine.RegisterHotkeys();
        _engine.HotkeyTriggered += OnHotkeyTriggered;
        RefreshShortcutUi();
        StartSingleInstanceListener();

        _engine.AutomaticStateChanged += OnAutomaticStateChanged;
        _engine.ForegroundWindowChanged += OnForegroundWindowChanged;
        _engine.WindowCentered += OnWindowCentered;

        AppNavigation.SelectionChanged += Navigation_SelectionChanged;

        BuildRulesList();
        AddTrayIcon();
        UpdateAutoUi(_auto, updateStatus: false);
        UpdatePolicyHint();

        if (_engine.AutoOnLaunch)
            SetAutomatic(true);

        Activated += (_, _) =>
        {
            // Traiter uniquement la première activation : éviter les rafraîchissements
            // concurrents lors d'une restauration ou d'un simple retour au premier plan.
            if (_hasHandledLaunch) return;
            _hasHandledLaunch = true;

            if (_engine.StartMinimizedToTray)
            {
                _overviewRefreshTimer.Stop();
                HideToTray();
                SetStatus("CENTRUM a démarré dans la zone de notification.");
                return;
            }

            _ = Task.Run(_engine.PrimeForegroundTarget);
            if (OverviewPage.Visibility == Visibility.Visible)
            {
                _overviewRefreshTimer.Start();
                _ = RefreshOverviewMetricsAsync();
            }
        };

        _nativeModsTimer = DispatcherQueue.CreateTimer();
        _nativeModsTimer.Interval = TimeSpan.FromSeconds(2);
        _nativeModsTimer.Tick += async (_, _) => await ReconcileNativeModsAsync(refreshUi: ModsPage.Visibility == Visibility.Visible);
        if (NativeModManager.HasEnabledNativeMods())
        {
            _nativeModsTimer.Start();
            _ = ReconcileNativeModsAsync(refreshUi: false);
        }

        Closed += (_, _) =>
        {
            _isClosing = true;
            _themeSettings.Changed -= ThemeSettings_Changed;
            _windowRefreshTimer.Stop();
            _overviewRefreshTimer.Stop();
            _trayHideTimer.Stop();
            _nativeModsTimer.Stop();
            NativeModManager.EjectAll();
            _activateWaitHandle?.Unregister(null);
            _activateEvent?.Dispose();
            RemoveTrayIcon();
            _engine.Dispose();
            Native.RemoveWindowSubclass(_hwnd, _subclass, 1);
        };
    }

    private void InitializeWindowSize()
    {
        try
        {
            var windowId = Win32Interop.GetWindowIdFromWindow(_hwnd);
            var appWindow = AppWindow.GetFromWindowId(windowId);
            var workArea = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Nearest).WorkArea;

            uint dpi = Native.GetDpiForWindow(_hwnd);
            double scale = dpi >= 96 ? dpi / 96.0 : 1.0;

            // Dimensionner en pixels logiques (DIPs) pour conserver un affichage identique à 100 %, 125 % et 150 %.
            int desiredWidth = (int)Math.Round(1080 * scale);
            int desiredHeight = (int)Math.Round(640 * scale);

            int width = Math.Min(desiredWidth, Math.Max(320, workArea.Width - 32));
            int height = Math.Min(desiredHeight, Math.Max(260, workArea.Height - 32));
            appWindow.Resize(new SizeInt32(width, height));
        }
        catch
        {
            // Keep a safe default window size if display metrics are unavailable.
            try
            {
                AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(_hwnd))
                    .Resize(new SizeInt32(1080, 640));
            }
            catch
            {
                // Keep the framework's default size if AppWindow sizing is unavailable.
            }
        }

        ApplyWindowIcon();
    }

    private void ApplyWindowIcon()
    {
        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Centrum.ico");
        if (!File.Exists(iconPath))
        {
            SetStatus("L’icône de CENTRUM est introuvable dans le dossier Assets.");
            return;
        }

        try
        {
            var appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(_hwnd));
            appWindow.SetIcon(iconPath);
        }
        catch (Exception exception)
        {
            SetStatus($"Impossible d’appliquer l’icône de CENTRUM : {exception.Message}");
        }
    }

    private void LoadPreferencesIntoUi()
    {
        ThemeSelector.SelectedIndex = _engine.ThemeIndex;
        ApplyRequestedTheme(_engine.ThemeIndex);
        BackdropSelector.SelectedIndex = _engine.BackdropIndex;
        ApplyBackdrop(_engine.BackdropIndex);

        MotionEnabledToggle.IsOn = _engine.AnimationsEnabled;
        WindowMotionToggle.IsOn = _engine.WindowMotionEnabled;

        AutoPolicySelector.SelectedIndex = (int)_engine.AutoPolicy;
        MonitorModeSelector.SelectedIndex = (int)_engine.MonitorMode;
        SkipFullscreenToggle.IsOn = _engine.SkipFullscreenWindows;
        RestoreMaximizedToggle.IsOn = _engine.RestoreMaximizedOnManualCenter;
        AutoDelaySlider.Value = _engine.AutoDelayMs;
        UpdateAutoDelayText(_engine.AutoDelayMs);

        CenterMainOnLaunchToggle.IsOn = _engine.CenterMainOnLaunch;
        AutoOnLaunchToggle.IsOn = _engine.AutoOnLaunch;
        StartMinimizedToggle.IsOn = _engine.StartMinimizedToTray;
        MinimizeToTrayToggle.IsOn = _engine.MinimizeToTrayOnClose;
        bool runAtStartup = IsStartupEnabled();
        if (runAtStartup)
            RefreshStartupPathIfStale();
        StartWithWindowsToggle.IsOn = runAtStartup;
    }

    private void ThemeSettings_Changed(ThemeSettings sender, object args)
    {
        DispatcherQueue.TryEnqueue(OnActualThemeChanged);
    }

    private void OnActualThemeChanged()
    {
        ApplyTitleBarTheme();
        ApplyBackdrop(_engine.BackdropIndex);
        BuildRulesList();
        ApplyWindowSearchFilter();
        UpdateAutoUi(_auto, updateStatus: false);
        RefreshShortcutUi();
        foreach (var win in _modDetailsWindows.Values)
            win.UpdateTheme(Root.ActualTheme);
    }

    private void ApplyRequestedTheme(int index)
    {
        ElementTheme theme = index switch
        {
            0 => ElementTheme.Dark,
            1 => ElementTheme.Light,
            _ => ElementTheme.Default
        };

        // Appliquer le thème explicitement à la navigation, au contenu et à la barre supérieure
        // évite les écarts de thème entre les zones natives de la fenêtre.
        Root.RequestedTheme = theme;
        AppNavigation.RequestedTheme = theme;
        PageHost.RequestedTheme = theme;
        AppTitleBar.RequestedTheme = theme;
    }

    private bool ApplyBackdrop(int index, bool force = false)
    {
        if (!force && _appliedBackdropIndex == index && SystemBackdrop is not null)
            return true;

        try
        {
            bool useAcrylic = index == 2;
            if (useAcrylic && !DesktopAcrylicController.IsSupported())
            {
                SetStatus("Acrylique n’est pas pris en charge sur cette session Windows.");
                return false;
            }
            if (!useAcrylic && !MicaController.IsSupported())
            {
                SetStatus("Mica n’est pas pris en charge sur cette session Windows.");
                return false;
            }

            SystemBackdrop = index switch
            {
                1 => new MicaBackdrop { Kind = MicaKind.BaseAlt },
                2 => new DesktopAcrylicBackdrop(),
                _ => new MicaBackdrop { Kind = MicaKind.Base }
            };
            _appliedBackdropIndex = index;
            return true;
        }
        catch (Exception exception)
        {
            SetStatus($"Impossible d’appliquer ce matériau de fenêtre : {exception.Message}");
            return false;
        }
    }

    private void BackdropSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || BackdropSelector.SelectedIndex < 0) return;
        _engine.BackdropIndex = BackdropSelector.SelectedIndex;
        bool applied = ApplyBackdrop(_engine.BackdropIndex, force: true);
        SetStatus(applied
            ? (_engine.SettingsSaved ? "Matériau de fenêtre enregistré." : "Matériau appliqué, mais non enregistré.")
            : "Le matériau demandé n’a pas pu être appliqué.");
    }

    private void HideToTray()
    {
        if (_isHiddenToTray) return;
        _isHiddenToTray = true;

        // Laisser Windows exécuter sa vraie animation de réduction vers le bouton CENTRUM
        // dans la barre des tâches, puis masquer la fenêtre sans casser cette transition.
        _trayHideTimer.Stop();
        ShowWindow(_hwnd, SW_MINIMIZE);
        _trayHideTimer.Start();
    }

    private void MotionEnabledToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _engine.AnimationsEnabled = MotionEnabledToggle.IsOn;
        if (!_engine.AnimationsEnabled)
        {
            foreach (Button button in _motionButtons)
                MotionSystem.ResetButtonMotion(button);
        }
        MotionSystem.PlayPageTransition(PageHost, _engine.AnimationsEnabled);
        SetStatus(_engine.SettingsSaved
            ? (_engine.AnimationsEnabled ? "Animations de l’interface activées." : "Animations de l’interface désactivées.")
            : "Le réglage des animations est appliqué, mais n’a pas pu être enregistré.");
    }

    private void WindowMotionToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _engine.WindowMotionEnabled = WindowMotionToggle.IsOn;
        SetStatus(_engine.SettingsSaved
            ? (_engine.WindowMotionEnabled
                ? "Window Motion activé : les opérations de CENTRUM sont animées."
                : "Window Motion désactivé : placement instantané des fenêtres.")
            : "Le réglage Window Motion est appliqué, mais n’a pas pu être enregistré.");
    }

    private Brush ResolveThemeBrush(string key)
    {
        string themeKey = _themeSettings.HighContrast
            ? "HighContrast"
            : Root.ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        if (Application.Current.Resources.ThemeDictionaries.TryGetValue(themeKey, out object? dictObj) &&
            dictObj is ResourceDictionary dict &&
            dict.TryGetValue(key, out object? brushObj) &&
            brushObj is Brush brush)
        {
            return brush;
        }
        return (Brush)Application.Current.Resources[key];
    }

    private void InitializeNavigationShell()
    {
        // Conserver le volet en L ouvert et les libellés visibles dès l'ouverture.
        bool compactNavigation = Root.ActualWidth > 0 && Root.ActualWidth < 740;
        _compactNavigation = compactNavigation;
        AppNavigation.PaneDisplayMode = compactNavigation
            ? NavigationViewPaneDisplayMode.LeftCompact
            : NavigationViewPaneDisplayMode.Left;
        AppNavigation.IsPaneToggleButtonVisible = !compactNavigation;
        AppNavigation.IsPaneOpen = !compactNavigation;
        AppNavigation.UpdateLayout();
        if (PageHost.ActualWidth > 0)
            UpdateResponsiveLayout(PageHost.ActualWidth);
    }

    private void UpdateResponsiveLayout(double windowWidth)
    {
        if (windowWidth <= 0)
            return;

        bool compactNavigation = Root.ActualWidth > 0 && Root.ActualWidth < 740;
        if (Root.ActualWidth > 0 && _compactNavigation != compactNavigation)
        {
            _compactNavigation = compactNavigation;
            AppNavigation.PaneDisplayMode = compactNavigation
                ? NavigationViewPaneDisplayMode.LeftCompact
                : NavigationViewPaneDisplayMode.Left;
            AppNavigation.IsPaneToggleButtonVisible = !compactNavigation;
            AppNavigation.IsPaneOpen = !compactNavigation;
        }

        // Adapter la structure à la largeur réellement disponible après la navigation.
        bool compactLayout = windowWidth < 600;
        bool compactActions = windowWidth < 460;
        bool centerAllActionsStacked = windowWidth < 720;
        bool twoQuickCols = windowWidth >= 760;
        bool stackSettingsControls = windowWidth < 600;

        ConfigureGridChild(HeroAutoBadge, compactLayout);
        HeroAutoBadge.HorizontalAlignment = compactLayout ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        CenterAllHeading.Orientation = compactLayout ? Orientation.Vertical : Orientation.Horizontal;
        SelectedWindowHeaderActions.Orientation = compactLayout ? Orientation.Vertical : Orientation.Horizontal;
        SelectedWindowHeaderActions.HorizontalAlignment = compactLayout ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        foreach (var child in SelectedWindowHeaderActions.Children)
            if (child is FrameworkElement element)
                element.HorizontalAlignment = compactLayout ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        ConfigureGridChild(SelectedWindowHeaderActions, compactLayout);
        CustomSizeActions.Orientation = compactActions ? Orientation.Vertical : Orientation.Horizontal;
        CustomSizeActions.HorizontalAlignment = compactActions ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        foreach (var child in CustomSizeActions.Children)
            if (child is FrameworkElement element)
                element.HorizontalAlignment = compactActions ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        ConfigureGridChild(CustomHeightColumn, compactLayout);
        ConfigureSettingControl(ThemeSelector, stackSettingsControls);
        ConfigureSettingControl(BackdropSelector, stackSettingsControls);
        ConfigureSettingControl(MotionEnabledToggle, stackSettingsControls);
        ConfigureSettingControl(WindowMotionToggle, stackSettingsControls);
        ConfigureSettingControl(MonitorModeSelector, stackSettingsControls);
        ConfigureSettingControl(SkipFullscreenToggle, stackSettingsControls);
        ConfigureSettingControl(RestoreMaximizedToggle, stackSettingsControls);
        ConfigureSettingControl(StartWithWindowsToggle, stackSettingsControls);
        ConfigureSettingControl(StartMinimizedToggle, stackSettingsControls);
        ConfigureSettingControl(CenterMainOnLaunchToggle, stackSettingsControls);
        ConfigureSettingControl(AutoOnLaunchToggle, stackSettingsControls);
        ConfigureSettingControl(MinimizeToTrayToggle, stackSettingsControls);

        AboutActionsLayout.Orientation = compactActions ? Orientation.Vertical : Orientation.Horizontal;
        AboutActionsLayout.HorizontalAlignment = compactActions ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        foreach (var child in AboutActionsLayout.Children)
            if (child is FrameworkElement element)
                element.HorizontalAlignment = compactActions ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        Grid.SetRow(AboutActionsLayout, stackSettingsControls ? 1 : 0);
        Grid.SetColumn(AboutActionsLayout, stackSettingsControls ? 0 : 1);
        Grid.SetColumnSpan(AboutActionsLayout, stackSettingsControls ? 2 : 1);
        Grid.SetRow(AboutStorageNote, stackSettingsControls ? 2 : 1);
        QuickActionsGrid.ColumnDefinitions[1].Width = twoQuickCols ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        QuickActionsGrid.ColumnSpacing = twoQuickCols ? 14 : 0;
        Grid.SetColumn(AutoCard, twoQuickCols ? 1 : 0);
        Grid.SetRow(AutoCard, twoQuickCols ? 0 : 1);
        Grid.SetRow(CenterAllCard, twoQuickCols ? 1 : 2);
        Grid.SetColumn(CenterAllCard, 0);
        Grid.SetColumnSpan(CenterAllCard, twoQuickCols ? 2 : 1);

        CenterQuickActions.Orientation = compactActions ? Orientation.Vertical : Orientation.Horizontal;
        CenterQuickActions.HorizontalAlignment = compactActions ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        foreach (var child in CenterQuickActions.Children)
            if (child is FrameworkElement element)
                element.HorizontalAlignment = compactActions ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;

        CenterAllActions.Orientation = compactActions ? Orientation.Vertical : Orientation.Horizontal;
        CenterAllActions.HorizontalAlignment = compactActions ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        foreach (var child in CenterAllActions.Children)
            if (child is FrameworkElement element)
                element.HorizontalAlignment = compactActions ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        Grid.SetRow(CenterAllActions, centerAllActionsStacked ? 1 : 0);
        Grid.SetColumn(CenterAllActions, centerAllActionsStacked ? 1 : 2);
        Grid.SetColumnSpan(CenterAllActions, centerAllActionsStacked ? 2 : 1);
        CenterAllLayout.ColumnDefinitions[2].Width = centerAllActionsStacked
            ? new GridLength(0)
            : GridLength.Auto;
        CenterAllLayout.ColumnSpacing = compactActions ? 10 : 16;
        OverviewStatusBar.Margin = new Thickness(compactLayout ? 18 : 32, 10, compactLayout ? 18 : 32, 16);

        bool twoSummaryCols = windowWidth >= 680;
        SummaryGrid.ColumnDefinitions[1].Width = twoSummaryCols ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        SummaryGrid.ColumnSpacing = twoSummaryCols ? 14 : 0;
        Grid.SetColumn(SummaryShortcutsCard, twoSummaryCols ? 1 : 0);
        Grid.SetRow(SummaryShortcutsCard, twoSummaryCols ? 0 : 1);

        AutoPolicyLayout.ColumnDefinitions[1].Width = compactLayout
            ? new GridLength(0)
            : GridLength.Auto;
        AutoPolicyLayout.ColumnSpacing = compactLayout ? 0 : 18;
        AutoPolicySelector.MinWidth = compactLayout ? 0 : 280;
        AutoPolicySelector.HorizontalAlignment = compactLayout ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        Grid.SetRow(AutoPolicySelector, compactLayout ? 1 : 0);
        Grid.SetColumn(AutoPolicySelector, compactLayout ? 0 : 1);
        Grid.SetColumnSpan(AutoPolicySelector, compactLayout ? 2 : 1);

        ManualRuleLayout.ColumnSpacing = compactLayout ? 8 : 10;
        ManualRuleBehavior.MinWidth = compactLayout ? 0 : 175;
        ManualRuleBehavior.HorizontalAlignment = HorizontalAlignment.Stretch;
        AddManualRuleBtn.MinWidth = compactLayout ? 0 : 96;
        Grid.SetRow(ManualProcessBox, 0);
        Grid.SetColumn(ManualProcessBox, 0);
        Grid.SetColumnSpan(ManualProcessBox, compactLayout ? 3 : 1);
        Grid.SetRow(ManualRuleBehavior, compactLayout ? 1 : 0);
        Grid.SetColumn(ManualRuleBehavior, compactLayout ? 0 : 1);
        Grid.SetRow(AddManualRuleBtn, compactLayout ? 1 : 0);
        Grid.SetColumn(AddManualRuleBtn, compactLayout ? 1 : 2);
        Grid.SetColumnSpan(AddManualRuleBtn, compactLayout ? 2 : 1);
        AddManualRuleBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        SelectedWindowActions.Orientation = compactLayout ? Orientation.Vertical : Orientation.Horizontal;
        SelectedWindowActions.HorizontalAlignment = compactLayout ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;

        ShortcutsHeaderLayout.ColumnDefinitions[1].Width = compactLayout
            ? new GridLength(0)
            : GridLength.Auto;
        ShortcutsHeaderLayout.ColumnSpacing = compactLayout ? 0 : 14;
        Grid.SetRow(ShortcutPageActions, compactLayout ? 1 : 0);
        Grid.SetColumn(ShortcutPageActions, compactLayout ? 0 : 1);
        Grid.SetColumnSpan(ShortcutPageActions, compactLayout ? 2 : 1);
        ShortcutPageActions.Orientation = compactActions ? Orientation.Vertical : Orientation.Horizontal;
        ShortcutPageActions.HorizontalAlignment = compactLayout ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        foreach (var child in ShortcutPageActions.Children)
        {
            if (child is FrameworkElement element)
                element.HorizontalAlignment = HorizontalAlignment.Left;
        }

        bool compactShortcuts = windowWidth < 700;
        ConfigureHotkeyRow(CenterHotkeyRow, CenterHotkeyDescription, compactShortcuts);
        ConfigureHotkeyRow(AutoHotkeyRow, AutoHotkeyDescription, compactShortcuts);
        ConfigureHotkeyRow(CenterAllHotkeyRow, CenterAllHotkeyDescription, compactShortcuts);
        ConfigureHotkeyRow(NextMonitorHotkeyRow, NextMonitorHotkeyDescription, compactShortcuts);

        AutoDelayLayout.ColumnSpacing = compactLayout ? 0 : 18;
        AutoDelayLayout.ColumnDefinitions[1].Width = compactLayout
            ? new GridLength(1, GridUnitType.Star)
            : new GridLength(220);
        Grid.SetRow(AutoDelaySlider, compactLayout ? 1 : 0);
        Grid.SetColumn(AutoDelaySlider, compactLayout ? 0 : 1);
        Grid.SetColumnSpan(AutoDelaySlider, compactLayout ? 2 : 1);

        double horizontalPadding = compactLayout ? 18 : 32;
        double topPadding = compactLayout ? 16 : 20;
        Thickness pagePadding = new(horizontalPadding, topPadding, horizontalPadding, 20);
        OverviewContent.Padding = pagePadding;
        RulesContent.Padding = pagePadding;
        ShortcutsContent.Padding = pagePadding;
        SettingsContent.Padding = pagePadding;
        CreditsContent.Padding = pagePadding;
        ChangeLogContent.Padding = pagePadding;
        CreditsLinks.Orientation = compactLayout ? Orientation.Vertical : Orientation.Horizontal;
    }

    private static void ConfigureGridChild(FrameworkElement child, bool stacked)
    {
        if (VisualTreeHelper.GetParent(child) is not Grid parent)
            return;

        while (parent.RowDefinitions.Count < 2)
            parent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        if (parent.ColumnDefinitions.Count < 2)
            return;

        parent.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        parent.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : GridLength.Auto;
        Grid.SetRow(child, stacked ? 1 : 0);
        Grid.SetColumn(child, stacked ? 0 : 1);
        Grid.SetColumnSpan(child, stacked ? 2 : 1);
        child.HorizontalAlignment = stacked ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
    }

    private static void ConfigureSettingControl(FrameworkElement control, bool stacked)
    {
        if (VisualTreeHelper.GetParent(control) is not Grid row || row.ColumnDefinitions.Count < 2)
            return;

        while (row.RowDefinitions.Count < 2)
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        row.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        row.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : GridLength.Auto;
        Grid.SetRow(control, stacked ? 1 : 0);
        Grid.SetColumn(control, stacked ? 0 : 1);
        Grid.SetColumnSpan(control, stacked ? 2 : 1);
        if (control is ComboBox comboBox)
            comboBox.MinWidth = stacked ? 0 : comboBox.Name == "MonitorModeSelector" ? 220 : 170;

        control.HorizontalAlignment = stacked
            ? control is ComboBox ? HorizontalAlignment.Stretch : HorizontalAlignment.Left
            : HorizontalAlignment.Right;
    }

    private static void ConfigureHotkeyRow(Grid row, StackPanel description, bool stacked)
    {
        while (row.RowDefinitions.Count < 4)
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        row.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        for (int column = 1; column < row.ColumnDefinitions.Count; column++)
            row.ColumnDefinitions[column].Width = stacked ? new GridLength(0) : GridLength.Auto;

        row.ColumnSpacing = stacked ? 8 : 12;
        Grid.SetColumn(description, 0);
        Grid.SetColumnSpan(description, stacked ? row.ColumnDefinitions.Count : 1);
        Grid.SetRow(description, 0);

        foreach (var child in row.Children)
        {
            if (child is not FrameworkElement element || ReferenceEquals(element, description))
                continue;

            int originalColumn = row.Children.IndexOf(child);
            if (stacked)
            {
                Grid.SetColumn(element, 0);
                Grid.SetRow(element, Math.Clamp(originalColumn, 1, 3));
                Grid.SetColumnSpan(element, 1);
                element.HorizontalAlignment = HorizontalAlignment.Left;
            }
            else
            {
                Grid.SetColumn(element, originalColumn);
                Grid.SetRow(element, 0);
                Grid.SetColumnSpan(element, 1);
                element.HorizontalAlignment = HorizontalAlignment.Left;
            }
        }
    }

    private void ApplyTitleBarTheme()
    {
        if (!AppWindowTitleBar.IsCustomizationSupported()) return;

        try
        {
            var titleBar = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(_hwnd)).TitleBar;
            if (_themeSettings.HighContrast)
            {
                // Rendre à Windows le contrôle des couleurs système en mode de contraste élevé.
                titleBar.ResetToDefault();
                titleBar.ExtendsContentIntoTitleBar = true;
                titleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
                titleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
                return;
            }

            bool dark = Root.ActualTheme == ElementTheme.Dark;
            var foreground = dark ? Colors.White : Colors.DarkSlateGray;
            var inactiveForeground = dark
                ? Windows.UI.Color.FromArgb(255, 174, 184, 198)
                : Windows.UI.Color.FromArgb(255, 86, 97, 116);
            var transparent = Windows.UI.Color.FromArgb(0, 0, 0, 0);
            var hover = dark
                ? Windows.UI.Color.FromArgb(255, 54, 61, 74)
                : Windows.UI.Color.FromArgb(255, 226, 232, 241);
            var pressed = dark
                ? Windows.UI.Color.FromArgb(255, 69, 77, 91)
                : Windows.UI.Color.FromArgb(255, 210, 218, 230);

            titleBar.ExtendsContentIntoTitleBar = true;
            titleBar.PreferredTheme = dark ? TitleBarTheme.Dark : TitleBarTheme.Light;
            titleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
            titleBar.BackgroundColor = transparent;
            titleBar.InactiveBackgroundColor = transparent;
            titleBar.ForegroundColor = foreground;
            titleBar.InactiveForegroundColor = inactiveForeground;
            titleBar.ButtonBackgroundColor = transparent;
            titleBar.ButtonInactiveBackgroundColor = transparent;
            titleBar.ButtonForegroundColor = foreground;
            titleBar.ButtonInactiveForegroundColor = inactiveForeground;
            titleBar.ButtonHoverBackgroundColor = hover;
            titleBar.ButtonHoverForegroundColor = foreground;
            titleBar.ButtonPressedBackgroundColor = pressed;
            titleBar.ButtonPressedForegroundColor = foreground;
        }
        catch
        {
            // Keep the operating system's native title bar colors if customization is unavailable.
        }
    }

    private void AttachButtonMotion(DependencyObject parent)
    {
        int childCount = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < childCount; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is Button button && button.Tag?.ToString() != "NoMotion" && _motionButtons.Add(button))
                MotionSystem.AttachButtonMotion(button, () => _engine.AnimationsEnabled);

            AttachButtonMotion(child);
        }
    }

    private void InitializeLanguagePreference()
    {
        try
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Centrum");
            string preferencePath = Path.Combine(directory, "language.txt");
            _useEnglish = File.Exists(preferencePath) &&
                string.Equals(File.ReadAllText(preferencePath).Trim(), "en", StringComparison.OrdinalIgnoreCase);
            LanguageSelector.SelectedIndex = _useEnglish ? 1 : 0;
        }
        catch
        {
            _useEnglish = false;
            LanguageSelector.SelectedIndex = 0;
        }

        LocalizationService.Apply(Root, _useEnglish);
        _languageInitialized = true;
    }

    private void LanguageSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_languageInitialized)
            return;

        _useEnglish = LanguageSelector.SelectedIndex == 1;
        try
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Centrum");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "language.txt"), _useEnglish ? "en" : "fr");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Unable to save CENTRUM language preference: {ex.Message}");
        }

        LocalizationService.Apply(Root, _useEnglish);
    }

    private void Navigation_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        string page = (args.SelectedItem as NavigationViewItem)?.Tag?.ToString() ?? "overview";
        if (page == "toggle_auto")
        {
            SetAutomatic(!_auto);
            SelectNavigationTag(_currentPageTag);
            return;
        }
        _currentPageTag = page;
        OverviewPage.Visibility = page == "overview" ? Visibility.Visible : Visibility.Collapsed;
        RulesPage.Visibility = page == "rules" ? Visibility.Visible : Visibility.Collapsed;
        ShortcutsPage.Visibility = page == "shortcuts" ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = page == "settings" ? Visibility.Visible : Visibility.Collapsed;
        CreditsPage.Visibility = page == "credits" ? Visibility.Visible : Visibility.Collapsed;
        ChangeLogPage.Visibility = page == "changelog" ? Visibility.Visible : Visibility.Collapsed;
        ModsPage.Visibility = page == "mods" ? Visibility.Visible : Visibility.Collapsed;

        MotionSystem.PlayPageTransition(PageHost, _engine.AnimationsEnabled);

        if (page == "rules")
        {
            BuildRulesList();
            _windowRefreshTimer.Start();
            _ = RefreshOpenWindowsAsync();
        }
        else
        {
            _windowRefreshTimer.Stop();
        }

        if (page == "overview")
        {
            _overviewRefreshTimer.Start();
            _ = RefreshOverviewMetricsAsync();
        }
        else
        {
            _overviewRefreshTimer.Stop();
        }

        if (page == "mods")
        {
            _ = RefreshModInfrastructureStatusAsync();
        }

        // Les éléments construits dynamiquement doivent recevoir la langue active eux aussi.
        LocalizationService.Apply(Root, _useEnglish);
    }

    private void BuildModsCatalog()
    {
        ModsCatalogList.Children.Clear();
        bool coreAvailable = ModCoreBridge.IsAvailable;
        ModCoreStatusText.Text = coreAvailable
            ? "Bibliothèque chargée · ABI compatible"
            : "Bibliothèque native absente ou incompatible";
        if (ModCatalog.LoadErrors.Count > 0)
            ModCoreStatusText.Text += $" · {ModCatalog.LoadErrors.Count} fiche(s) ignorée(s)";
        SetBadgeState(
            ModCoreBadge,
            ModCoreBadgeText,
            coreAvailable ? "Prêt" : "Absent",
            coreAvailable ? "SuccessPillBrush" : "WarningPillBrush",
            coreAvailable ? "SuccessTextBrush" : "WarningTextBrush");

        IReadOnlyList<ModManifest> manifests = ModCatalog.All;
        ModsCatalogCountText.Text = manifests.Count == 1
            ? "1 mod référencé"
            : $"{manifests.Count} mods référencés";

        string search = ModsSearchBox?.Text?.Trim() ?? string.Empty;
        var items = manifests
            .Where(manifest => string.IsNullOrEmpty(search)
                || manifest.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || manifest.Summary.Contains(search, StringComparison.OrdinalIgnoreCase)
                || manifest.Publisher.Contains(search, StringComparison.OrdinalIgnoreCase)
                || manifest.Id.Contains(search, StringComparison.OrdinalIgnoreCase))
            .ToList();

        for (int index = 0; index < items.Count; index++)
        {
            ModManifest manifest = items[index];
            var grid = new Grid { ColumnSpacing = 16, RowSpacing = 12 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(10),
                Background = ResolveThemeBrush("BrandSoftBrush"),
                VerticalAlignment = VerticalAlignment.Top,
                Child = new FontIcon
                {
                    Glyph = "\uE8A7",
                    FontSize = 20,
                    Foreground = ResolveThemeBrush("AccentTextBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            grid.Children.Add(icon);

            var details = new StackPanel { Spacing = 8 };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            titleRow.Children.Add(new TextBlock
            {
                Text = manifest.Name,
                FontSize = 16,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = ResolveThemeBrush("PageTextBrush"),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            });
            titleRow.Children.Add(CreatePillBadge(
                manifest.ExecutionModel.ToDisplayText(),
                "BrandSoftBrush",
                "AccentTextBrush"));
            titleRow.Children.Add(CreatePillBadge(
                "Catalogue",
                "NeutralPillBrush",
                "SecondaryTextBrush"));
            details.Children.Add(titleRow);

            details.Children.Add(new TextBlock
            {
                Text = manifest.Summary,
                FontSize = 13,
                Foreground = ResolveThemeBrush("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap
            });

            var metadata = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            metadata.Children.Add(CreateMetadataChip("Version", manifest.Version));
            metadata.Children.Add(CreateMetadataChip("Licence", manifest.License));
            details.Children.Add(metadata);

            details.Children.Add(new TextBlock
            {
                Text = $"Source : {manifest.Publisher} · {manifest.DistributionSummary}",
                FontSize = 11,
                Foreground = ResolveThemeBrush("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(details, 1);
            grid.Children.Add(details);

            var catalogActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center
            };

            bool isCatalogInstalled = GitHubModManager.IsInstalled(manifest.Id);
            if (isCatalogInstalled)
            {
                titleRow.Children.Add(CreatePillBadge(
                    "Installé",
                    "SuccessPillBrush",
                    "SuccessTextBrush"));
            }

            if (GitHubModManager.TryParseRepo(manifest.RepositoryUrl, out _))
            {
                var installCatalogButton = new Button
                {
                    Content = isCatalogInstalled ? "Mettre à jour" : "Installer"
                };
                if (!isCatalogInstalled && Application.Current.Resources.TryGetValue("AccentButtonStyle", out var accentStyle) && accentStyle is Style style)
                    installCatalogButton.Style = style;
                installCatalogButton.Click += async (_, _) => await InstallCatalogModAsync(manifest);
                catalogActions.Children.Add(installCatalogButton);
            }

            var detailsButton = new Button
            {
                Content = "Détails du mod",
                VerticalAlignment = VerticalAlignment.Center
            };
            detailsButton.Click += (_, _) => OpenModDetails(manifest);
            catalogActions.Children.Add(detailsButton);
            Grid.SetColumn(catalogActions, 2);
            grid.Children.Add(catalogActions);

            ModsCatalogList.Children.Add(new Border
            {
                Style = Application.Current.Resources["CentrumCardStyle"] as Style,
                Child = grid
            });
        }

        RefreshInstalledMods();
    }

    private Border CreatePillBadge(string text, string backgroundKey, string foregroundKey)
    {
        return new Border
        {
            Background = ResolveThemeBrush(backgroundKey),
            CornerRadius = new CornerRadius(99),
            Padding = new Thickness(9, 2, 9, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = ResolveThemeBrush(foregroundKey)
            }
        };
    }

    private Border CreateMetadataChip(string label, string value)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11,
            Foreground = ResolveThemeBrush("SecondaryTextBrush")
        });
        panel.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = ResolveThemeBrush("PageTextBrush")
        });
        return new Border
        {
            Background = ResolveThemeBrush("StatusSurfaceBrush"),
            BorderBrush = ResolveThemeBrush("CardStrokeBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 3, 8, 3),
            Child = panel
        };
    }

    private Border CreateEmptyModsCard(string title, string subtitle)
    {
        var row = new Grid { ColumnSpacing = 14 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        row.Children.Add(new Border
        {
            Width = 38,
            Height = 38,
            CornerRadius = new CornerRadius(10),
            Background = ResolveThemeBrush("StatusSurfaceBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new FontIcon
            {
                Glyph = "\uE7B8",
                FontSize = 17,
                Foreground = ResolveThemeBrush("SecondaryTextBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });

        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 14,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = ResolveThemeBrush("PageTextBrush")
        });
        text.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontSize = 12,
            Foreground = ResolveThemeBrush("SecondaryTextBrush"),
            TextWrapping = TextWrapping.Wrap
        });
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        return new Border
        {
            Style = Application.Current.Resources["CentrumCardStyle"] as Style,
            Child = row
        };
    }

    private void SetBadgeState(Border badge, TextBlock label, string text, string backgroundKey, string foregroundKey)
    {
        badge.Background = ResolveThemeBrush(backgroundKey);
        label.Foreground = ResolveThemeBrush(foregroundKey);
        label.Text = text;
    }


    private void RefreshInstalledMods()
    {
        InstalledModsList.Children.Clear();

        string installRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CENTRUM",
            "Mods");

        if (!Directory.Exists(installRoot))
        {
            InstalledModsList.Children.Add(CreateEmptyModsCard(
                "Aucun package installé",
                "Importez un package .zip validé par SHA-256 pour l’ajouter ici."));
            return;
        }

        int displayed = 0;
        string search = ModsSearchBox?.Text?.Trim() ?? string.Empty;

        foreach (NativeModDescriptor nativeMod in NativeModManager.LoadInstalledMods(installRoot))
        {
            if (!string.IsNullOrEmpty(search)
                && !nativeMod.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                && !nativeMod.Summary.Contains(search, StringComparison.OrdinalIgnoreCase)
                && !nativeMod.Publisher.Contains(search, StringComparison.OrdinalIgnoreCase)
                && !nativeMod.Id.Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            bool isEnabled = ModLifecycleStore.IsEnabled(nativeMod.Id);
            NativeModRuntimeState runtime = NativeModManager.GetRuntimeState(nativeMod.Id);
            bool isInjected = isEnabled && runtime.ActiveInjections.Count > 0;

            var cardGrid = new Grid { ColumnSpacing = 14 };
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            cardGrid.Children.Add(new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(10),
                Background = ResolveThemeBrush("BrandSoftBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new FontIcon
                {
                    Glyph = "\uE756",
                    FontSize = 18,
                    Foreground = ResolveThemeBrush("AccentTextBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });

            var infoStack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            var headerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            headerRow.Children.Add(new TextBlock
            {
                Text = nativeMod.Name,
                FontSize = 15,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = ResolveThemeBrush("PageTextBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
            headerRow.Children.Add(CreatePillBadge(
                isInjected ? $"Injecté ({runtime.ActiveInjections.Count})" : (isEnabled ? "En attente" : "En pause"),
                isInjected ? "SuccessPillBrush" : "NeutralPillBrush",
                isInjected ? "SuccessTextBrush" : "SecondaryTextBrush"));
            headerRow.Children.Add(CreatePillBadge(
                "DLL x64",
                "BrandSoftBrush",
                "AccentTextBrush"));
            infoStack.Children.Add(headerRow);

            infoStack.Children.Add(new TextBlock
            {
                Text = $"v{nativeMod.Version} · {nativeMod.Publisher} · Cibles : {string.Join(", ", nativeMod.TargetProcesses)}",
                FontSize = 11,
                Foreground = ResolveThemeBrush("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            infoStack.Children.Add(new TextBlock
            {
                Text = runtime.LastStatus,
                FontSize = 11,
                Foreground = ResolveThemeBrush("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(infoStack, 1);
            cardGrid.Children.Add(infoStack);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center
            };

            var toggle = new ToggleSwitch
            {
                IsOn = isEnabled,
                OnContent = "Activé",
                OffContent = "Pause",
                MinWidth = 0,
                VerticalAlignment = VerticalAlignment.Center
            };
            toggle.Toggled += async (_, _) =>
            {
                try
                {
                    ModLifecycleStore.SetEnabled(nativeMod.Id, toggle.IsOn);
                    if (toggle.IsOn && !_nativeModsTimer.IsRunning)
                        _nativeModsTimer.Start();
                    await ReconcileNativeModsAsync(refreshUi: true);
                    ModPackageStatusText.Text = toggle.IsOn
                        ? $"{nativeMod.Name} activé — injection synchronisée."
                        : $"{nativeMod.Name} mis en pause — DLL déchargée.";
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
                {
                    ModPackageStatusText.Text = $"Impossible de modifier l’état de {nativeMod.Name} : {exception.Message}";
                }
            };
            actions.Children.Add(toggle);

            if (!string.IsNullOrWhiteSpace(nativeMod.SourceRelativePath))
            {
                var editCodeButton = new Button { Content = "Éditer le code" };
                editCodeButton.Click += async (_, _) => await OpenModCodeEditorAsync(nativeMod);
                actions.Children.Add(editCodeButton);
            }

            var detailsBtn = new Button { Content = "Détails" };
            detailsBtn.Click += (_, _) => OpenNativeModDetails(nativeMod);
            actions.Children.Add(detailsBtn);

            var settingsButton = new Button { Content = "Paramètres" };
            settingsButton.Click += async (_, _) => await OpenNativeModSettingsAsync(nativeMod);
            actions.Children.Add(settingsButton);

            var injectButton = new Button
            {
                Content = "Injecter",
                IsEnabled = isEnabled
            };
            if (isEnabled && Application.Current.Resources.TryGetValue("AccentButtonStyle", out var nAccent) && nAccent is Style nStyle)
                injectButton.Style = nStyle;
            injectButton.Click += async (_, _) =>
            {
                await ReconcileNativeModsAsync(refreshUi: true);
                ModPackageStatusText.Text = NativeModManager.GetRuntimeState(nativeMod.Id).LastStatus;
            };
            actions.Children.Add(injectButton);

            var removeButton = new Button { Content = "Retirer" };
            removeButton.Click += async (_, _) =>
            {
                NativeModManager.EjectMod(nativeMod.Id);
                await RemoveInstalledModAsync(nativeMod.Id, nativeMod.Name);
            };
            actions.Children.Add(removeButton);

            Grid.SetColumn(actions, 2);
            cardGrid.Children.Add(actions);

            InstalledModsList.Children.Add(new Border
            {
                Style = Application.Current.Resources["CentrumCardStyle"] as Style,
                Child = cardGrid
            });
            displayed++;
        }

        foreach (GitHubModDescriptor ghMod in GitHubModManager.LoadInstalledMods(installRoot))
        {
            if (!string.IsNullOrEmpty(search)
                && !ghMod.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                && !ghMod.Summary.Contains(search, StringComparison.OrdinalIgnoreCase)
                && !ghMod.Publisher.Contains(search, StringComparison.OrdinalIgnoreCase)
                && !ghMod.Id.Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            bool isEnabled = ModLifecycleStore.IsEnabled(ghMod.Id);

            var cardGrid = new Grid { ColumnSpacing = 14 };
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            cardGrid.Children.Add(new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(10),
                Background = ResolveThemeBrush("BrandSoftBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new FontIcon
                {
                    Glyph = "\uE756",
                    FontSize = 18,
                    Foreground = ResolveThemeBrush("AccentTextBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });

            var infoStack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            var headerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            headerRow.Children.Add(new TextBlock
            {
                Text = ghMod.Name,
                FontSize = 15,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = ResolveThemeBrush("PageTextBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
            headerRow.Children.Add(CreatePillBadge(
                isEnabled ? "Activé" : "En pause",
                isEnabled ? "SuccessPillBrush" : "NeutralPillBrush",
                isEnabled ? "SuccessTextBrush" : "SecondaryTextBrush"));
            headerRow.Children.Add(CreatePillBadge(
                "GitHub",
                "BrandSoftBrush",
                "AccentTextBrush"));
            if (ghMod.RunAtStartup)
            {
                headerRow.Children.Add(CreatePillBadge(
                    "Démarrage auto",
                    "NeutralPillBrush",
                    "SecondaryTextBrush"));
            }
            infoStack.Children.Add(headerRow);

            infoStack.Children.Add(new TextBlock
            {
                Text = $"v{ghMod.Version} · {ghMod.Publisher} · {ghMod.ExecutableRelativePath}",
                FontSize = 11,
                Foreground = ResolveThemeBrush("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            if (!string.IsNullOrWhiteSpace(ghMod.Summary))
            {
                infoStack.Children.Add(new TextBlock
                {
                    Text = ghMod.Summary,
                    FontSize = 11,
                    Foreground = ResolveThemeBrush("SecondaryTextBrush"),
                    TextWrapping = TextWrapping.Wrap,
                    MaxLines = 2,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            Grid.SetColumn(infoStack, 1);
            cardGrid.Children.Add(infoStack);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center
            };

            var toggle = new ToggleSwitch
            {
                IsOn = isEnabled,
                OnContent = "Activé",
                OffContent = "Pause",
                MinWidth = 0,
                VerticalAlignment = VerticalAlignment.Center
            };
            toggle.Toggled += (_, _) =>
            {
                try
                {
                    ModLifecycleStore.SetEnabled(ghMod.Id, toggle.IsOn);
                    ModPackageStatusText.Text = toggle.IsOn
                        ? $"{ghMod.Name} activé."
                        : $"{ghMod.Name} mis en pause.";
                    RefreshInstalledMods();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
                {
                    ModPackageStatusText.Text = $"Impossible de modifier l’état de {ghMod.Name} : {exception.Message}";
                }
            };
            actions.Children.Add(toggle);

            var detailsBtn = new Button { Content = "Détails" };
            detailsBtn.Click += (_, _) => OpenGitHubModDetails(ghMod);
            actions.Children.Add(detailsBtn);

            var settingsButton = new Button
            {
                Content = "Paramètres"
            };
            settingsButton.Click += async (_, _) => await OpenGitHubModSettingsAsync(ghMod);
            actions.Children.Add(settingsButton);

            var launchButton = new Button
            {
                Content = "Lancer",
                IsEnabled = isEnabled
            };
            if (isEnabled && Application.Current.Resources.TryGetValue("AccentButtonStyle", out var ghAccent) && ghAccent is Style ghStyle)
                launchButton.Style = ghStyle;
            launchButton.Click += (_, _) =>
            {
                GitHubModLaunchResult launchResult = GitHubModManager.LaunchMod(installRoot, ghMod);
                ModPackageStatusText.Text = launchResult.Message;
            };
            actions.Children.Add(launchButton);

            var removeButton = new Button { Content = "Retirer" };
            removeButton.Click += async (_, _) => await RemoveInstalledModAsync(ghMod.Id, ghMod.Name);
            actions.Children.Add(removeButton);

            Grid.SetColumn(actions, 2);
            cardGrid.Children.Add(actions);

            InstalledModsList.Children.Add(new Border
            {
                Style = Application.Current.Resources["CentrumCardStyle"] as Style,
                Child = cardGrid
            });
            displayed++;
        }

        foreach (string directory in Directory.EnumerateDirectories(installRoot))
        {
            try
            {
                FileAttributes attributes = File.GetAttributes(directory);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    continue;

                string manifestPath = Path.Combine(directory, "manifest.json");
                var manifestInfo = new FileInfo(manifestPath);
                if (!manifestInfo.Exists || manifestInfo.Length is <= 0 or > 1_048_576)
                    continue;

                string json = File.ReadAllText(manifestPath);
                ModCoreValidationResult validation = ModCoreBridge.ValidateManifestJson(json);
                if (!validation.IsAvailable || !validation.IsValid)
                    continue;

                using JsonDocument document = JsonDocument.Parse(json);
                JsonElement root = document.RootElement;
                string id = root.GetProperty("id").GetString() ?? string.Empty;
                string name = root.GetProperty("name").GetString() ?? id;
                string version = root.GetProperty("version").GetString() ?? "Version inconnue";
                string executionModel = root.GetProperty("executionModel").GetString() ?? string.Empty;
                bool isTool = string.Equals(executionModel, "tool", StringComparison.Ordinal);

                if (!string.Equals(id, Path.GetFileName(directory), StringComparison.OrdinalIgnoreCase))
                    continue;

                bool isEnabled = false;
                try
                {
                    isEnabled = ModLifecycleStore.IsEnabled(id);
                }
                catch (InvalidDataException exception)
                {
                    ModPackageStatusText.Text = $"État local des mods illisible : {exception.Message}";
                }

                var cardGrid = new Grid { ColumnSpacing = 14 };
                cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                cardGrid.Children.Add(new Border
                {
                    Width = 40,
                    Height = 40,
                    CornerRadius = new CornerRadius(10),
                    Background = ResolveThemeBrush("BrandSoftBrush"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new FontIcon
                    {
                        Glyph = isTool ? "\uE7C1" : "\uE756",
                        FontSize = 18,
                        Foreground = ResolveThemeBrush("AccentTextBrush"),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                });

                var infoStack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
                var headerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                headerRow.Children.Add(new TextBlock
                {
                    Text = name,
                    FontSize = 15,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = ResolveThemeBrush("PageTextBrush"),
                    VerticalAlignment = VerticalAlignment.Center
                });
                headerRow.Children.Add(CreatePillBadge(
                    isEnabled ? "Autorisé" : "En pause",
                    isEnabled ? "SuccessPillBrush" : "NeutralPillBrush",
                    isEnabled ? "SuccessTextBrush" : "SecondaryTextBrush"));
                headerRow.Children.Add(CreatePillBadge(
                    isTool ? "Tool" : executionModel,
                    "BrandSoftBrush",
                    "AccentTextBrush"));
                infoStack.Children.Add(headerRow);

                infoStack.Children.Add(new TextBlock
                {
                    Text = $"{id} · v{version}",
                    FontSize = 11,
                    Foreground = ResolveThemeBrush("SecondaryTextBrush"),
                    TextWrapping = TextWrapping.Wrap
                });
                infoStack.Children.Add(new TextBlock
                {
                    Text = isTool
                        ? "Tool déclaratif : seules les actions show_message validées par CENTRUM sont interprétées."
                        : $"Modèle {executionModel} : exécution non prise en charge dans cette version.",
                    FontSize = 11,
                    Foreground = ResolveThemeBrush("SecondaryTextBrush"),
                    TextWrapping = TextWrapping.Wrap
                });
                Grid.SetColumn(infoStack, 1);
                cardGrid.Children.Add(infoStack);

                var actions = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    VerticalAlignment = VerticalAlignment.Center
                };

                if (isTool)
                {
                    var toggleButton = new Button
                    {
                        Content = isEnabled ? "Mettre en pause" : "Autoriser"
                    };
                    toggleButton.Click += (_, _) =>
                    {
                        try
                        {
                            ModLifecycleStore.SetEnabled(id, !isEnabled);
                            ModPackageStatusText.Text = !isEnabled
                                ? $"Autorisation enregistrée pour {name}."
                                : $"Tool mis en pause : {name}.";
                            RefreshInstalledMods();
                        }
                        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                            or InvalidDataException or ArgumentException)
                        {
                            ModPackageStatusText.Text = $"Impossible d’enregistrer l’état de {name} : {exception.Message}";
                        }
                    };
                    actions.Children.Add(toggleButton);

                    var runButton = new Button
                    {
                        Content = "Exécuter",
                        IsEnabled = isEnabled
                    };
                    if (isEnabled && Application.Current.Resources.TryGetValue("AccentButtonStyle", out var accentStyle) && accentStyle is Style style)
                        runButton.Style = style;
                    runButton.Click += async (_, _) => await RunInstalledToolAsync(id, name);
                    actions.Children.Add(runButton);
                }

                var removeButton = new Button { Content = "Retirer" };
                removeButton.Click += async (_, _) => await RemoveInstalledModAsync(id, name);

                actions.Children.Add(removeButton);
                Grid.SetColumn(actions, 2);
                cardGrid.Children.Add(actions);

                var card = new Border
                {
                    Style = Application.Current.Resources["CentrumCardStyle"] as Style,
                    Child = cardGrid
                };
                InstalledModsList.Children.Add(card);
                displayed++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                or JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException)
            {
                // Un dossier incomplet ou un manifeste illisible ne doit pas bloquer les autres packages.
            }
        }

        if (displayed == 0)
        {
            InstalledModsList.Children.Add(CreateEmptyModsCard(
                "Aucun package valide détecté",
                "Importez un package .zip valide. Les dossiers incomplets ou manifestes invalides sont ignorés."));
        }
    }

    private async Task RunInstalledToolAsync(string id, string name)
    {
        try
        {
            if (!ModLifecycleStore.IsEnabled(id))
            {
                ModPackageStatusText.Text = $"Le package {name} est en pause. Autorise-le avant de l’exécuter.";
                return;
            }

            string installRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CENTRUM",
                "Mods");

            ModPackageStatusText.Text = $"Vérification et préparation du Tool {name}…";
            IReadOnlyList<ModToolRunner.ModToolAction> actions = await Task.Run(
                () => ModToolRunner.LoadActions(installRoot, id));

            foreach (ModToolRunner.ModToolAction action in actions)
            {
                var dialog = new ContentDialog
                {
                    Title = action.Title,
                    Content = action.Message,
                    CloseButtonText = "Fermer",
                    XamlRoot = Root.XamlRoot
                };
                await dialog.ShowAsync();
            }

            ModPackageStatusText.Text = $"Tool exécuté par le moteur déclaratif CENTRUM : {name}.";
        }
        catch (Exception exception)
        {
            ModPackageStatusText.Text = $"Exécution Tool refusée ou interrompue : {exception.Message}";
        }
    }

    private async Task RemoveInstalledModAsync(string id, string name)
    {
        var dialog = new ContentDialog
        {
            Title = "Retirer ce package ?",
            Content = $"« {name} » sera déplacé hors du dossier actif vers le dossier .removed. Les fichiers ne seront pas supprimés définitivement et aucun code ne sera exécuté.",
            PrimaryButtonText = "Retirer",
            CloseButtonText = "Annuler",
            XamlRoot = Root.XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        string installRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CENTRUM",
            "Mods");

        try
        {
            ModPackageInstallButton.IsEnabled = false;
            ModPackageStatusText.Text = $"Retrait sécurisé de {name}…";
            string archivePath = await Task.Run(() => ModLifecycleStore.RemovePackage(installRoot, id));
            ModPackageStatusText.Text = $"Package retiré du dossier actif. Copie conservée dans : {archivePath}";
            BuildModsCatalog();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            ModPackageStatusText.Text = $"Retrait refusé ou interrompu : {exception.Message}";
        }
        finally
        {
            ModPackageInstallButton.IsEnabled = true;
        }
    }

    private void RunStartupGitHubMods()
    {
        string installRoot = GitHubModManager.GetInstallRoot();
        foreach (GitHubModDescriptor mod in GitHubModManager.LoadInstalledMods(installRoot))
        {
            if (mod.RunAtStartup && ModLifecycleStore.IsEnabled(mod.Id))
                _ = GitHubModManager.LaunchMod(installRoot, mod);
        }
    }

    private async Task InstallCatalogModAsync(ModManifest manifest)
    {
        if (!GitHubModManager.TryParseRepo(manifest.RepositoryUrl, out GitHubRepoId? repoId) || repoId is null)
        {
            ModPackageStatusText.Text = $"Dépôt GitHub invalide pour {manifest.Name}.";
            return;
        }

        AddGitHubModButton.IsEnabled = false;
        ModPackageStatusText.Text = $"Récupération de la dernière release GitHub de {manifest.Name}…";
        try
        {
            GitHubReleaseInfo release = await GitHubModManager.FetchLatestReleaseAsync(repoId);
            GitHubReleaseAsset selected = release.Assets[0];
            ModPackageStatusText.Text = $"Téléchargement et installation de {selected.Name}…";
            GitHubInstallOutcome outcome = await GitHubModManager.InstallReleaseAssetAsync(release, selected, manifest);
            if (outcome.ExecutableMod is { } installed)
            {
                ModPackageStatusText.Text = $"{installed.Name} v{installed.Version} installé ({installed.ExecutableRelativePath}).";
            }
            else if (outcome.NativeMod is { } nativeMod)
            {
                ModPackageStatusText.Text = $"{nativeMod.Name} v{nativeMod.Version} installé en mod DLL x64 ({nativeMod.DllRelativePath}).";
                if (!_nativeModsTimer.IsRunning) _nativeModsTimer.Start();
                await ReconcileNativeModsAsync(refreshUi: false);
            }
            BuildModsCatalog();
        }
        catch (Exception ex)
        {
            ModPackageStatusText.Text = $"Installation impossible pour {manifest.Name} : {ex.Message}";
        }
        finally
        {
            AddGitHubModButton.IsEnabled = true;
        }
    }

    private async void AddGitHubMod_Click(object sender, RoutedEventArgs e)
    {
        var repoBox = new TextBox
        {
            PlaceholderText = "https://github.com/utilisateur/projet ou utilisateur/projet",
            Header = "Dépôt GitHub (avec Release .exe ou .zip)"
        };
        var hint = new TextBlock
        {
            Text = "CENTRUM récupère la dernière release publiée sur GitHub, vérifie le SHA-256 et rend l’exécutable lançable et configurable ici.",
            FontSize = 12,
            Foreground = ResolveThemeBrush("SecondaryTextBrush"),
            TextWrapping = TextWrapping.Wrap
        };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(repoBox);
        panel.Children.Add(hint);

        var dialog = new ContentDialog
        {
            Title = "Ajouter un projet GitHub",
            Content = panel,
            PrimaryButtonText = "Rechercher la release",
            CloseButtonText = "Annuler",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Root.XamlRoot,
            RequestedTheme = Root.ActualTheme
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        if (!GitHubModManager.TryParseRepo(repoBox.Text, out GitHubRepoId? repoId) || repoId is null)
        {
            ModPackageStatusText.Text = "URL ou identifiant GitHub invalide (exemple attendu : owner/repo).";
            return;
        }

        AddGitHubModButton.IsEnabled = false;
        ModPackageStatusText.Text = $"Recherche des releases GitHub pour {repoId.FullName}…";

        try
        {
            GitHubReleaseInfo release = await GitHubModManager.FetchLatestReleaseAsync(repoId);
            GitHubReleaseAsset chosenAsset = release.Assets[0];

            if (release.Assets.Count > 1)
            {
                var combo = new ComboBox
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Header = $"Release {release.TagName} · Choisir le fichier à installer",
                    SelectedIndex = 0
                };
                foreach (GitHubReleaseAsset asset in release.Assets)
                {
                    double mb = asset.SizeBytes / (1024.0 * 1024.0);
                    combo.Items.Add($"{asset.Name} ({mb:0.0} Mo)");
                }

                var pickDialog = new ContentDialog
                {
                    Title = $"Installer {release.Repo}",
                    Content = combo,
                    PrimaryButtonText = "Installer",
                    CloseButtonText = "Annuler",
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = Root.XamlRoot
                };

                if (await pickDialog.ShowAsync() != ContentDialogResult.Primary)
                    return;

                int idx = combo.SelectedIndex;
                if (idx >= 0 && idx < release.Assets.Count)
                    chosenAsset = release.Assets[idx];
            }

            ModPackageStatusText.Text = $"Téléchargement et extraction de {chosenAsset.Name}…";
            GitHubInstallOutcome outcome = await GitHubModManager.InstallReleaseAssetAsync(release, chosenAsset);
            if (outcome.ExecutableMod is { } installed)
            {
                ModPackageStatusText.Text = $"{installed.Name} v{installed.Version} installé ({installed.ExecutableRelativePath}).";
            }
            else if (outcome.NativeMod is { } nativeMod)
            {
                ModPackageStatusText.Text = $"{nativeMod.Name} v{nativeMod.Version} installé en mod DLL x64 ({nativeMod.DllRelativePath}).";
                if (!_nativeModsTimer.IsRunning) _nativeModsTimer.Start();
                await ReconcileNativeModsAsync(refreshUi: false);
            }
            BuildModsCatalog();
        }
        catch (Exception ex)
        {
            ModPackageStatusText.Text = $"Ajout GitHub impossible : {ex.Message}";
        }
        finally
        {
            AddGitHubModButton.IsEnabled = true;
        }
    }

    private void ModsSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        BuildModsCatalog();
    }

    private async Task ReconcileNativeModsAsync(bool refreshUi)
    {
        if (_nativeReconcileInProgress) return;
        _nativeReconcileInProgress = true;
        try
        {
            await Task.Run(NativeModManager.ReconcileAll);
            if (!NativeModManager.HasEnabledNativeMods() && _nativeModsTimer.IsRunning)
                _nativeModsTimer.Stop();
            if (refreshUi)
                RefreshInstalledMods();
        }
        finally
        {
            _nativeReconcileInProgress = false;
        }
    }

    private static (StackPanel Panel, Func<string[]> GetTargets) BuildTargetProcessSelector(IReadOnlyList<string> initialTargets)
    {
        var presets = new (string Label, string Process)[]
        {
            ("Explorateur Windows (explorer.exe)", "explorer.exe"),
            ("Gestionnaire des tâches (Taskmgr.exe)", "Taskmgr.exe"),
            ("Gestionnaire de fenêtres (dwm.exe)", "dwm.exe"),
            ("Bloc-notes (notepad.exe)", "notepad.exe")
        };

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = "Processus cibles (sélection rapide)",
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });

        var selectedSet = new HashSet<string>(initialTargets, StringComparer.OrdinalIgnoreCase);
        var checks = new List<(CheckBox Box, string Process)>();
        foreach (var (label, proc) in presets)
        {
            var cb = new CheckBox
            {
                Content = label,
                IsChecked = selectedSet.Remove(proc)
            };
            checks.Add((cb, proc));
            panel.Children.Add(cb);
        }

        var customBox = new TextBox
        {
            Header = "Autres processus (.exe, séparés par des virgules)",
            PlaceholderText = "ex. chrome.exe, Code.exe",
            Text = string.Join(", ", selectedSet)
        };
        panel.Children.Add(customBox);

        var runningCombo = new ComboBox
        {
            Header = "Ajouter un processus actif",
            PlaceholderText = "Choisir une application ouverte…",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        try
        {
            int sessionId = Process.GetCurrentProcess().SessionId;
            var activeNames = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            bool nativeEnumerationSucceeded = Centrum.Mods.ModCoreBridge.TryEnumerateProcesses(out var nativeProcesses);

            if (nativeEnumerationSucceeded)
            {
                foreach (var entry in nativeProcesses)
                {
                    try
                    {
                        using Process process = Process.GetProcessById(checked((int)entry.ProcessId));
                        if (process.SessionId == sessionId && process.MainWindowHandle != 0)
                            activeNames.Add(entry.ProcessName);
                    }
                    catch
                    {
                        // Le processus peut se terminer ou devenir inaccessible pendant l'énumération.
                    }
                }
            }
            else
            {
                // Repli .NET si la bibliothèque Rust n'est pas disponible.
                foreach (Process process in Process.GetProcesses())
                {
                    using (process)
                    {
                        try
                        {
                            if (process.SessionId == sessionId && process.MainWindowHandle != 0)
                                activeNames.Add($"{process.ProcessName}.exe");
                        }
                        catch
                        {
                            // Ignore les processus protégés ou déjà terminés.
                        }
                    }
                }
            }

            foreach (string procName in activeNames.Take(40))
                runningCombo.Items.Add(procName);
        }
        catch { }

        runningCombo.SelectionChanged += (_, _) =>
        {
            if (runningCombo.SelectedItem is not string chosen) return;
            var existing = customBox.Text
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            if (!existing.Contains(chosen, StringComparer.OrdinalIgnoreCase))
            {
                existing.Add(chosen);
                customBox.Text = string.Join(", ", existing);
            }
        };
        if (runningCombo.Items.Count > 0)
            panel.Children.Add(runningCombo);

        string[] CollectTargets()
        {
            var list = new List<string>();
            foreach (var (cb, proc) in checks)
            {
                if (cb.IsChecked == true)
                    list.Add(proc);
            }
            if (!string.IsNullOrWhiteSpace(customBox.Text))
            {
                list.AddRange(customBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
            return list.ToArray();
        }

        return (panel, CollectTargets);
    }

    private async Task ImportDllFileAsync(string dllPath, string fileName)
    {
        var (selectorPanel, getTargets) = BuildTargetProcessSelector(new[] { "explorer.exe" });
        var summaryBox = new TextBox
        {
            Header = "Description (optionnelle)",
            PlaceholderText = "Mod natif x64"
        };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(selectorPanel);
        panel.Children.Add(summaryBox);

        var dialog = new ContentDialog
        {
            Title = $"Importer la DLL · {fileName}",
            Content = panel,
            PrimaryButtonText = "Installer et injecter",
            CloseButtonText = "Annuler",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Root.XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        string[] targets = getTargets();
        try
        {
            NativeModDescriptor installed = await Task.Run(() =>
                NativeModManager.InstallLocalDll(dllPath, targets, summaryBox.Text));
            if (!_nativeModsTimer.IsRunning) _nativeModsTimer.Start();
            await ReconcileNativeModsAsync(refreshUi: true);
            ModPackageStatusText.Text = $"{installed.Name} installé. {NativeModManager.GetRuntimeState(installed.Id).LastStatus}";
        }
        catch (Exception ex)
        {
            ModPackageStatusText.Text = $"Import DLL refusé : {ex.Message}";
        }
    }

    private async void NewCppMod_Click(object sender, RoutedEventArgs e)
    {
        await OpenModCodeEditorAsync(null);
    }

    private async Task OpenModCodeEditorAsync(NativeModDescriptor? existingMod)
    {
        DetectedCppCompiler? compiler = ModCodeCompiler.DetectCompiler();

        string initialCode = ModCodeCompiler.DefaultCppTemplate;
        if (existingMod is not null && !string.IsNullOrWhiteSpace(existingMod.SourceRelativePath))
        {
            string sourcePath = Path.Combine(NativeModManager.GetInstallRoot(), existingMod.Id, existingMod.SourceRelativePath);
            if (File.Exists(sourcePath))
            {
                try { initialCode = File.ReadAllText(sourcePath); }
                catch { }
            }
        }

        var nameBox = new TextBox
        {
            Header = "Nom du mod",
            Text = existingMod?.Name ?? "MonModCentrum",
            PlaceholderText = "ex. CustomTaskbarTweaks"
        };

        var compilerInfo = new TextBlock
        {
            Text = compiler is not null
                ? $"Compilateur détecté : {compiler.DisplayName}"
                : "Aucun compilateur disponible dans ce package. Vérifiez la présence de Tools\\Compiler\\bin\\clang++.exe ; Windhawk, LLVM ou MinGW restent des solutions externes de secours.",
            FontSize = 12,
            Foreground = ResolveThemeBrush(compiler is not null ? "SuccessTextBrush" : "WarningTextBrush"),
            TextWrapping = TextWrapping.Wrap
        };

        var codeBox = new TextBox
        {
            Header = "Code source C++ (compilé en DLL x64)",
            AcceptsReturn = true,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            Height = 260,
            Text = initialCode
        };
        ScrollViewer.SetVerticalScrollBarVisibility(codeBox, ScrollBarVisibility.Auto);

        var (selectorPanel, getTargets) = BuildTargetProcessSelector(
            existingMod is not null ? existingMod.TargetProcesses : new[] { "explorer.exe" });

        var panel = new StackPanel { Spacing = 10, MinWidth = 540 };
        panel.Children.Add(compilerInfo);
        panel.Children.Add(nameBox);
        panel.Children.Add(codeBox);
        panel.Children.Add(selectorPanel);

        var scroll = new ScrollViewer
        {
            Content = panel,
            MaxHeight = 560,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        var dialog = new ContentDialog
        {
            Title = existingMod is null ? "Nouveau mod C++ (compilé en DLL)" : $"Éditeur C++ · {existingMod.Name}",
            Content = scroll,
            PrimaryButtonText = "Compiler et injecter",
            CloseButtonText = "Annuler",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = compiler is not null,
            XamlRoot = Root.XamlRoot,
            RequestedTheme = Root.ActualTheme
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        ModPackageStatusText.Text = $"Compilation de {nameBox.Text} en DLL x64…";
        var (success, mod, compileResult) = await ModCodeCompiler.SaveAndCompileModAsync(
            existingMod?.Id,
            nameBox.Text,
            codeBox.Text,
            getTargets());

        if (!success || mod is null)
        {
            ModPackageStatusText.Text = $"Échec de compilation ({compileResult.CompilerName}) : {compileResult.OutputLog}";
            return;
        }

        if (!_nativeModsTimer.IsRunning)
            _nativeModsTimer.Start();
        await ReconcileNativeModsAsync(refreshUi: true);
        ModPackageStatusText.Text = $"{mod.Name} compilé ({compileResult.CompilerName}). {NativeModManager.GetRuntimeState(mod.Id).LastStatus}";
    }

    private async Task OpenNativeModSettingsAsync(NativeModDescriptor mod)
    {
        NativeModRuntimeState runtime = NativeModManager.GetRuntimeState(mod.Id);
        var panel = new StackPanel { Spacing = 12 };

        var (selectorPanel, getTargets) = BuildTargetProcessSelector(mod.TargetProcesses);
        panel.Children.Add(selectorPanel);

        string activeText = runtime.ActiveInjections.Count == 0
            ? "Aucun processus injecté actuellement."
            : string.Join(Environment.NewLine, runtime.ActiveInjections.Select(r => $"• {r.ProcessName}.exe (PID {r.ProcessId})"));

        panel.Children.Add(new TextBlock
        {
            Text = $"Processus injectés :{Environment.NewLine}{activeText}",
            FontSize = 12,
            Foreground = ResolveThemeBrush("SecondaryTextBrush"),
            TextWrapping = TextWrapping.Wrap
        });

        string logsText = runtime.Logs.Count == 0
            ? "Aucun événement d'injection enregistré."
            : string.Join(Environment.NewLine, runtime.Logs.Reverse().Take(8));

        panel.Children.Add(new Border
        {
            Background = ResolveThemeBrush("StatusSurfaceBrush"),
            BorderBrush = ResolveThemeBrush("CardStrokeBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8, 10, 8),
            Child = new TextBlock
            {
                Text = $"Journal récent :{Environment.NewLine}{logsText}",
                FontSize = 11,
                Foreground = ResolveThemeBrush("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            }
        });

        var openFolderBtn = new Button { Content = "Ouvrir le dossier du mod" };
        openFolderBtn.Click += (_, _) =>
        {
            string dir = Path.Combine(NativeModManager.GetInstallRoot(), mod.Id);
            if (Directory.Exists(dir))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        };
        panel.Children.Add(openFolderBtn);

        panel.Children.Add(new TextBlock
        {
            Text = $"DLL : {mod.DllRelativePath}{Environment.NewLine}SHA-256 : {mod.Sha256}",
            FontSize = 11,
            Foreground = ResolveThemeBrush("SecondaryTextBrush"),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        });

        var dialog = new ContentDialog
        {
            Title = $"Paramètres DLL · {mod.Name}",
            Content = panel,
            PrimaryButtonText = "Enregistrer et appliquer",
            CloseButtonText = "Annuler",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Root.XamlRoot,
            RequestedTheme = Root.ActualTheme
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        mod.TargetProcesses = NativeModManager.NormalizeTargets(getTargets());

        try
        {
            NativeModManager.EjectMod(mod.Id);
            NativeModManager.SaveDescriptor(NativeModManager.GetInstallRoot(), mod);
            await ReconcileNativeModsAsync(refreshUi: true);
            ModPackageStatusText.Text = $"Cibles mises à jour pour {mod.Name}.";
        }
        catch (Exception ex)
        {
            ModPackageStatusText.Text = $"Impossible d’enregistrer les paramètres : {ex.Message}";
        }
    }

    private async Task OpenGitHubModSettingsAsync(GitHubModDescriptor mod)
    {
        var panel = new StackPanel { Spacing = 12 };

        ComboBox? exeCombo = null;
        if (mod.AvailableExecutables.Count > 1)
        {
            exeCombo = new ComboBox
            {
                Header = "Exécutable principal",
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            foreach (string exe in mod.AvailableExecutables)
                exeCombo.Items.Add(exe);
            exeCombo.SelectedItem = mod.ExecutableRelativePath;
            if (exeCombo.SelectedIndex < 0 && exeCombo.Items.Count > 0)
                exeCombo.SelectedIndex = 0;
            panel.Children.Add(exeCombo);
        }

        var argsBox = new TextBox
        {
            Header = "Arguments de ligne de commande",
            PlaceholderText = "ex. --silent --minimized",
            Text = mod.Arguments ?? string.Empty
        };
        panel.Children.Add(argsBox);

        var startupCheck = new CheckBox
        {
            Content = "Lancer automatiquement au démarrage de CENTRUM",
            IsChecked = mod.RunAtStartup
        };
        panel.Children.Add(startupCheck);

        var adminCheck = new CheckBox
        {
            Content = "Exécuter en tant qu’administrateur (UAC)",
            IsChecked = mod.RunAsAdmin
        };
        panel.Children.Add(adminCheck);

        var openFolderBtn = new Button { Content = "Ouvrir le dossier du mod" };
        openFolderBtn.Click += (_, _) =>
        {
            string dir = Path.Combine(GitHubModManager.GetInstallRoot(), mod.Id);
            if (Directory.Exists(dir))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        };
        panel.Children.Add(openFolderBtn);

        panel.Children.Add(new TextBlock
        {
            Text = $"SHA-256 ({mod.AssetName}) : {mod.AssetSha256}",
            FontSize = 11,
            Foreground = ResolveThemeBrush("SecondaryTextBrush"),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        });

        var dialog = new ContentDialog
        {
            Title = $"Paramètres · {mod.Name}",
            Content = panel,
            PrimaryButtonText = "Enregistrer",
            CloseButtonText = "Annuler",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Root.XamlRoot,
            RequestedTheme = Root.ActualTheme
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        if (exeCombo?.SelectedItem is string selectedExe && !string.IsNullOrWhiteSpace(selectedExe))
            mod.ExecutableRelativePath = selectedExe;
        mod.Arguments = argsBox.Text.Trim();
        mod.RunAtStartup = startupCheck.IsChecked == true;
        mod.RunAsAdmin = adminCheck.IsChecked == true;

        try
        {
            GitHubModManager.SaveDescriptor(GitHubModManager.GetInstallRoot(), mod);
            ModPackageStatusText.Text = $"Paramètres enregistrés pour {mod.Name}.";
            RefreshInstalledMods();
        }
        catch (Exception ex)
        {
            ModPackageStatusText.Text = $"Impossible d’enregistrer les paramètres : {ex.Message}";
        }
    }

    private async void InstallModPackage_Click(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker
        {
            SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Downloads,
            ViewMode = Windows.Storage.Pickers.PickerViewMode.List
        };
        picker.FileTypeFilter.Add(".zip");
        picker.FileTypeFilter.Add(".dll");
        InitializeWithWindow.Initialize(picker, _hwnd);

        var file = await picker.PickSingleFileAsync();
        if (file is null)
            return;

        if (string.Equals(Path.GetExtension(file.Path), ".dll", StringComparison.OrdinalIgnoreCase))
        {
            await ImportDllFileAsync(file.Path, file.Name);
            return;
        }

        ModPackageInstallButton.IsEnabled = false;
        ModPackageStatusText.Text = "Vérification du manifeste, des chemins et des empreintes SHA-256…";

        try
        {
            ModCoreInstallResult result = await Task.Run(() => ModCoreBridge.InstallPackage(file.Path));
            ModPackageStatusText.Text = result.Message;
            if (result.Succeeded)
                RefreshInstalledMods();
        }
        catch (Exception exception)
        {
            ModPackageStatusText.Text = $"Installation interrompue : {exception.Message}";
        }
        finally
        {
            ModPackageInstallButton.IsEnabled = true;
        }
    }

    private void OpenModDetails(ModManifest manifest)
    {
        if (_modDetailsWindows.TryGetValue(manifest.Id, out var existing))
        {
            existing.Activate();
            return;
        }

        var window = new ModDetailsWindow(manifest, Root.ActualTheme);
        _modDetailsWindows[manifest.Id] = window;
        window.Closed += (_, _) => _modDetailsWindows.Remove(manifest.Id);
        window.Activate();
    }

    private void OpenGitHubModDetails(GitHubModDescriptor mod)
    {
        if (_modDetailsWindows.TryGetValue(mod.Id, out var existing))
        {
            existing.Activate();
            return;
        }

        var window = new ModDetailsWindow(mod, Root.ActualTheme);
        _modDetailsWindows[mod.Id] = window;
        window.Closed += (_, _) => _modDetailsWindows.Remove(mod.Id);
        window.Activate();
    }

    private void OpenNativeModDetails(NativeModDescriptor mod)
    {
        if (_modDetailsWindows.TryGetValue(mod.Id, out var existing))
        {
            existing.Activate();
            return;
        }

        var window = new ModDetailsWindow(mod, Root.ActualTheme);
        _modDetailsWindows[mod.Id] = window;
        window.Closed += (_, _) => _modDetailsWindows.Remove(mod.Id);
        window.Activate();
    }

    private async Task RefreshModInfrastructureStatusAsync()
    {
        var serviceStatusTask = ModServiceClient.GetStatusAsync();
        bool packagePresent = ModServiceInstaller.IsServicePackagePresent();
        bool registered = ModServiceInstaller.IsServiceRegistered();
        bool agentPresent = ModAgentLauncher.IsAgentPackagePresent();
        bool agentRunning = ModAgentLauncher.IsAgentRunning();

        ModServiceStatusInfo status = await serviceStatusTask;
        if (status.IsAvailable)
        {
            SetBadgeState(ModServiceBadge, ModServiceBadgeText, "Connecté", "SuccessPillBrush", "SuccessTextBrush");
            ModServiceStatusText.Text = $"Canal local actif (PID {status.ServiceProcessId} · {status.ConnectedAgents} agent(s))";
        }
        else if (registered)
        {
            SetBadgeState(ModServiceBadge, ModServiceBadgeText, "Arrêté", "WarningPillBrush", "WarningTextBrush");
            ModServiceStatusText.Text = "Service enregistré dans Windows mais arrêté.";
        }
        else if (!packagePresent)
        {
            SetBadgeState(ModServiceBadge, ModServiceBadgeText, "Absent", "DangerPillBrush", "DangerTextBrush");
            ModServiceStatusText.Text = "Exécutable du service absent du package local.";
        }
        else
        {
            SetBadgeState(ModServiceBadge, ModServiceBadgeText, "Non installé", "NeutralPillBrush", "SecondaryTextBrush");
            ModServiceStatusText.Text = "Prêt à être installé sous LocalService.";
        }

        if (agentRunning)
        {
            SetBadgeState(ModAgentBadge, ModAgentBadgeText, "Actif", "SuccessPillBrush", "SuccessTextBrush");
            ModAgentStatusText.Text = "Agent de session actif.";
        }
        else if (!agentPresent)
        {
            SetBadgeState(ModAgentBadge, ModAgentBadgeText, "Absent", "DangerPillBrush", "DangerTextBrush");
            ModAgentStatusText.Text = "Exécutable de l’agent absent du package local.";
        }
        else
        {
            SetBadgeState(ModAgentBadge, ModAgentBadgeText, "Inactif", "NeutralPillBrush", "SecondaryTextBrush");
            ModAgentStatusText.Text = "Prêt à être démarré dans cette session.";
        }
    }

    private async void InstallModService_Click(object sender, RoutedEventArgs e)
    {
        InstallModServiceButton.IsEnabled = false;
        SetBadgeState(ModServiceBadge, ModServiceBadgeText, "Installation…", "NeutralPillBrush", "SecondaryTextBrush");
        ModServiceStatusText.Text = "Demande d’installation administrateur en cours…";
        try
        {
            var result = await ModServiceInstaller.InstallAndStartAsync();
            await RefreshModInfrastructureStatusAsync();
            if (!result.Success)
                ModServiceStatusText.Text = result.Message;
        }
        finally
        {
            InstallModServiceButton.IsEnabled = true;
        }
    }

    private async void StartModAgent_Click(object sender, RoutedEventArgs e)
    {
        bool started = await ModAgentLauncher.StartAsync();
        await RefreshModInfrastructureStatusAsync();
        if (!started)
        {
            SetBadgeState(ModAgentBadge, ModAgentBadgeText, "Erreur", "DangerPillBrush", "DangerTextBrush");
            ModAgentStatusText.Text = "Exécutable introuvable ou démarrage impossible.";
        }
    }

    private async void CheckModService_Click(object sender, RoutedEventArgs e)
    {
        SetBadgeState(ModServiceBadge, ModServiceBadgeText, "Vérification…", "NeutralPillBrush", "SecondaryTextBrush");
        ModServiceStatusText.Text = "Vérification du canal local…";
        await RefreshModInfrastructureStatusAsync();
    }

    private async Task RefreshOverviewMetricsAsync()
    {
        if (_overviewRefreshInProgress || OverviewPage.Visibility != Visibility.Visible) return;
        _overviewRefreshInProgress = true;
        try
        {
            var targetTask = Task.Run(_engine.GetLastForegroundInfo);
            var windowsTask = Task.Run(_engine.GetOpenWindows);
            var monitorsTask = Task.Run(_engine.GetMonitorCount);
            await Task.WhenAll(targetTask, windowsTask, monitorsTask);
            if (OverviewPage.Visibility != Visibility.Visible) return;

            var target = targetTask.Result;
            var openWindows = windowsTask.Result;
            int monitorCount = monitorsTask.Result;
            _currentTarget = target;

            int movableCount = openWindows.Count(w => !w.IsMaximized && !(_engine.SkipFullscreenWindows && w.IsFullscreen));

            if (target is null)
            {
                TargetWindowText.Text = "Aucune fenêtre cible détectée pour le moment.";
                QuickExcludeTargetBtn.IsEnabled = false;
            }
            else
            {
                string suffix = target.IsFullscreen ? " (Plein écran)" : target.IsMaximized ? " (Maximisée)" : string.Empty;
                TargetWindowText.Text = $"Cible : {target.ProcessName} · {target.Title}{suffix}";
                QuickExcludeTargetBtn.IsEnabled = target.AppRule != false;
                ToolTipService.SetToolTip(
                    QuickExcludeTargetBtn,
                    target.AppRule == false
                        ? $"{target.ProcessName} est déjà exclue du centrage automatique"
                        : $"Ne jamais centrer {target.ProcessName} automatiquement");
            }

            NextMonitorQuickBtn.IsEnabled = monitorCount > 1;
            ToolTipService.SetToolTip(
                NextMonitorQuickBtn,
                monitorCount > 1
                    ? $"Déplacer et centrer la fenêtre active sur l’écran suivant ({monitorCount} écrans détectés)"
                    : "Un seul écran actif détecté");

            OpenWindowsSummaryText.Text = movableCount switch
            {
                0 => "Aucune fenêtre compatible prête à être centrée.",
                1 => "1 fenêtre visible prête à être replacée sans changer le focus.",
                _ => $"{movableCount} fenêtres visibles prêtes à être replacées sans changer le focus."
            };

            UpdateOverviewSummaries();
        }
        catch
        {
            // Non-critical live preview refresh.
        }
        finally
        {
            _overviewRefreshInProgress = false;
        }
    }

    private void UpdateOverviewSummaries()
    {
        int rulesCount = _engine.AppRules.Count;
        RulesSummaryTitle.Text = rulesCount switch
        {
            0 => "Aucune règle personnalisée",
            1 => "1 règle personnalisée active",
            _ => $"{rulesCount} règles personnalisées actives"
        };

        MonitorSummaryTitle.Text = _engine.MonitorMode switch
        {
            CenterMonitorMode.CursorMonitor => "Cible : écran où se trouve le curseur",
            CenterMonitorMode.PrimaryMonitor => "Cible : écran principal",
            _ => "Cible : écran actuel de la fenêtre"
        };

        OverviewPolicyLabel.Text = _engine.AutoPolicy == AutoCenterPolicy.AllExceptExcluded
            ? "Mode : Toutes sauf exclusions"
            : "Mode : Apps autorisées uniquement";

        int centered = _engine.SessionCenteredCount;
        string centeredLabel = centered == 1 ? "1 fenêtre centrée" : $"{centered} fenêtres centrées";
        PaneStatsLabel.Text = centered > 99 ? "99+" : centered.ToString();
        ToolTipService.SetToolTip(AutoStatusNavItem, $"Centrage automatique · {centeredLabel} cette session");
        CenteredCountInfoBadge.Value = centered;
        ToolTipService.SetToolTip(CenteredCountInfoBadge, $"{centeredLabel} pendant cette session.");

        int activeHotkeys = _engine.ActiveHotkeyCount;
        int totalHotkeys = WindowEngine.AllHotkeyIds.Length;
        bool hookFallback = _engine.IsHotkeyFallbackActive(WindowEngine.CenterHotkeyId)
            || _engine.IsHotkeyFallbackActive(WindowEngine.AutomaticHotkeyId)
            || _engine.IsHotkeyFallbackActive(WindowEngine.CenterAllHotkeyId)
            || _engine.IsHotkeyFallbackActive(WindowEngine.NextMonitorHotkeyId);
        HotkeyConflictBadge.Visibility = activeHotkeys < totalHotkeys ? Visibility.Visible : Visibility.Collapsed;
        string hotkeySummary = hookFallback
            ? $"{totalHotkeys}/{totalHotkeys} raccourcis actifs (relais clavier)"
            : $"{activeHotkeys}/{totalHotkeys} raccourcis globaux actifs";
        SessionStatsText.Text = $"{hotkeySummary} · {centeredLabel} cette session.";

        HistoryButtonText.Text = $"Historique ({_engine.RecentHistory.Count})";
    }

    private void BuildRulesList()
    {
        var rules = _engine.AppRules
            .Select(rule => new RuleRow(
                rule.ProcessName,
                rule.CenterAutomatically ? "Toujours centrer" : "Ne jamais centrer",
                ResolveThemeBrush(rule.CenterAutomatically ? "BrandSoftBrush" : "DangerPillBrush"),
                ResolveThemeBrush(rule.CenterAutomatically ? "AccentTextBrush" : "DangerTextBrush")))
            .ToList();

        RulesList.ItemsSource = rules;
        RulesCountBadge.Text = rules.Count.ToString();
        NoRulesText.Visibility = rules.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearAllRulesBtn.Visibility = rules.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateOverviewSummaries();
    }

    private async Task RefreshOpenWindowsAsync()
    {
        if (_windowRefreshInProgress || RulesPage.Visibility != Visibility.Visible) return;
        _windowRefreshInProgress = true;
        try
        {
            var windows = await Task.Run(_engine.GetOpenWindows);
            if (RulesPage.Visibility != Visibility.Visible) return;

            _allDetectedWindows = windows.Select(window =>
            {
                string ruleLabel = window.CenterAutomatically switch
                {
                    true => "Toujours centrer",
                    false => "Ne jamais centrer",
                    _ => "Par défaut"
                };
                string badgeBgKey = window.CenterAutomatically switch
                {
                    true => "BrandSoftBrush",
                    false => "DangerPillBrush",
                    _ => "NeutralPillBrush"
                };
                string badgeFgKey = window.CenterAutomatically switch
                {
                    true => "AccentTextBrush",
                    false => "DangerTextBrush",
                    _ => "SecondaryTextBrush"
                };
                string stateSuffix = window.IsFullscreen
                    ? " · Plein écran"
                    : window.IsMaximized
                        ? " · Maximisée"
                        : string.Empty;

                return new DetectedWindowRow(
                    window.Handle,
                    (long)window.Handle,
                    window.Title,
                    window.ProcessName,
                    $"{window.ProcessName}.exe{stateSuffix}",
                    window.CenterAutomatically,
                    window.IsMaximized,
                    window.IsFullscreen,
                    ruleLabel,
                    ResolveThemeBrush(badgeBgKey),
                    ResolveThemeBrush(badgeFgKey));
            }).ToList();

            ApplyWindowSearchFilter();
        }
        catch
        {
            SetStatus("Impossible de détecter les fenêtres ouvertes pour le moment.");
        }
        finally
        {
            _windowRefreshInProgress = false;
        }
    }

    private void ApplyWindowSearchFilter()
    {
        string query = WindowSearchBox.Text.Trim();
        var filtered = string.IsNullOrEmpty(query)
            ? _allDetectedWindows
            : _allDetectedWindows.Where(w =>
                w.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                w.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        OpenWindowsCountBadge.Text = filtered.Count.ToString();
        NoDetectedWindowsText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (DetectedWindowsList.ItemsSource is List<DetectedWindowRow> current && AreWindowListsEquivalent(current, filtered))
        {
            if (_selectedWindow is not null)
            {
                var updated = filtered.FirstOrDefault(r => r.Handle == _selectedWindow.Handle);
                if (updated is not null) ShowSelectedWindow(updated);
            }
            return;
        }

        nint selectedHandle = _selectedWindow?.Handle ?? 0;
        DetectedWindowsList.ItemsSource = filtered;
        var selected = filtered.FirstOrDefault(row => row.Handle == selectedHandle);
        DetectedWindowsList.SelectedItem = selected;
        ShowSelectedWindow(selected);
    }

    private static bool AreWindowListsEquivalent(List<DetectedWindowRow> a, List<DetectedWindowRow> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].Handle != b[i].Handle ||
                a[i].Title != b[i].Title ||
                a[i].RuleLabel != b[i].RuleLabel ||
                a[i].IsMaximized != b[i].IsMaximized ||
                a[i].IsFullscreen != b[i].IsFullscreen)
            {
                return false;
            }
        }
        return true;
    }

    private void ShowSelectedWindow(DetectedWindowRow? window)
    {
        _selectedWindow = window;
        SelectedWindowPanel.Visibility = window is null ? Visibility.Collapsed : Visibility.Visible;
        if (window is null) return;

        SelectedWindowTitle.Text = window.Title;
        SelectedWindowProcess.Text = $"{window.ProcessName}.exe · La règle s’applique à toutes les fenêtres de ce processus.";
        if (!_customSizeEditorProcess.Equals(window.ProcessName, StringComparison.OrdinalIgnoreCase))
        {
            _customSizeEditorProcess = window.ProcessName;
            WindowEngine.WindowSizeRule? savedSize = _engine.GetWindowSizeRule(window.ProcessName);
            if (savedSize is not null)
            {
                CustomWidthBox.Value = savedSize.Width;
                CustomHeightBox.Value = savedSize.Height;
                CustomSizeHint.Text = $"Profil enregistré : {savedSize.Width} × {savedSize.Height} px · appliqué aux prochaines fenêtres de {window.ProcessName}.";
            }
            else
            {
                CustomWidthBox.Value = 1100;
                CustomHeightBox.Value = 760;
                CustomSizeHint.Text = "Aucun profil personnalisé enregistré pour cette application.";
            }
        }

        var accentStyle = Application.Current.Resources.TryGetValue("AccentButtonStyle", out object? accObj)
            ? accObj as Style
            : null;
        var defaultStyle = Application.Current.Resources.TryGetValue("DefaultButtonStyle", out object? defObj)
            ? defObj as Style
            : null;
        DefaultRuleBtn.Style = window.CenterAutomatically is null ? accentStyle : defaultStyle;
        AllowRuleBtn.Style = window.CenterAutomatically == true ? accentStyle : defaultStyle;
        ExcludeRuleBtn.Style = window.CenterAutomatically == false ? accentStyle : defaultStyle;
    }

    private void WindowSearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyWindowSearchFilter();
    private void DetectedWindowsList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ShowSelectedWindow(DetectedWindowsList.SelectedItem as DetectedWindowRow);
    private void RefreshWindowsButton_Click(object sender, RoutedEventArgs e) => _ = RefreshOpenWindowsAsync();

    private void SetRuleDefault_Click(object sender, RoutedEventArgs e) => ApplySelectedRule(null);
    private void SetRuleAllow_Click(object sender, RoutedEventArgs e) => ApplySelectedRule(true);
    private void SetRuleExclude_Click(object sender, RoutedEventArgs e) => ApplySelectedRule(false);

    private void ApplySelectedRule(bool? centerAutomatically)
    {
        if (_selectedWindow is null) return;
        string processName = _selectedWindow.ProcessName;

        if (centerAutomatically is null)
            _engine.RemoveAppRule(processName);
        else
            _engine.SetAppRule(processName, centerAutomatically.Value);

        BuildRulesList();
        SetStatus(_engine.SettingsSaved
            ? $"Règle mise à jour pour {processName}."
            : "La règle a été modifiée, mais n’a pas pu être enregistrée.");
        _ = RefreshOpenWindowsAsync();
    }

    private void QuickCenterRowButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: long handleValue })
            QueueWindowOperation(() => _engine.CenterWindow((nint)handleValue));
    }

    private void QuickMinimizeRowButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: long handleValue }) return;
        bool minimized = _engine.MinimizeWindow((nint)handleValue);
        SetStatus(minimized
            ? "Fenêtre réduite vers son bouton dans la barre des tâches."
            : "Windows n’a pas pu réduire cette fenêtre.");
    }

    private void MinimizeSelectedWindowButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedWindow is null) return;
        bool minimized = _engine.MinimizeWindow(_selectedWindow.Handle);
        SetStatus(minimized
            ? "Fenêtre réduite vers son bouton dans la barre des tâches."
            : "Windows n’a pas pu réduire cette fenêtre.");
    }

    private void CenterSelectedWindowButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedWindow is not null)
            QueueWindowOperation(() => _engine.CenterWindow(_selectedWindow.Handle));
    }

    private void SaveCustomSizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedWindow is null) return;
        if (!TryReadCustomSize(out int width, out int height)) return;

        _engine.SetWindowSizeRule(_selectedWindow.ProcessName, width, height);
        CustomSizeHint.Text = _engine.SettingsSaved
            ? $"Profil enregistré : {width} × {height} px · réutilisé automatiquement pour { _selectedWindow.ProcessName }."
            : "Profil modifié, mais l’enregistrement a échoué.";
        SetStatus(_engine.SettingsSaved
            ? $"Dimensions personnalisées enregistrées pour {_selectedWindow.ProcessName}."
            : "Impossible d’enregistrer le profil personnalisé.");
    }

    private void ApplyCustomSizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedWindow is null || !TryReadCustomSize(out int width, out int height)) return;
        nint handle = _selectedWindow.Handle;
        QueueWindowOperation(() => _engine.CenterWindowCustom(handle, width, height));
    }

    private void RemoveCustomSizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedWindow is null) return;
        bool removed = _engine.RemoveWindowSizeRule(_selectedWindow.ProcessName);
        CustomSizeHint.Text = removed
            ? "Profil personnalisé supprimé pour cette application."
            : "Aucun profil enregistré pour cette application.";
        if (removed) _customSizeEditorProcess = string.Empty;
        SetStatus(_engine.SettingsSaved ? "Profil personnalisé mis à jour." : "Impossible d’enregistrer la suppression.");
    }

    private bool TryReadCustomSize(out int width, out int height)
    {
        width = 0;
        height = 0;
        if (!double.IsFinite(CustomWidthBox.Value) || !double.IsFinite(CustomHeightBox.Value))
        {
            SetStatus("Saisis une largeur et une hauteur valides.");
            return false;
        }
        width = (int)Math.Round(CustomWidthBox.Value);
        height = (int)Math.Round(CustomHeightBox.Value);
        if (width < 320 || height < 220 || width > 16384 || height > 16384)
        {
            SetStatus("Dimensions autorisées : largeur 320–16384 px, hauteur 220–16384 px.");
            return false;
        }
        return true;
    }

    private void AutoPolicySelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || AutoPolicySelector.SelectedIndex < 0) return;
        _engine.AutoPolicy = (AutoCenterPolicy)AutoPolicySelector.SelectedIndex;
        UpdatePolicyHint();
        UpdateOverviewSummaries();
        SetStatus(_engine.SettingsSaved
            ? "Mode de centrage automatique enregistré."
            : "Mode modifié, mais non enregistré.");
    }

    private void UpdatePolicyHint()
    {
        AutoPolicyHint.Text = _engine.AutoPolicy == AutoCenterPolicy.AllExceptExcluded
            ? "Toutes les nouvelles fenêtres sont centrées, sauf les applications marquées « Ne jamais centrer »."
            : "Seules les applications explicitement marquées « Toujours centrer » sont centrées automatiquement.";
    }

    private void AddManualRuleButton_Click(object sender, RoutedEventArgs e) => AddManualRule();

    private void ManualProcessBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter) AddManualRule();
    }

    private void AddManualRule()
    {
        string raw = ManualProcessBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(raw))
        {
            SetStatus("Saisis un nom de processus (ex : notepad ou chrome).");
            return;
        }

        bool centerAutomatically = ManualRuleBehavior.SelectedIndex == 0;
        _engine.SetAppRule(raw, centerAutomatically);
        ManualProcessBox.Text = string.Empty;
        BuildRulesList();
        _ = RefreshOpenWindowsAsync();
        SetStatus(_engine.SettingsSaved
            ? $"Règle ajoutée pour {Path.GetFileNameWithoutExtension(raw)}."
            : "Règle ajoutée, mais non enregistrée.");
    }

    private void ToggleRuleButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string processName }) return;
        bool current = _engine.GetAppRule(processName) ?? true;
        _engine.SetAppRule(processName, !current);
        BuildRulesList();
        _ = RefreshOpenWindowsAsync();
        SetStatus($"Règle basculée pour {processName}.");
    }

    private void RemoveRuleButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string processName }) return;
        _engine.RemoveAppRule(processName);
        BuildRulesList();
        SetStatus(_engine.SettingsSaved
            ? $"Règle supprimée : {processName}."
            : "La règle a été retirée, mais n’a pas pu être enregistrée.");
        _ = RefreshOpenWindowsAsync();
    }

    private async void ClearAllRulesButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            Title = "Effacer toutes les règles ?",
            Content = $"Cette action supprimera les {_engine.AppRules.Count} règles personnalisées enregistrées.",
            PrimaryButtonText = "Tout effacer",
            CloseButtonText = "Annuler",
            XamlRoot = Root.XamlRoot
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        _engine.ClearAllAppRules();
        BuildRulesList();
        _ = RefreshOpenWindowsAsync();
        SetStatus("Toutes les règles personnalisées ont été supprimées.");
    }

    private void CenterButton_Click(object sender, RoutedEventArgs e) => QueueWindowOperation(() => _engine.CenterLastForeground());

    private void CenterPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: string raw } &&
            double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double fraction))
        {
            QueueWindowOperation(() => _engine.CenterLastForeground(scaleFraction: fraction));
        }
    }

    private void CenterPrimaryMonitor_Click(object sender, RoutedEventArgs e) =>
        QueueWindowOperation(() => _engine.CenterLastForeground(modeOverride: CenterMonitorMode.PrimaryMonitor));

    private void NextMonitor_Click(object sender, RoutedEventArgs e) =>
        QueueWindowOperation(_engine.MoveLastForegroundToNextMonitor);

    private void QuickExcludeTargetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentTarget is null) return;
        _engine.SetAppRule(_currentTarget.ProcessName, false);
        BuildRulesList();
        _ = RefreshOverviewMetricsAsync();
        SetStatus($"{_currentTarget.ProcessName} est désormais exclue du centrage automatique.");
    }

    private void HistoryButton_Click(object sender, RoutedEventArgs e)
    {
        var flyout = new MenuFlyout();
        var items = _engine.RecentHistory;
        if (items.Count == 0)
        {
            flyout.Items.Add(new MenuFlyoutItem { Text = "Aucune fenêtre centrée pour le moment", IsEnabled = false });
        }
        else
        {
            foreach (var entry in items)
            {
                string title = entry.Title.Length > 34 ? entry.Title[..34] + "…" : entry.Title;
                var item = new MenuFlyoutItem
                {
                    Text = $"{entry.Timestamp:HH:mm:ss} · {entry.ProcessName} — {title} ({entry.ActionLabel})",
                    Tag = (long)entry.Handle
                };
                item.Click += (s, _) =>
                {
                    if (s is MenuFlyoutItem { Tag: long h })
                        QueueWindowOperation(() => _engine.CenterWindow((nint)h));
                };
                flyout.Items.Add(item);
            }
        }
        flyout.ShowAt(HistoryButton);
    }

    private async void CenterAllButton_Click(object sender, RoutedEventArgs e) => await CenterAllWindowsAsync();

    private async Task CenterAllWindowsAsync()
    {
        if (_isClosing) return;

        try
        {
            int? count = await Task.Run(async () =>
            {
                await _windowOperationGate.WaitAsync().ConfigureAwait(false);
                try
                {
                    // Une demande en attente ne doit pas démarrer après la fermeture de l'application.
                    return _isClosing ? (int?)null : _engine.CenterAllOpenWindows();
                }
                finally
                {
                    _windowOperationGate.Release();
                }
            });

            if (count is null) return;

            SetStatus(count.Value switch
            {
                0 => "Aucune fenêtre compatible à centrer.",
                1 => "Une fenêtre a été centrée sans changer le focus.",
                _ => $"{count.Value} fenêtres ont été centrées sans changer le focus."
            });
            _ = RefreshOverviewMetricsAsync();
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"Échec du centrage de toutes les fenêtres : {exception}");
            SetStatus("Le centrage de toutes les fenêtres a échoué. Consulte les diagnostics de CENTRUM.");
        }
    }

    private void OpenRules_Click(object sender, RoutedEventArgs e) => AppNavigation.SelectedItem = AppNavigation.MenuItems[1];
    private void OpenShortcuts_Click(object sender, RoutedEventArgs e) => AppNavigation.SelectedItem = AppNavigation.MenuItems[2];
    private void OpenSettings_Click(object sender, RoutedEventArgs e) => AppNavigation.SelectedItem = AppNavigation.FooterMenuItems[1];

    private void ThemeSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || ThemeSelector.SelectedIndex < 0) return;
        _engine.ThemeIndex = ThemeSelector.SelectedIndex;
        ApplyRequestedTheme(_engine.ThemeIndex);
        SetStatus(_engine.SettingsSaved ? "Thème enregistré." : "Le thème est appliqué, mais n’a pas pu être enregistré.");
    }

    private void MonitorModeSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || MonitorModeSelector.SelectedIndex < 0) return;
        _engine.MonitorMode = (CenterMonitorMode)MonitorModeSelector.SelectedIndex;
        UpdateOverviewSummaries();
        SetStatus("Écran cible mis à jour.");
    }

    private void SkipFullscreenToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _engine.SkipFullscreenWindows = SkipFullscreenToggle.IsOn;
    }

    private void RestoreMaximizedToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _engine.RestoreMaximizedOnManualCenter = RestoreMaximizedToggle.IsOn;
    }

    private void AutoDelaySlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        int ms = (int)Math.Round(e.NewValue / 10.0) * 10;
        UpdateAutoDelayText(ms);
        if (_isInitializing) return;
        _engine.AutoDelayMs = ms;
    }

    private void UpdateAutoDelayText(int ms)
    {
        AutoDelayDescription.Text = ms == 0
            ? "0 ms · Centrage immédiat, sans animation."
            : $"{ms} ms · Attend la stabilisation de la nouvelle fenêtre.";
    }

    private void StartWithWindowsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        bool desired = StartWithWindowsToggle.IsOn;
        if (!SetStartupEnabled(desired))
        {
            _isInitializing = true;
            StartWithWindowsToggle.IsOn = !desired;
            _isInitializing = false;
            SetStatus("Impossible de modifier le démarrage automatique avec Windows.");
            return;
        }
        SetStatus(desired ? "Centrum démarrera avec Windows." : "Démarrage automatique avec Windows désactivé.");
    }

    private void StartMinimizedToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _engine.StartMinimizedToTray = StartMinimizedToggle.IsOn;
    }

    private void CenterMainOnLaunchToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _engine.CenterMainOnLaunch = CenterMainOnLaunchToggle.IsOn;
    }

    private void AutoOnLaunchToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _engine.AutoOnLaunch = AutoOnLaunchToggle.IsOn;
    }

    private void MinimizeToTrayToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _engine.MinimizeToTrayOnClose = MinimizeToTrayToggle.IsOn;
    }

    private static void RefreshStartupPathIfStale()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath)) return;
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key?.GetValue(RunRegistryValueName) is not string current) return;
            string expected = $"\"{exePath}\"";
            if (!string.Equals(current, expected, StringComparison.OrdinalIgnoreCase))
                key.SetValue(RunRegistryValueName, expected, RegistryValueKind.String);
        }
        catch { }
    }

    private static bool IsStartupEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key is null) return false;
            NormalizeStartupRegistrationName(key);
            return key.GetValue(RunRegistryValueName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    private static void NormalizeStartupRegistrationName(RegistryKey runKey)
    {
        // Recréer la valeur force Windows à conserver la casse canonique dans le Gestionnaire des tâches.
        string? storedName = runKey.GetValueNames().FirstOrDefault(name =>
            string.Equals(name, LegacyRunRegistryValueName, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(name, RunRegistryValueName, StringComparison.Ordinal));
        if (storedName is null) return;

        object? command = runKey.GetValue(storedName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        byte[]? approvalState = null;
        using (var approved = Registry.CurrentUser.OpenSubKey(StartupApprovedRegistryPath, writable: true))
            approvalState = approved?.GetValue(storedName) as byte[];

        runKey.DeleteValue(storedName, throwOnMissingValue: false);
        if (command is string commandLine && !string.IsNullOrWhiteSpace(commandLine))
            runKey.SetValue(RunRegistryValueName, commandLine, RegistryValueKind.String);

        if (approvalState is not null)
        {
            using var approved = Registry.CurrentUser.CreateSubKey(StartupApprovedRegistryPath, writable: true);
            approved?.DeleteValue(storedName, throwOnMissingValue: false);
            approved?.SetValue(RunRegistryValueName, approvalState, RegistryValueKind.Binary);
        }
    }

    private static bool SetStartupEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunRegistryPath, writable: true);
            if (key is null) return false;

            NormalizeStartupRegistrationName(key);
            if (enabled)
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath)) return false;
                key.DeleteValue(RunRegistryValueName, throwOnMissingValue: false);
                key.SetValue(RunRegistryValueName, $"\"{exePath}\"", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(RunRegistryValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void OpenDataFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_engine.SettingsDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = _engine.SettingsDirectory,
                UseShellExecute = true
            });
        }
        catch
        {
            SetStatus($"Dossier des préférences : {_engine.SettingsDirectory}");
        }
    }

    private async void BackupDataButton_Click(object sender, RoutedEventArgs e)
    {
        string backupDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "CENTRUM Backups");
        string backupPath = Path.Combine(
            backupDirectory,
            $"CENTRUM-settings-{DateTime.Now:yyyyMMdd-HHmmss}.zip");

        try
        {
            Directory.CreateDirectory(_engine.SettingsDirectory);
            Directory.CreateDirectory(backupDirectory);
            ZipFile.CreateFromDirectory(
                _engine.SettingsDirectory,
                backupPath,
                CompressionLevel.Optimal,
                includeBaseDirectory: true);

            var dialog = new ContentDialog
            {
                Title = "Sauvegarde créée",
                Content = $"Tes préférences ont été archivées.\n\n{backupPath}",
                PrimaryButtonText = "Ouvrir le dossier",
                CloseButtonText = "Fermer",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = Root.XamlRoot
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = backupDirectory,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception exception)
        {
            var dialog = new ContentDialog
            {
                Title = "Sauvegarde impossible",
                Content = $"CENTRUM n’a pas pu créer l’archive.\n\nDétail : {exception.Message}",
                CloseButtonText = "Fermer",
                XamlRoot = Root.XamlRoot
            };
            await dialog.ShowAsync();
        }
    }
    private async void CheckUpdatesButton_Click(object sender, RoutedEventArgs e) =>
        await CheckForUpdatesAsync(manual: true);

    internal async Task CheckForUpdatesAfterStartupAsync()
    {
        // Éviter le réseau pendant la fenêtre de mesure du démarrage Windows.
        await Task.Delay(TimeSpan.FromSeconds(45));
        if (!_isClosing)
            await CheckForUpdatesAsync();
    }

    private Task<ContentDialogResult> ShowThemedDialogAsync(ContentDialog dialog)
    {
        dialog.XamlRoot ??= Root.XamlRoot;
        dialog.RequestedTheme = Root.ActualTheme;
        return dialog.ShowAsync().AsTask();
    }

    internal async Task CheckForUpdatesAsync(bool manual = false)
    {
        if (_updateInProgress) return;

        _updateInProgress = true;
        CheckUpdatesButton.IsEnabled = false;
        if (manual)
            UpdateStatusText.Text = "Recherche de mises à jour…";

        try
        {
            var updates = new UpdateManager(
                new GithubSource("https://github.com/Ulai12/CENTRUM", accessToken: null, prerelease: false));

            if (!updates.IsInstalled)
            {
                UpdateStatusText.Text = "Cette version portable ou de développement ne prend pas en charge les mises à jour intégrées.";
                return;
            }

            var update = await updates.CheckForUpdatesAsync();
            if (update is null)
            {
                UpdateStatusText.Text = $"CENTRUM est à jour · Version {GetDisplayVersion()}.";
                return;
            }

            string packageVersion = update.TargetFullRelease.Version.ToString();
            string displayVersion = FormatDisplayVersion(packageVersion);
            UpdateStatusText.Text = $"Mise à jour {displayVersion} disponible.";

            var updateDialog = new UpdateCenterDialog(
                updates,
                update,
                GetDisplayVersion(),
                displayVersion,
                packageVersion,
                Root.ActualTheme);

            ContentDialogResult result = await ShowThemedDialogAsync(updateDialog);
            if (result != ContentDialogResult.Primary || !updateDialog.IsDownloaded)
                return;

            UpdateStatusText.Text = $"Installation de la version {displayVersion}…";
            SetStatus("Fermeture de CENTRUM pour appliquer la mise à jour…");

            _allowExit = true;
            updates.WaitExitThenApplyUpdates(update.TargetFullRelease, restart: true);
            Close();
            Application.Current.Exit();
        }
        catch (NotInstalledException)
        {
            UpdateStatusText.Text = "CENTRUM n’a pas été installé avec le programme d’installation pris en charge. Consulte les versions disponibles.";
        }
        catch (Exception exception)
        {
            _allowExit = false;
            UpdateStatusText.Text = "La recherche de mises à jour a échoué. Réessaie dans quelques instants.";
            SetStatus($"Mise à jour impossible : {exception.Message}");
        }
        finally
        {
            _updateInProgress = false;
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private static string FormatDisplayVersion(string packageVersion)
    {
        if (!Version.TryParse(packageVersion, out var version))
            return packageVersion;

        // Compatibilité avec l'ancien mapping public 0.NNN -> package 1.0.NNN.
        if (version.Major == 1 && version.Minor == 0 && version.Build > 0)
            return $"0.{version.Build}.0";

        // Mapping général : le major du package est décalé de +1 par rapport au SemVer public.
        if (version.Major >= 1)
            return $"{version.Major - 1}.{version.Minor}.{Math.Max(0, version.Build)}";

        return packageVersion;
    }

    private static string GetDisplayVersion() =>
        FormatDisplayVersion(typeof(MainWindow).Assembly.GetName().Version?.ToString() ?? "Version inconnue");

    private nint WindowProc(nint hwnd, uint msg, nuint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == Native.WM_HOTKEY)
        {
            _engine.TriggerRegisteredHotkey((int)wParam);
            return 0;
        }

        if (msg == Native.WM_TRAY_CALLBACK)
        {
            uint mouseMsg = (uint)lParam & 0xFFFF;
            if (mouseMsg == Native.WM_LBUTTONUP) ShowTrayFlyout();
            else if (mouseMsg == Native.WM_LBUTTONDBLCLK) RestoreFromTray();
            else if (mouseMsg == Native.WM_RBUTTONUP) ShowTrayMenu();
            return 0;
        }
        if (msg == Native.WM_COMMAND)
        {
            int cmd = (int)(wParam & 0xFFFF);
            if (cmd == Native.TRAY_OPEN) RestoreFromTray();
            else if (cmd == Native.TRAY_EXIT) ExitApplication();
            else if (cmd == Native.TRAY_CENTER_ACTIVE) QueueWindowOperation(() => _engine.CenterLastForeground());
            else if (cmd == Native.TRAY_CENTER_ALL) _ = CenterAllWindowsAsync();
            else if (cmd == Native.TRAY_NEXT_MONITOR) QueueWindowOperation(_engine.MoveLastForegroundToNextMonitor);
            else if (cmd == Native.TRAY_TOGGLE_AUTO) SetAutomatic(!_auto);
            return 0;
        }
        if (msg == Native.WM_CLOSE && !_allowExit && _engine.MinimizeToTrayOnClose)
        {
            _windowRefreshTimer.Stop();
            _overviewRefreshTimer.Stop();
            HideToTray();
            return 0;
        }
        return Native.DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    private void StartSingleInstanceListener()
    {
        try
        {
            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ActivateEventName);
            _activateWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                _activateEvent,
                (_, _) => DispatcherQueue.TryEnqueue(RestoreFromTray),
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }
        catch
        {
            // Ignore if the activation event cannot be registered.
        }
    }

    private void OnHotkeyTriggered(int hotkeyId)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (hotkeyId == WindowEngine.CenterHotkeyId) QueueWindowOperation(() => _engine.CenterLastForeground());
            else if (hotkeyId == WindowEngine.AutomaticHotkeyId) SetAutomatic(!_auto);
            else if (hotkeyId == WindowEngine.CenterAllHotkeyId) _ = CenterAllWindowsAsync();
            else if (hotkeyId == WindowEngine.NextMonitorHotkeyId) QueueWindowOperation(_engine.MoveLastForegroundToNextMonitor);
        });
    }

    private void OnForegroundWindowChanged(nint hwnd)
    {
        _engine.RememberForeground(hwnd);
        DispatcherQueue.TryEnqueue(() => _ = RefreshOverviewMetricsAsync());
    }

    private void OnWindowCentered() =>
        DispatcherQueue.TryEnqueue(UpdateOverviewSummaries);

    private void OnAutomaticStateChanged(bool enabled)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            UpdateAutoUi(enabled, updateStatus: false);
            if (!enabled) SetStatus("Le centrage automatique n’a pas pu démarrer.");
        });
    }

    private void AddTrayIcon()
    {
        if (_trayIconAdded) return;

        if (_trayIcon == 0 && !string.IsNullOrWhiteSpace(Environment.ProcessPath))
            _trayIcon = Native.ExtractIcon(0, Environment.ProcessPath, 0);

        var data = new Native.NOTIFYICONDATA
        {
            Size = (uint)Marshal.SizeOf<Native.NOTIFYICONDATA>(),
            Window = _hwnd,
            Id = 1,
            Flags = Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP,
            CallbackMessage = Native.WM_TRAY_CALLBACK,
            Icon = _trayIcon,
            Tip = GetTrayTooltip(_auto)
        };

        // Nettoyer uniquement l'identité HWND/ID de cette instance avant son inscription.
        Native.Shell_NotifyIcon(Native.NIM_DELETE, ref data);
        _trayIconAdded = Native.Shell_NotifyIcon(Native.NIM_ADD, ref data);
        if (!_trayIconAdded)
            _trayIconAdded = Native.Shell_NotifyIcon(Native.NIM_MODIFY, ref data);
    }

    private void UpdateTrayTooltip()
    {
        if (!_trayIconAdded) return;

        var data = new Native.NOTIFYICONDATA
        {
            Size = (uint)Marshal.SizeOf<Native.NOTIFYICONDATA>(),
            Window = _hwnd,
            Id = 1,
            Flags = Native.NIF_TIP,
            Tip = GetTrayTooltip(_auto)
        };
        Native.Shell_NotifyIcon(Native.NIM_MODIFY, ref data);
    }

    // Un libellé invariant évite de faire varier l'identité historique de l'icône.
    private static string GetTrayTooltip(bool autoEnabled) => "CENTRUM";

    private void RemoveTrayIcon()
    {
        if (_trayIconAdded)
        {
            var data = new Native.NOTIFYICONDATA { Size = (uint)Marshal.SizeOf<Native.NOTIFYICONDATA>(), Window = _hwnd, Id = 1 };
            Native.Shell_NotifyIcon(Native.NIM_DELETE, ref data);
            _trayIconAdded = false;
        }

        if (_trayIcon != 0)
        {
            Native.DestroyIcon(_trayIcon);
            _trayIcon = 0;
        }
    }

    private void ShowTrayFlyout()
    {
        if (_trayFlyout is not null)
        {
            try { _trayFlyout.Close(); } catch { }
            _trayFlyout = null;
            return;
        }

        var flyout = new TrayFlyoutWindow(
            Root.ActualTheme,
            _auto,
            openMain: RestoreFromTray,
            openPage: tag =>
            {
                RestoreFromTray();
                SelectNavigationTag(tag);
            },
            centerActive: () => QueueWindowOperation(() => _engine.CenterLastForeground()),
            centerAll: () => _ = CenterAllWindowsAsync(),
            nextMonitor: () => QueueWindowOperation(_engine.MoveLastForegroundToNextMonitor),
            toggleAuto: () => SetAutomatic(!_auto),
            reconcileMods: () =>
            {
                if (NativeModManager.HasEnabledNativeMods() && !_nativeModsTimer.IsRunning)
                    _nativeModsTimer.Start();
                _ = ReconcileNativeModsAsync(refreshUi: ModsPage.Visibility == Visibility.Visible);
            },
            exitApp: ExitApplication);
        flyout.Closed += (_, _) => _trayFlyout = null;
        _trayFlyout = flyout;
        flyout.Activate();
    }

    private void SelectNavigationTag(string tag)
    {
        foreach (var item in AppNavigation.MenuItems.OfType<NavigationViewItem>()
            .Concat(AppNavigation.FooterMenuItems.OfType<NavigationViewItem>()))
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.Ordinal))
            {
                AppNavigation.SelectedItem = item;
                return;
            }
        }
    }

    private void ShowTrayMenu()
    {
        if (!Native.GetCursorPos(out var point)) return;
        nint menu = Native.CreatePopupMenu();
        Native.AppendMenu(menu, Native.MF_STRING, Native.TRAY_CENTER_ACTIVE, "Centrer la fenêtre active");
        Native.AppendMenu(menu, Native.MF_STRING, Native.TRAY_NEXT_MONITOR, "Déplacer sur l’écran suivant");
        Native.AppendMenu(menu, Native.MF_STRING, Native.TRAY_CENTER_ALL, "Centrer toutes les fenêtres");
        Native.AppendMenu(menu, Native.MF_STRING | (_auto ? Native.MF_CHECKED : 0u), Native.TRAY_TOGGLE_AUTO, "Centrage automatique");
        Native.AppendMenu(menu, Native.MF_SEPARATOR, 0, null);
        Native.AppendMenu(menu, Native.MF_STRING, Native.TRAY_OPEN, "Ouvrir CENTRUM");
        Native.AppendMenu(menu, Native.MF_STRING, Native.TRAY_EXIT, "Quitter Centrum");
        Native.SetMenuDefaultItem(menu, Native.TRAY_OPEN, 0);
        Native.SetForegroundWindow(_hwnd);
        Native.TrackPopupMenu(menu, Native.TPM_RIGHTBUTTON, point.X, point.Y, 0, _hwnd, 0);
        Native.DestroyMenu(menu);
    }

    private void ExitApplication()
    {
        _allowExit = true;
        Application.Current.Exit();
    }

    private void RestoreFromTray()
    {
        _hasHandledLaunch = true;
        _trayHideTimer.Stop();
        _isHiddenToTray = false;
        ShowWindow(_hwnd, SW_RESTORE);
        Activate();
        Native.SetForegroundWindow(_hwnd);
        if (OverviewPage.Visibility == Visibility.Visible)
            _overviewRefreshTimer.Start();
        if (RulesPage.Visibility == Visibility.Visible)
        {
            _windowRefreshTimer.Start();
            _ = RefreshOpenWindowsAsync();
        }
        _ = RefreshOverviewMetricsAsync();
    }

    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int command);

    private void AutoToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        SetAutomatic(AutoToggle.IsOn);
    }

    private void SetAutomatic(bool enabled)
    {
        bool actual = _engine.SetAutomatic(enabled);
        UpdateAutoUi(actual, updateStatus: true, requested: enabled);
    }

    private void UpdateAutoUi(bool enabled, bool updateStatus, bool requested = false)
    {
        _auto = enabled;
        AutoToggle.Toggled -= AutoToggle_Toggled;
        AutoToggle.IsOn = enabled;
        AutoToggle.Toggled += AutoToggle_Toggled;

        AutoDescription.Text = enabled
            ? "Actif. Les nouvelles fenêtres compatibles sont centrées."
            : "En pause. Active-le pour centrer chaque nouvelle fenêtre.";

        var dotBrush = ResolveThemeBrush(enabled ? "SuccessDotBrush" : "SecondaryTextBrush");
        var pillBrush = ResolveThemeBrush(enabled ? "SuccessPillBrush" : "NeutralPillBrush");
        var pillTextBrush = ResolveThemeBrush(enabled ? "SuccessTextBrush" : "PageTextBrush");

        HeroAutoDot.Fill = dotBrush;
        HeroAutoBadge.Background = pillBrush;
        HeroAutoBadgeText.Foreground = pillTextBrush;
        HeroAutoBadgeText.Text = enabled ? "Centrage auto actif" : "En pause";

        PaneAutoDot.Foreground = dotBrush;
        PaneAutoLabel.Text = enabled ? "Centrage auto : Actif" : "Centrage auto : Pause";

        UpdateTrayTooltip();
        UpdateOverviewSummaries();

        if (updateStatus)
        {
            SetStatus(enabled
                ? "Le centrage automatique est actif."
                : requested ? "Impossible de démarrer le centrage automatique." : "Le centrage automatique est en pause.");
        }
    }

    private void QueueWindowOperation(Action operation)
    {
        if (_isClosing) return;

        // Exécute les opérations de placement hors du thread UI et les sérialise.
        _ = Task.Run(async () =>
        {
            await _windowOperationGate.WaitAsync().ConfigureAwait(false);
            try
            {
                // Ignore aussi les opérations déjà en file lorsque la fermeture a commencé.
                if (_isClosing) return;
                operation();
            }
            catch (Exception exception)
            {
                Debug.WriteLine($"Échec d’une opération de positionnement : {exception}");
                SetStatus("Une opération de positionnement a échoué. Consulte les diagnostics de CENTRUM.");
            }
            finally
            {
                _windowOperationGate.Release();
            }
        });
    }

    private void SetStatus(string text) => DispatcherQueue.TryEnqueue(() => StatusText.Text = text);

    private void RefreshShortcutUi()
    {
        CenterHotkeyButton.Content = _engine.CenterShortcutLabel;
        AutoHotkeyButton.Content = _engine.AutomaticShortcutLabel;
        CenterAllHotkeyButton.Content = _engine.CenterAllShortcutLabel;
        NextMonitorHotkeyButton.Content = _engine.NextMonitorShortcutLabel;

        OverviewCenterShortcutBadge.Text = _engine.CenterShortcutLabel;
        OverviewAutoShortcutBadge.Text = _engine.AutomaticShortcutLabel;
        OverviewCenterAllShortcutBadge.Text = _engine.CenterAllShortcutLabel;

        UpdateHotkeyRow(CenterHotkeyStatus, CenterAutoFixBtn, WindowEngine.CenterHotkeyId);
        UpdateHotkeyRow(AutoHotkeyStatus, AutoAutoFixBtn, WindowEngine.AutomaticHotkeyId);
        UpdateHotkeyRow(CenterAllHotkeyStatus, CenterAllAutoFixBtn, WindowEngine.CenterAllHotkeyId);
        UpdateHotkeyRow(NextMonitorHotkeyStatus, NextMonitorAutoFixBtn, WindowEngine.NextMonitorHotkeyId);
        UpdateOverviewSummaries();
    }

    private void UpdateHotkeyRow(TextBlock label, Button autoFixButton, int id)
    {
        bool ok = _engine.IsHotkeyRegistered(id);
        bool fallback = _engine.IsHotkeyFallbackActive(id);
        label.Text = ok
            ? "Actif globalement"
            : fallback
                ? "Actif via relais clavier (combinaison déjà utilisée par Windows/un autre logiciel)"
                : "Conflit détecté — déjà réservé par une autre application";
        label.Foreground = ResolveThemeBrush(ok ? "SuccessTextBrush" : "WarningTextBrush");
        autoFixButton.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void CenterHotkeyButton_Click(object sender, RoutedEventArgs e) => await EditHotkeyAsync(WindowEngine.CenterHotkeyId);
    private async void AutoHotkeyButton_Click(object sender, RoutedEventArgs e) => await EditHotkeyAsync(WindowEngine.AutomaticHotkeyId);
    private async void CenterAllHotkeyButton_Click(object sender, RoutedEventArgs e) => await EditHotkeyAsync(WindowEngine.CenterAllHotkeyId);
    private async void NextMonitorHotkeyButton_Click(object sender, RoutedEventArgs e) => await EditHotkeyAsync(WindowEngine.NextMonitorHotkeyId);

    private void ResetCenterHotkey_Click(object sender, RoutedEventArgs e) => ResetSingleHotkey(WindowEngine.CenterHotkeyId);
    private void ResetAutoHotkey_Click(object sender, RoutedEventArgs e) => ResetSingleHotkey(WindowEngine.AutomaticHotkeyId);
    private void ResetCenterAllHotkey_Click(object sender, RoutedEventArgs e) => ResetSingleHotkey(WindowEngine.CenterAllHotkeyId);
    private void ResetNextMonitorHotkey_Click(object sender, RoutedEventArgs e) => ResetSingleHotkey(WindowEngine.NextMonitorHotkeyId);

    private void AutoFixCenterHotkey_Click(object sender, RoutedEventArgs e) => AutoFixHotkey(WindowEngine.CenterHotkeyId);
    private void AutoFixAutoHotkey_Click(object sender, RoutedEventArgs e) => AutoFixHotkey(WindowEngine.AutomaticHotkeyId);
    private void AutoFixCenterAllHotkey_Click(object sender, RoutedEventArgs e) => AutoFixHotkey(WindowEngine.CenterAllHotkeyId);
    private void AutoFixNextMonitorHotkey_Click(object sender, RoutedEventArgs e) => AutoFixHotkey(WindowEngine.NextMonitorHotkeyId);

    private void AutoFixHotkey(int id)
    {
        bool ok = _engine.FindAvailableShortcut(id);
        RefreshShortcutUi();
        SetStatus(ok
            ? $"Raccourci disponible assigné : {_engine.GetShortcutLabel(id)}."
            : "Aucune combinaison libre trouvée automatiquement.");
    }

    private void RetryHotkeysButton_Click(object sender, RoutedEventArgs e)
    {
        int active = _engine.RetryFailedHotkeys();
        RefreshShortcutUi();
        SetStatus($"{active}/{WindowEngine.AllHotkeyIds.Length} raccourcis globaux actifs.");
    }

    private void ResetSingleHotkey(int id)
    {
        bool ok = _engine.ResetHotkey(id);
        RefreshShortcutUi();
        SetStatus(ok ? "Raccourci réinitialisé." : "Le raccourci par défaut est déjà utilisé par une autre application.");
    }

    private void ResetAllHotkeysButton_Click(object sender, RoutedEventArgs e)
    {
        bool allOk = true;
        foreach (int id in WindowEngine.AllHotkeyIds)
            allOk &= _engine.ResetHotkey(id);

        RefreshShortcutUi();
        SetStatus(allOk
            ? "Tous les raccourcis ont été réinitialisés."
            : "Certains raccourcis par défaut sont en conflit avec d’autres logiciels.");
    }

    private async Task EditHotkeyAsync(int id)
    {
        uint currentKey = _engine.GetShortcutKey(id);
        int currentModifiers = _engine.GetShortcutModifiers(id);

        var keySelector = new ComboBox
        {
            Width = 240,
            ItemsSource = WindowEngine.SupportedShortcutKeys,
            DisplayMemberPath = nameof(WindowEngine.ShortcutKeyOption.Label),
            SelectedItem = WindowEngine.SupportedShortcutKeys.FirstOrDefault(k => k.VirtualKey == currentKey)
                ?? WindowEngine.SupportedShortcutKeys[0]
        };

        var ctrl = new CheckBox { Content = "Ctrl", IsChecked = (currentModifiers & Native.MOD_CONTROL) != 0, Margin = new Thickness(0, 0, 14, 0) };
        var shift = new CheckBox { Content = "Maj", IsChecked = (currentModifiers & Native.MOD_SHIFT) != 0, Margin = new Thickness(0, 0, 14, 0) };
        var alt = new CheckBox { Content = "Alt", IsChecked = (currentModifiers & Native.MOD_ALT) != 0, Margin = new Thickness(0, 0, 14, 0) };
        var win = new CheckBox { Content = "Win", IsChecked = (currentModifiers & Native.MOD_WIN) != 0 };

        var preview = new TextBlock
        {
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = ResolveThemeBrush("AccentTextBrush")
        };

        void UpdatePreview()
        {
            int mods = (ctrl.IsChecked == true ? Native.MOD_CONTROL : 0)
                     | (shift.IsChecked == true ? Native.MOD_SHIFT : 0)
                     | (alt.IsChecked == true ? Native.MOD_ALT : 0)
                     | (win.IsChecked == true ? Native.MOD_WIN : 0);
            var selected = keySelector.SelectedItem as WindowEngine.ShortcutKeyOption;
            preview.Text = mods == 0
                ? "Sélectionne au moins un modificateur (Ctrl, Maj, Alt ou Win)."
                : $"Combinaison : {WindowEngine.FormatShortcut(mods, selected?.VirtualKey ?? currentKey)}";
        }

        ctrl.Checked += (_, _) => UpdatePreview();
        ctrl.Unchecked += (_, _) => UpdatePreview();
        shift.Checked += (_, _) => UpdatePreview();
        shift.Unchecked += (_, _) => UpdatePreview();
        alt.Checked += (_, _) => UpdatePreview();
        alt.Unchecked += (_, _) => UpdatePreview();
        win.Checked += (_, _) => UpdatePreview();
        win.Unchecked += (_, _) => UpdatePreview();
        keySelector.SelectionChanged += (_, _) => UpdatePreview();
        UpdatePreview();

        var content = new StackPanel { Spacing = 14 };
        content.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { ctrl, shift, alt, win } });
        content.Children.Add(keySelector);
        content.Children.Add(preview);

        var dialog = new ContentDialog
        {
            Title = "Personnaliser le raccourci",
            Content = content,
            PrimaryButtonText = "Enregistrer",
            CloseButtonText = "Annuler",
            XamlRoot = Root.XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        int modifiers = (ctrl.IsChecked == true ? Native.MOD_CONTROL : 0)
                      | (shift.IsChecked == true ? Native.MOD_SHIFT : 0)
                      | (alt.IsChecked == true ? Native.MOD_ALT : 0)
                      | (win.IsChecked == true ? Native.MOD_WIN : 0);
        if (modifiers == 0)
        {
            SetStatus("Sélectionne au moins un modificateur : Ctrl, Maj, Alt ou Win.");
            return;
        }

        if (keySelector.SelectedItem is not WindowEngine.ShortcutKeyOption chosenKey) return;

        if (_engine.ChangeHotkey(id, modifiers, chosenKey.VirtualKey))
        {
            RefreshShortcutUi();
            SetStatus(_engine.SettingsSaved ? "Raccourci enregistré." : "Raccourci modifié, mais non enregistré.");
        }
        else
        {
            RefreshShortcutUi();
            SetStatus("Ce raccourci est déjà utilisé. Choisis-en un autre.");
        }
    }

    private static class Native
    {
        internal const int WM_HOTKEY = 0x0312, WM_CLOSE = 0x0010, WM_COMMAND = 0x0111, WM_APP = 0x8000, WM_TRAY_CALLBACK = WM_APP + 1;
        internal const uint WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONUP = 0x0205;
        internal const int MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8;
        internal const int TRAY_OPEN = 1001, TRAY_EXIT = 1002, TRAY_CENTER_ACTIVE = 1003, TRAY_CENTER_ALL = 1004, TRAY_TOGGLE_AUTO = 1005, TRAY_NEXT_MONITOR = 1006;
        internal const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4;
        internal const uint MF_STRING = 0, MF_CHECKED = 0x0008, MF_SEPARATOR = 0x800, TPM_RIGHTBUTTON = 2;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct NOTIFYICONDATA
        {
            internal uint Size;
            internal nint Window;
            internal uint Id;
            internal uint Flags;
            internal uint CallbackMessage;
            internal nint Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Tip;
        }

        [StructLayout(LayoutKind.Sequential)] internal struct POINT { internal int X; internal int Y; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] internal static extern bool Shell_NotifyIcon(uint message, ref NOTIFYICONDATA data);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] internal static extern nint ExtractIcon(nint instance, string file, uint index);
        [DllImport("user32.dll")] internal static extern bool DestroyIcon(nint hIcon);
        [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(nint hwnd);
        [DllImport("user32.dll")] internal static extern nint CreatePopupMenu();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern bool AppendMenu(nint menu, uint flags, nuint id, string? text);
        [DllImport("user32.dll")] internal static extern bool SetMenuDefaultItem(nint menu, uint item, uint byPosition);
        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out POINT point);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint hwnd);
        [DllImport("user32.dll")] internal static extern bool TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint hwnd, nint rect);
        [DllImport("user32.dll")] internal static extern bool DestroyMenu(nint menu);
        [DllImport("comctl32.dll")] internal static extern bool SetWindowSubclass(nint hWnd, WindowEngine.SubclassProc callback, nuint id, nuint data);
        [DllImport("comctl32.dll")] internal static extern bool RemoveWindowSubclass(nint hWnd, WindowEngine.SubclassProc callback, nuint id);
        [DllImport("comctl32.dll")] internal static extern nint DefSubclassProc(nint hWnd, uint msg, nuint wParam, nint lParam);
    }

    public sealed record RuleRow(string ProcessName, string Behavior, Brush BadgeBrush, Brush BadgeTextBrush);

    public sealed record DetectedWindowRow(
        nint Handle,
        long HandleValue,
        string Title,
        string ProcessName,
        string WindowMeta,
        bool? CenterAutomatically,
        bool IsMaximized,
        bool IsFullscreen,
        string RuleLabel,
        Brush RuleBadgeBrush,
        Brush RuleBadgeTextBrush);
}
