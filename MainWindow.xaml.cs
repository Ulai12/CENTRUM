using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Runtime.InteropServices;
using System.Text;
using WinRT.Interop;
using Velopack;
using Velopack.Sources;
using Velopack.Exceptions;

namespace Centrum;

public sealed partial class MainWindow : Window
{
    private readonly WindowEngine _engine;
    private readonly nint _hwnd;
    private readonly WindowEngine.SubclassProc _subclass;
    private bool _auto;
    private bool _allowExit;
    private bool _hasCenteredOnLaunch;


    public MainWindow()
    {
        InitializeComponent();
        _hwnd = WindowNative.GetWindowHandle(this);
        _engine = new WindowEngine(_hwnd, SetStatus);
        _subclass = WindowProc;
        Native.SetWindowSubclass(_hwnd, _subclass, 1, 0);
        CenterHotkeyButton.Content = _engine.CenterShortcutLabel;
        AutoHotkeyButton.Content = _engine.AutomaticShortcutLabel;
        _engine.RegisterHotkeys();
        AddTrayIcon();
        _engine.ForegroundWindowChanged += OnForegroundWindowChanged;
        Activated += (_, _) =>
        {
            _engine.PrimeForegroundTarget();
            if (_hasCenteredOnLaunch) return;
            _hasCenteredOnLaunch = true;
            DispatcherQueue.TryEnqueue(_engine.CenterMainWindow);
        };
        Closed += (_, _) => { RemoveTrayIcon(); _engine.Dispose(); Native.RemoveWindowSubclass(_hwnd, _subclass, 1); };
    }

    private nint WindowProc(nint hwnd, uint msg, nuint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == Native.WM_TRAY_CALLBACK)
        {
            if ((uint)lParam == Native.WM_LBUTTONDBLCLK) RestoreFromTray();
            else if ((uint)lParam == Native.WM_RBUTTONUP) ShowTrayMenu();
            return 0;
        }
        if (msg == Native.WM_COMMAND)
        {
            if ((int)wParam == Native.TRAY_OPEN) RestoreFromTray();
            if ((int)wParam == Native.TRAY_EXIT) ExitApplication();
            return 0;
        }
        if (msg == Native.WM_CLOSE && !_allowExit)
        {
            ShowWindow(_hwnd, 0);
            return 0;
        }
        if (msg == Native.WM_HOTKEY)
        {
            if (wParam == 1) _engine.CenterLastForeground();
            if (wParam == 2) SetAutomatic(!_auto);
            return 0;
        }
        return Native.DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    internal async Task CheckForUpdatesAsync()
    {
        try
        {
            var updates = new UpdateManager(new GithubSource("https://github.com/Ulai12/CENTRUM", accessToken: null, prerelease: false));
            if (!updates.IsInstalled) return;
            var update = await updates.CheckForUpdatesAsync();
            if (update is null) return;

            var dialog = new ContentDialog
            {
                Title = $"Mise à jour {FormatDisplayVersion(update.TargetFullRelease.Version.ToString())}",
                Content = "Une nouvelle version de Centrum est prête à être installée.",
                PrimaryButtonText = "Mettre à jour",
                CloseButtonText = "Plus tard",
                XamlRoot = Root.XamlRoot
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

            SetStatus("Téléchargement de la mise à jour…");
            await updates.DownloadUpdatesAsync(update);
            updates.ApplyUpdatesAndRestart(update);
        }
        catch (NotInstalledException)
        {
            // Development builds are not installed with Velopack.
        }
        catch
        {
            SetStatus("Impossible de vérifier les mises à jour pour le moment.");
        }
    }

    private static string FormatDisplayVersion(string packageVersion)
    {
        if (Version.TryParse(packageVersion, out var version) && version.Major == 1 && version.Minor == 0 && version.Build > 0)
            return $"0.{version.Build:000}";
        return packageVersion;
    }

    private void OnForegroundWindowChanged(nint hwnd) => _engine.RememberForeground(hwnd);
    private void CenterButton_Click(object sender, RoutedEventArgs e) => _engine.CenterLastForeground();
    private void QuitButton_Click(object sender, RoutedEventArgs e) => ExitApplication();
    private void AddTrayIcon()
    {
        var data = new Native.NOTIFYICONDATA
        {
            Size = (uint)Marshal.SizeOf<Native.NOTIFYICONDATA>(),
            Window = _hwnd,
            Id = 1,
            Flags = Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP,
            CallbackMessage = Native.WM_TRAY_CALLBACK,
            Icon = Native.ExtractIcon(0, Environment.ProcessPath!, 0),
            Tip = "Centrum — centrage des fenêtres"
        };
        Native.Shell_NotifyIcon(Native.NIM_ADD, ref data);
    }

    private void RemoveTrayIcon()
    {
        var data = new Native.NOTIFYICONDATA { Size = (uint)Marshal.SizeOf<Native.NOTIFYICONDATA>(), Window = _hwnd, Id = 1 };
        Native.Shell_NotifyIcon(Native.NIM_DELETE, ref data);
    }

    private void ShowTrayMenu()
    {
        if (!Native.GetCursorPos(out var point)) return;
        nint menu = Native.CreatePopupMenu();
        Native.AppendMenu(menu, Native.MF_STRING, Native.TRAY_OPEN, "Ouvrir Centrum");
        Native.AppendMenu(menu, Native.MF_SEPARATOR, 0, null);
        Native.AppendMenu(menu, Native.MF_STRING, Native.TRAY_EXIT, "Quitter Centrum");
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
        ShowWindow(_hwnd, 5);
        Activate();
    }
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int command);
    private void AutoToggle_Toggled(object sender, RoutedEventArgs e) => SetAutomatic(AutoToggle.IsOn);
    private void SetAutomatic(bool enabled)
    {
        _auto = _engine.SetAutomatic(enabled);
        AutoToggle.Toggled -= AutoToggle_Toggled;
        AutoToggle.IsOn = _auto;
        AutoToggle.Toggled += AutoToggle_Toggled;
        AutoDescription.Text = _auto ? "Actif. Les nouvelles fenêtres seront centrées." : "En pause. Active-le quand tu en as besoin.";
        SetStatus(_auto ? "Le centrage automatique est actif." : enabled ? "Impossible de démarrer le centrage automatique." : "Le centrage automatique est en pause.");
    }
    private void SetStatus(string text) => DispatcherQueue.TryEnqueue(() => StatusText.Text = text);

