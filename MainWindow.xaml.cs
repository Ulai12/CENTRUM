using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using WinRT.Interop;

namespace Centrum;

public sealed partial class MainWindow : Window
{
    private readonly WindowEngine _engine;
    private readonly nint _hwnd;
    private readonly WindowEngine.SubclassProc _subclass;
    private bool _auto;

    public MainWindow()
    {
        InitializeComponent();
        _hwnd = WindowNative.GetWindowHandle(this);
        _engine = new WindowEngine(_hwnd, SetStatus);
        _subclass = WindowProc;
        Native.SetWindowSubclass(_hwnd, _subclass, 1, 0);
        _engine.RegisterHotkeys();
        _engine.ForegroundWindowChanged += OnForegroundWindowChanged;
        Activated += (_, _) => _engine.PrimeForegroundTarget();
        Closed += (_, _) => { _engine.Dispose(); Native.RemoveWindowSubclass(_hwnd, _subclass, 1); };
    }

    private nint WindowProc(nint hwnd, uint msg, nuint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == Native.WM_HOTKEY)
        {
            if (wParam == 1) _engine.CenterLastForeground();
            if (wParam == 2) SetAutomatic(!_auto);
            return 0;
        }
        return Native.DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    private void OnForegroundWindowChanged(nint hwnd) => _engine.RememberForeground(hwnd);
    private void CenterButton_Click(object sender, RoutedEventArgs e) => _engine.CenterLastForeground();
    private void QuitButton_Click(object sender, RoutedEventArgs e) => Application.Current.Exit();
    private void AutoToggle_Toggled(object sender, RoutedEventArgs e) => SetAutomatic(AutoToggle.IsOn);
    private void SetAutomatic(bool enabled)
    {
        _auto = enabled;
        AutoToggle.Toggled -= AutoToggle_Toggled;
        AutoToggle.IsOn = enabled;
        AutoToggle.Toggled += AutoToggle_Toggled;
        _engine.SetAutomatic(enabled);
        AutoDescription.Text = enabled ? "Active. New app windows will be centered." : "Paused. Turn it on when you want it.";
        SetStatus(enabled ? "Automatic centering is on." : "Automatic centering is paused.");
    }
    private void SetStatus(string text) => DispatcherQueue.TryEnqueue(() => StatusText.Text = text);

    private async void CenterHotkeyButton_Click(object sender, RoutedEventArgs e) => await EditHotkeyAsync(1);
    private async void AutoHotkeyButton_Click(object sender, RoutedEventArgs e) => await EditHotkeyAsync(2);

    private async Task EditHotkeyAsync(int id)
    {
        var key = new ComboBox { Width = 220, ItemsSource = Enumerable.Range(1, 12).Select(i => "F" + i).ToList(), SelectedIndex = id == 1 ? 8 : 9 };
        var ctrl = new CheckBox { Content = "Ctrl", IsChecked = true, Margin = new Thickness(0, 0, 12, 0) };
        var shift = new CheckBox { Content = "Shift", IsChecked = true };
        var row = new StackPanel { Spacing = 12 };
        row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { ctrl, shift } });
        row.Children.Add(key);
        var dialog = new ContentDialog { Title = "Customize shortcut", Content = row, PrimaryButtonText = "Save", CloseButtonText = "Cancel", XamlRoot = Root.XamlRoot };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        int modifiers = (ctrl.IsChecked == true ? Native.MOD_CONTROL : 0) | (shift.IsChecked == true ? Native.MOD_SHIFT : 0);
        if (modifiers == 0) { SetStatus("Select Ctrl or Shift for a global shortcut."); return; }
        uint vk = (uint)Enum.Parse<ConsoleKey>(key.SelectedItem!.ToString()!);
        if (_engine.ChangeHotkey(id, modifiers, vk))
        {
            string label = (ctrl.IsChecked == true ? "Ctrl + " : "") + (shift.IsChecked == true ? "Shift + " : "") + key.SelectedItem;
            if (id == 1) CenterHotkeyButton.Content = label; else AutoHotkeyButton.Content = label;
            SetStatus("Shortcut saved.");
        }
        else SetStatus("That shortcut is already in use. Choose another one.");
    }

    private static class Native
    {
        internal const int WM_HOTKEY = 0x0312, MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4;
        [DllImport("comctl32.dll")] internal static extern bool SetWindowSubclass(nint hWnd, WindowEngine.SubclassProc callback, nuint id, nuint data);
        [DllImport("comctl32.dll")] internal static extern bool RemoveWindowSubclass(nint hWnd, WindowEngine.SubclassProc callback, nuint id);
        [DllImport("comctl32.dll")] internal static extern nint DefSubclassProc(nint hWnd, uint msg, nuint wParam, nint lParam);
    }
}

