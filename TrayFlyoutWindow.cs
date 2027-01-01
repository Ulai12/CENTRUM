using System.Runtime.InteropServices;
using Centrum.Mods;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using WinRT.Interop;

namespace Centrum;

public sealed class TrayFlyoutWindow : Window
{
    private readonly Action _openMain;
    private readonly Action<string> _openPage;
    private readonly Action _centerActive;
    private readonly Action _centerAll;
    private readonly Action _nextMonitor;
    private readonly Action _toggleAuto;
    private readonly Action _reconcileMods;
    private readonly Action _exitApp;
    private readonly bool _autoEnabled;

    public TrayFlyoutWindow(
        ElementTheme theme,
        bool autoEnabled,
        Action openMain,
        Action<string> openPage,
        Action centerActive,
        Action centerAll,
        Action nextMonitor,
        Action toggleAuto,
        Action reconcileMods,
        Action exitApp)
    {
        _autoEnabled = autoEnabled;
        _openMain = openMain;
        _openPage = openPage;
        _centerActive = centerActive;
        _centerAll = centerAll;
        _nextMonitor = nextMonitor;
        _toggleAuto = toggleAuto;
        _reconcileMods = reconcileMods;
        _exitApp = exitApp;

        Title = "CENTRUM · Accès rapide";
        SystemBackdrop = new DesktopAcrylicBackdrop();

        var root = BuildUi();
        root.RequestedTheme = theme;
        Content = root;

        ConfigureWindow();
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
                Close();
        };
    }

    private Border BuildUi()
    {
        var mainStack = new StackPanel { Spacing = 14 };

        // Top bar: "Accès rapide" + status pill + "Plus >"
        var topBar = new Grid { ColumnSpacing = 8 };
        var titleStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = "Accès rapide",
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = ResolveBrush("PageTextBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });
        titleStack.Children.Add(new Border
        {
            Background = ResolveBrush("BrandSoftBrush"),
            CornerRadius = new CornerRadius(99),
            Padding = new Thickness(7, 2, 7, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "0.20.0",
                FontSize = 10,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = ResolveBrush("AccentTextBrush")
            }
        });
        topBar.Children.Add(titleStack);
        var moreBtn = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            Padding = new Thickness(10, 4, 10, 4),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                Children =
                {
                    new TextBlock { Text = "Plus", FontSize = 12 },
                    new FontIcon { Glyph = "\uE76C", FontSize = 10, VerticalAlignment = VerticalAlignment.Center }
                }
            }
        };
        moreBtn.Click += (_, _) => { Close(); _openMain(); };
        topBar.Children.Add(moreBtn);
        mainStack.Children.Add(topBar);

        // Quick action tiles (2x2 grid like PowerToys)
        var tilesGrid = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        tilesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tilesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tilesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        tilesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        AddTile(tilesGrid, 0, 0, "\uE740", "Centrer la fenêtre", false, () => { Close(); _centerActive(); });
        AddTile(tilesGrid, 0, 1, "\uE945", _autoEnabled ? "Centrage auto : Actif" : "Centrage auto : Pause", _autoEnabled, () => { Close(); _toggleAuto(); });
        AddTile(tilesGrid, 1, 0, "\uE737", "Tout centrer", false, () => { Close(); _centerAll(); });
        AddTile(tilesGrid, 1, 1, "\uE7F4", "Écran suivant", false, () => { Close(); _nextMonitor(); });
        mainStack.Children.Add(tilesGrid);

        // Background Mods quick management
        string installRoot = NativeModManager.GetInstallRoot();
        var nativeMods = NativeModManager.LoadInstalledMods(installRoot);
        var githubMods = GitHubModManager.LoadInstalledMods(installRoot);

        mainStack.Children.Add(new TextBlock
        {
            Text = "MODS EN ARRIÈRE-PLAN",
            FontSize = 10,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = ResolveBrush("AccentTextBrush")
        });

        var modsPanel = new StackPanel { Spacing = 6 };
        if (nativeMods.Count == 0 && githubMods.Count == 0)
        {
            modsPanel.Children.Add(new TextBlock
            {
                Text = "Aucun mod installé. Ouvrez Mods pour en ajouter.",
                FontSize = 12,
                Foreground = ResolveBrush("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap
            });
        }
        else
        {
            foreach (NativeModDescriptor mod in nativeMods.Take(4))
            {
                bool enabled = ModLifecycleStore.IsEnabled(mod.Id);
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var labelStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                labelStack.Children.Add(new TextBlock { Text = mod.Name, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = ResolveBrush("PageTextBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
                labelStack.Children.Add(new TextBlock { Text = $"DLL · {NativeModManager.GetRuntimeState(mod.Id).LastStatus}", FontSize = 10, Foreground = ResolveBrush("SecondaryTextBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
                row.Children.Add(labelStack);

                var toggle = new ToggleSwitch { IsOn = enabled, OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
                toggle.Toggled += (_, _) =>
                {
                    ModLifecycleStore.SetEnabled(mod.Id, toggle.IsOn);
                    _reconcileMods();
                };
                Grid.SetColumn(toggle, 1);
                row.Children.Add(toggle);

                modsPanel.Children.Add(new Border
                {
                    Background = ResolveBrush("CardSurfaceBrush"),
                    BorderBrush = ResolveBrush("CardStrokeBrush"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 6, 10, 6),
                    Child = row
                });
            }

            foreach (GitHubModDescriptor mod in githubMods.Take(3))
            {
                bool enabled = ModLifecycleStore.IsEnabled(mod.Id);
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var labelStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                labelStack.Children.Add(new TextBlock { Text = mod.Name, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = ResolveBrush("PageTextBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
                labelStack.Children.Add(new TextBlock { Text = $"GitHub · v{mod.Version}", FontSize = 10, Foreground = ResolveBrush("SecondaryTextBrush") });
                row.Children.Add(labelStack);

                var launchBtn = new Button { Content = "Lancer", IsEnabled = enabled, Padding = new Thickness(10, 4, 10, 4), FontSize = 11 };
                launchBtn.Click += (_, _) =>
                {
                    GitHubModManager.LaunchMod(installRoot, mod);
                    Close();
                };
                Grid.SetColumn(launchBtn, 1);
                row.Children.Add(launchBtn);

                modsPanel.Children.Add(new Border
                {
                    Background = ResolveBrush("CardSurfaceBrush"),
                    BorderBrush = ResolveBrush("CardStrokeBrush"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 6, 10, 6),
                    Child = row
                });
            }
        }

        mainStack.Children.Add(modsPanel);

        // Footer bar (PowerToys-style bottom icons)
        var footer = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        var leftInfo = new TextBlock
        {
            Text = "CENTRUM · Arrière-plan actif",
            FontSize = 11,
            Foreground = ResolveBrush("SecondaryTextBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };
        footer.Children.Add(leftInfo);

        var footerIcons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right };
        footerIcons.Children.Add(CreateFooterIconButton("\uE7C1", "Ouvrir Mods", () => { Close(); _openPage("mods"); }));
        footerIcons.Children.Add(CreateFooterIconButton("\uE713", "Paramètres", () => { Close(); _openPage("settings"); }));
        footerIcons.Children.Add(CreateFooterIconButton("\uE7E8", "Quitter CENTRUM", () => { Close(); _exitApp(); }));
        footer.Children.Add(footerIcons);

        mainStack.Children.Add(footer);

        return new Border
        {
            Padding = new Thickness(16),
            Background = ResolveBrush("ContentDialogBackground"),
            BorderBrush = ResolveBrush("CardStrokeBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Child = mainStack
        };
    }

    private void AddTile(Grid grid, int row, int col, string glyph, string label, bool highlighted, Action onClick)
    {
        var btn = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(8, 12, 8, 12),
            CornerRadius = new CornerRadius(8),
            Background = highlighted ? ResolveBrush("BrandSoftBrush") : ResolveBrush("CardSurfaceBrush"),
            BorderBrush = ResolveBrush("CardStrokeBrush"),
            BorderThickness = new Thickness(1),
            Content = new StackPanel
            {
                Spacing = 6,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    new FontIcon
                    {
                        Glyph = glyph,
                        FontSize = 18,
                        Foreground = highlighted ? ResolveBrush("AccentTextBrush") : ResolveBrush("PageTextBrush"),
                        HorizontalAlignment = HorizontalAlignment.Center
                    },
                    new TextBlock
                    {
                        Text = label,
                        FontSize = 11,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        Foreground = ResolveBrush("PageTextBrush"),
                        TextAlignment = TextAlignment.Center,
                        TextWrapping = TextWrapping.Wrap
                    }
                }
            }
        };
        btn.Click += (_, _) => onClick();
        Grid.SetRow(btn, row);
        Grid.SetColumn(btn, col);
        grid.Children.Add(btn);
    }

    private Button CreateFooterIconButton(string glyph, string tooltip, Action onClick)
    {
        var btn = new Button
        {
            Padding = new Thickness(8, 6, 8, 6),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Content = new FontIcon { Glyph = glyph, FontSize = 14, Foreground = ResolveBrush("SecondaryTextBrush") }
        };
        ToolTipService.SetToolTip(btn, tooltip);
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private Brush ResolveBrush(string key)
    {
        if (Application.Current.Resources.TryGetValue(key, out object value) && value is Brush brush)
            return brush;
        return new SolidColorBrush(Colors.Gray);
    }

    private void ConfigureWindow()
    {
        try
        {
            nint hwnd = WindowNative.GetWindowHandle(this);
            var id = Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = AppWindow.GetFromWindowId(id);

            if (appWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.IsResizable = false;
                presenter.IsMaximizable = false;
                presenter.IsMinimizable = false;
                presenter.IsAlwaysOnTop = true;
                presenter.SetBorderAndTitleBar(false, false);
            }

            // Coins arrondis Windows 11 (DWMWCP_ROUND = 2)
            int cornerPref = 2;
            DwmSetWindowAttribute(hwnd, 33, ref cornerPref, sizeof(int));

            var area = DisplayArea.GetFromWindowId(id, DisplayAreaFallback.Primary).WorkArea;
            const int width = 360;
            const int height = 430;
            appWindow.Resize(new SizeInt32(width, height));
            appWindow.Move(new PointInt32(
                area.X + Math.Max(0, area.Width - width - 12),
                area.Y + Math.Max(0, area.Height - height - 12)));
        }
        catch { }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);
}