    private async void RulesButton_Click(object sender, RoutedEventArgs e)
    {
        var process = new TextBox { PlaceholderText = "Nom du processus, ex. firefox", Width = 320 };
        var center = new CheckBox { Content = "Centrer automatiquement ses fenêtres", IsChecked = true };
        var existing = string.Join(Environment.NewLine, _engine.AppRules.Select(rule => $"{rule.ProcessName} : {(rule.CenterAutomatically ? "centrage auto" : "ignorée")}"));
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new TextBlock { Text = "Ajoute une règle par nom de processus. Le nom ne contient pas .exe." });
        content.Children.Add(process);
        content.Children.Add(center);
        if (!string.IsNullOrWhiteSpace(existing)) content.Children.Add(new TextBlock { Text = "Règles enregistrées :" + Environment.NewLine + existing, TextWrapping = TextWrapping.Wrap });
        var dialog = new ContentDialog { Title = "Règles par application", Content = content, PrimaryButtonText = "Enregistrer", CloseButtonText = "Fermer", XamlRoot = Root.XamlRoot };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        if (string.IsNullOrWhiteSpace(process.Text)) { SetStatus("Entre le nom du processus de l’application."); return; }
        _engine.SetAppRule(process.Text, center.IsChecked == true);
        SetStatus(_engine.SettingsSaved ? "Règle d’application enregistrée." : "La règle n’a pas pu être enregistrée sur le disque.");
    }
    private async void CenterHotkeyButton_Click(object sender, RoutedEventArgs e) => await EditHotkeyAsync(1);
    private async void AutoHotkeyButton_Click(object sender, RoutedEventArgs e) => await EditHotkeyAsync(2);

    private async Task EditHotkeyAsync(int id)
    {
        var key = new ComboBox { Width = 220, ItemsSource = Enumerable.Range(1, 12).Select(i => "F" + i).ToList(), SelectedIndex = _engine.GetShortcutKeyIndex(id) };
        int currentModifiers = _engine.GetShortcutModifiers(id);
        var ctrl = new CheckBox { Content = "Ctrl", IsChecked = (currentModifiers & Native.MOD_CONTROL) != 0, Margin = new Thickness(0, 0, 12, 0) };
        var shift = new CheckBox { Content = "Shift", IsChecked = (currentModifiers & Native.MOD_SHIFT) != 0 };
        var row = new StackPanel { Spacing = 12 };
        row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { ctrl, shift } });
        row.Children.Add(key);
        var dialog = new ContentDialog { Title = "Personnaliser le raccourci", Content = row, PrimaryButtonText = "Enregistrer", CloseButtonText = "Annuler", XamlRoot = Root.XamlRoot };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        int modifiers = (ctrl.IsChecked == true ? Native.MOD_CONTROL : 0) | (shift.IsChecked == true ? Native.MOD_SHIFT : 0);
        if (modifiers == 0) { SetStatus("Sélectionne Ctrl ou Maj pour créer un raccourci global."); return; }
        uint vk = (uint)Enum.Parse<ConsoleKey>(key.SelectedItem!.ToString()!);
        if (_engine.ChangeHotkey(id, modifiers, vk))
        {
            string label = (ctrl.IsChecked == true ? "Ctrl + " : "") + (shift.IsChecked == true ? "Maj + " : "") + key.SelectedItem;
            if (id == 1) CenterHotkeyButton.Content = label; else AutoHotkeyButton.Content = label;
            SetStatus(_engine.SettingsSaved ? "Raccourci enregistré." : "Raccourci modifié, mais impossible d’enregistrer ses paramètres.");
        }
        else SetStatus("Ce raccourci est déjà utilisé. Choisis-en un autre.");
    }

    private static class Native
    {
        internal const int WM_HOTKEY = 0x0312, WM_CLOSE = 0x0010, WM_COMMAND = 0x0111, WM_APP = 0x8000, WM_TRAY_CALLBACK = WM_APP + 1, WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONUP = 0x0205, MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4;
        internal const int TRAY_OPEN = 1001, TRAY_EXIT = 1002;
        internal const uint NIM_ADD = 0, NIM_DELETE = 2, NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, MF_STRING = 0, MF_SEPARATOR = 0x800, TPM_RIGHTBUTTON = 2;
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] internal struct NOTIFYICONDATA
        {
            internal uint Size; internal nint Window; internal uint Id; internal uint Flags; internal uint CallbackMessage; internal nint Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Tip;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct POINT { internal int X; internal int Y; }
        [DllImport("shell32.dll", CharSet=CharSet.Unicode)] internal static extern bool Shell_NotifyIcon(uint message, ref NOTIFYICONDATA data);
        [DllImport("shell32.dll", CharSet=CharSet.Unicode)] internal static extern nint ExtractIcon(nint instance, string file, uint index);
        [DllImport("user32.dll")] internal static extern nint CreatePopupMenu();
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern bool AppendMenu(nint menu, uint flags, nuint id, string? text);
        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out POINT point);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint hwnd);
        [DllImport("user32.dll")] internal static extern bool TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint hwnd, nint rect);
        [DllImport("user32.dll")] internal static extern bool DestroyMenu(nint menu);        [DllImport("comctl32.dll")] internal static extern bool SetWindowSubclass(nint hWnd, WindowEngine.SubclassProc callback, nuint id, nuint data);
        [DllImport("comctl32.dll")] internal static extern bool RemoveWindowSubclass(nint hWnd, WindowEngine.SubclassProc callback, nuint id);
        [DllImport("comctl32.dll")] internal static extern nint DefSubclassProc(nint hWnd, uint msg, nuint wParam, nint lParam);
    }
}
















