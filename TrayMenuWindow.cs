using Microsoft.UI;
using System.Runtime.InteropServices;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Text;
using Windows.Graphics;
using Windows.UI;
using WinRT.Interop;

namespace Centrum;

/// <summary>Menu de zone de notification WinUI, compact et cohérent avec le thème Windows.</summary>
public sealed class TrayMenuWindow : Window
{
    private Grid? _root;
    private readonly SolidColorBrush _surface = new(Color.FromArgb(255, 250, 252, 255));
    private readonly SolidColorBrush _stroke = new(Color.FromArgb(255, 214, 223, 234));
    private readonly SolidColorBrush _primary = new(Color.FromArgb(255, 27, 36, 48));
    private readonly SolidColorBrush _secondary = new(Color.FromArgb(255, 91, 104, 120));
    private readonly SolidColorBrush _accent = new(Color.FromArgb(255, 15, 108, 189));
    private readonly SolidColorBrush _buttonBackground = new(Color.FromArgb(24, 90, 110, 140));

    public TrayMenuWindow(
        bool automaticEnabled,
        Action centerActive,
        Action nextMonitor,
        Action centerAll,
        Action toggleAutomatic,
        Action openMods,
        Action openSettings,
        Action openApplication,
        Action exitApplication,
        ElementTheme requestedTheme = ElementTheme.Default)
    {
        Title = "CENTRUM";
        SystemBackdrop = new MicaBackdrop();
        var root = BuildContent(
            automaticEnabled, centerActive, nextMonitor, centerAll,
            toggleAutomatic, openMods, openSettings, openApplication, exitApplication);
        _root = root;
        root.RequestedTheme = requestedTheme;
        Content = root;
        root.ActualThemeChanged += (_, _) => ApplyTheme(root.ActualTheme);
        ApplyTheme(root.ActualTheme);
        Activated += (_, args) =>
        {
            if (args.WindowActivationState == WindowActivationState.Deactivated)
                Close();
        };
    }

