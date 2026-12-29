using Microsoft.UI;
using Centrum.Mods;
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

/// <summary>Fiche détaillée d'une extension, adaptée au thème Windows actif.</summary>
public sealed class ModDetailsWindow : Window
{
    private readonly ModManifest _manifest;
    private Grid? _root;
    private readonly SolidColorBrush _pageSurface = new(Color.FromArgb(255, 20, 24, 32));
    private readonly SolidColorBrush _pageText = new(Color.FromArgb(255, 243, 245, 248));
    private readonly SolidColorBrush _secondaryText = new(Color.FromArgb(255, 173, 183, 196));
    private readonly SolidColorBrush _accentText = new(Color.FromArgb(255, 168, 133, 255));
    private readonly SolidColorBrush _cardSurface = new(Color.FromArgb(255, 29, 26, 40));
    private readonly SolidColorBrush _cardStroke = new(Color.FromArgb(255, 55, 50, 68));

    public ModDetailsWindow(ModManifest manifest, ElementTheme requestedTheme = ElementTheme.Default)
    {
        _manifest = manifest;
        Title = $"{manifest.Name} · CENTRUM Mods";
        SystemBackdrop = new MicaBackdrop();
        var root = BuildContent();
        _root = root;
        root.RequestedTheme = requestedTheme;
        Content = root;
        root.ActualThemeChanged += (_, _) => ApplyTheme(root.ActualTheme);
        ApplyTheme(root.ActualTheme);
        SizeAndCenterWindow();
    }

    private Grid BuildContent()
    {
        var root = new Grid { RowSpacing = 18, Background = new SolidColorBrush(Colors.Transparent) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new StackPanel { Spacing = 7 };
        header.Children.Add(new TextBlock { Text = "CENTRUM MODS  /  FICHE DÉTAILLÉE", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = _accentText });
        header.Children.Add(new TextBlock { Text = _manifest.Name, FontSize = 28, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = _pageText });
        header.Children.Add(new TextBlock { Text = _manifest.Summary, FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = _secondaryText });
        root.Children.Add(header);

        var content = new StackPanel { Spacing = 14 };
        content.Children.Add(Section("Présentation", _manifest.Description));
        content.Children.Add(Section("Provenance", null,
            ("Éditeur / auteur", _manifest.Publisher), ("Version upstream", _manifest.Version),
            ("Dépôt source", _manifest.RepositoryUrl), ("Dernière release connue", _manifest.LastUpstreamRelease),
            ("Release", _manifest.ReleaseUrl)));
        content.Children.Add(Section("Licence et distribution", null,
            ("Licence", _manifest.License), ("Texte de licence", _manifest.LicenseUrl),
            ("Distribution", _manifest.DistributionSummary)));
        content.Children.Add(Section("Exécution et permissions", null,
            ("Modèle d’exécution", _manifest.ExecutionModel.ToDisplayText()), ("Comportement", _manifest.RuntimeBehavior),
            ("Permissions", _manifest.PermissionSummary), ("Compatibilité", _manifest.SupportedSystems)));
        content.Children.Add(Section("Vérification CENTRUM", _manifest.VerificationSummary));
        content.Children.Add(Section("Capacités", FormatList(_manifest.Capabilities)));
        content.Children.Add(Section("Notes techniques", FormatList(_manifest.TechnicalNotes)));

        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Spacing = 10 };
        AddHttpsLink(footer, "Dépôt source", _manifest.RepositoryUrl);
        AddHttpsLink(footer, "Release upstream", _manifest.ReleaseUrl);
        AddHttpsLink(footer, "Licence", _manifest.LicenseUrl);
        if (footer.Children.Count > 0)
            content.Children.Add(footer);

        var scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        return new Grid
        {
            Background = _pageSurface,
            Children =
            {
                new Border { Padding = new Thickness(28), Child = root, Background = new SolidColorBrush(Colors.Transparent) }
            }
        };
    }

    private Border Section(string title, string? body, params (string Label, string Value)[] metadata)
    {
        var panel = new StackPanel { Spacing = 9 };
        panel.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = _accentText });
        if (!string.IsNullOrWhiteSpace(body))
            panel.Children.Add(new TextBlock { Text = body, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = _pageText, IsTextSelectionEnabled = true });

        foreach (var item in metadata.Where(item => !string.IsNullOrWhiteSpace(item.Value)))
        {
            var row = new Grid { ColumnSpacing = 18 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock { Text = item.Label, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = _secondaryText });
            var value = new TextBlock { Text = item.Value, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = _pageText, IsTextSelectionEnabled = true };
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            panel.Children.Add(row);
        }

        return new Border { Padding = new Thickness(16), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), BorderBrush = _cardStroke, Background = _cardSurface, Child = panel };
    }

    private static void AddHttpsLink(Panel footer, string label, string? value)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps)
        {
            footer.Children.Add(new HyperlinkButton
            {
                Content = label,
                NavigateUri = uri
            });
        }
    }

    private static string FormatList(IReadOnlyList<string> values) =>
        values.Count == 0 ? "Aucune information complémentaire fournie." : string.Join(Environment.NewLine, values.Select(value => "• " + value));

    public void SetRequestedTheme(ElementTheme theme)
    {
        if (_root is not null)
            _root.RequestedTheme = theme;
    }

    private void ApplyTheme(ElementTheme theme)
    {
        bool dark = theme == ElementTheme.Dark;
        _pageSurface.Color = dark ? Color.FromArgb(255, 20, 24, 32) : Color.FromArgb(255, 246, 248, 251);
        _pageText.Color = dark ? Color.FromArgb(255, 243, 245, 248) : Color.FromArgb(255, 27, 36, 48);
        _secondaryText.Color = dark ? Color.FromArgb(255, 173, 183, 196) : Color.FromArgb(255, 91, 104, 120);
        _accentText.Color = dark ? Color.FromArgb(255, 168, 133, 255) : Color.FromArgb(255, 72, 55, 160);
        _cardSurface.Color = dark ? Color.FromArgb(255, 28, 35, 48) : Color.FromArgb(255, 250, 252, 255);
        _cardStroke.Color = dark ? Color.FromArgb(255, 75, 91, 111) : Color.FromArgb(255, 214, 223, 234);
    }

    private void SizeAndCenterWindow()
    {
        try
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            var id = Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = AppWindow.GetFromWindowId(id);
            const int width = 900, height = 760;
            appWindow.Resize(new SizeInt32(width, height));
            var area = DisplayArea.GetFromWindowId(id, DisplayAreaFallback.Nearest).WorkArea;
            appWindow.Move(new PointInt32(area.X + Math.Max(0, (area.Width - width) / 2), area.Y + Math.Max(0, (area.Height - height) / 2)));
        }
        catch { /* Conserver le placement Windows si les métriques d'écran sont indisponibles. */ }
    }
}