    public void ShowAt(PointInt32 cursor)
    {
        var hwnd = WindowNative.GetWindowHandle(this);
        var id = Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWindow = AppWindow.GetFromWindowId(id);
        if (appWindow.Presenter is OverlappedPresenter presenter)
            presenter.SetBorderAndTitleBar(false, false);

        const int width = 340;
        const int height = 460;
        appWindow.Resize(new SizeInt32(width, height));

        var area = DisplayArea.GetFromPoint(cursor, DisplayAreaFallback.Nearest).WorkArea;
        int x = Math.Clamp(cursor.X - width + 18, area.X, area.X + area.Width - width);
        int y = Math.Clamp(cursor.Y - height + 12, area.Y, area.Y + area.Height - height);
        appWindow.Move(new PointInt32(x, y));

        long style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        SetWindowLongPtr(hwnd, GwlExStyle, new nint(style | WsExToolWindow));
        SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0,
            SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow | SwpFrameChanged);
        Activate();
    }

    private Grid BuildContent(
        bool automaticEnabled,
        Action centerActive,
        Action nextMonitor,
        Action centerAll,
        Action toggleAutomatic,
        Action openMods,
        Action openSettings,
        Action openApplication,
        Action exitApplication)
    {
        var root = new Grid { Background = new SolidColorBrush(Colors.Transparent) };
        var shell = new Border
        {
            Padding = new Thickness(14),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            BorderBrush = _stroke,
            Background = _surface
        };
        var content = new StackPanel { Spacing = 8 };

        var heading = new Grid { Margin = new Thickness(2, 0, 2, 8) };
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var mark = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(10),
            Background = _buttonBackground,
            Child = new FontIcon
            {
                Glyph = "\uE8A7",
                FontSize = 19,
                Foreground = _accent,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        heading.Children.Add(mark);
        var titleStack = new StackPanel { Spacing = 2, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock { Text = "CENTRUM", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = _primary });
        titleStack.Children.Add(new TextBlock { Text = automaticEnabled ? "Centrage automatique actif" : "Centrage automatique en pause", FontSize = 11, Foreground = _secondary });
        Grid.SetColumn(titleStack, 1);
        heading.Children.Add(titleStack);
        content.Children.Add(heading);

        content.Children.Add(ActionButton("\uE8A7", "Centrer la fenêtre active", "Appliquer le centrage à la fenêtre sélectionnée", centerActive));
        content.Children.Add(ActionButton("\uE8AB", "Écran suivant", "Déplacer la fenêtre active vers le moniteur suivant", nextMonitor));
        content.Children.Add(ActionButton("\uE8A9", "Centrer toutes les fenêtres", "Centrer les fenêtres compatibles ouvertes", centerAll));
        content.Children.Add(new Border { Height = 1, Background = _stroke, Margin = new Thickness(2, 5, 2, 5) });
        content.Children.Add(ActionButton(
            automaticEnabled ? "\uE769" : "\uE768",
            automaticEnabled ? "Mettre le centrage en pause" : "Activer le centrage automatique",
            "Basculer le comportement automatique", toggleAutomatic));
        content.Children.Add(new Border { Height = 1, Background = _stroke, Margin = new Thickness(2, 5, 2, 5) });
        content.Children.Add(ActionButton("\uE8B1", "Gérer les Mods", "Ouvrir le catalogue et les packages", openMods));
        content.Children.Add(ActionButton("\uE713", "Paramètres", "Accéder aux réglages de CENTRUM", openSettings));
        content.Children.Add(new Border { Height = 1, Background = _stroke, Margin = new Thickness(2, 5, 2, 5) });
        content.Children.Add(ActionButton("\uE8A5", "Ouvrir CENTRUM", "Afficher la fenêtre principale", openApplication));
        content.Children.Add(ActionButton("\uE8BB", "Quitter", "Fermer complètement CENTRUM", exitApplication));

        shell.Child = content;
        root.Children.Add(shell);
        return root;
    }

    private Button ActionButton(string glyph, string title, string subtitle, Action action)
    {
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(new FontIcon
        {
            Glyph = glyph,
            FontSize = 17,
            Foreground = _accent,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Width = 22,
            Height = 22
        });
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = _primary, TextWrapping = TextWrapping.Wrap });
        text.Children.Add(new TextBlock { Text = subtitle, FontSize = 10, Foreground = _secondary, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        var button = new Button
        {
            Content = row,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = _buttonBackground,
            BorderBrush = _stroke,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 7, 10, 7),
            MinHeight = 46
        };
        button.Click += (_, _) =>
        {
            Close();
            action();
        };
        return button;
    }

    public void SetRequestedTheme(ElementTheme theme)
    {
        if (_root is not null)
            _root.RequestedTheme = theme;
    }

    private void ApplyTheme(ElementTheme theme)
    {
        bool dark = theme == ElementTheme.Dark;
        _surface.Color = dark ? Color.FromArgb(255, 27, 33, 44) : Color.FromArgb(255, 250, 252, 255);
        _stroke.Color = dark ? Color.FromArgb(255, 66, 79, 97) : Color.FromArgb(255, 214, 223, 234);
        _primary.Color = dark ? Color.FromArgb(255, 243, 245, 248) : Color.FromArgb(255, 27, 36, 48);
        _secondary.Color = dark ? Color.FromArgb(255, 173, 183, 196) : Color.FromArgb(255, 91, 104, 120);
        _accent.Color = dark ? Color.FromArgb(255, 168, 133, 255) : Color.FromArgb(255, 15, 108, 189);
        _buttonBackground.Color = dark ? Color.FromArgb(255, 43, 52, 66) : Color.FromArgb(255, 238, 243, 249);
    }

    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080L;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;
    private const uint SwpShowWindow = 0x0040;
    private static readonly nint HwndTopmost = new(-1);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern nint GetWindowLongPtr(nint hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int width, int height, uint flags);
}
