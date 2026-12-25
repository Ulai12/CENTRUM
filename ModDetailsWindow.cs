using Microsoft.UI;
using Centrum.Mods;
using Windows.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using WinRT.Interop;

namespace Centrum;

public sealed class ModDetailsWindow : Window
{
    private readonly ModManifest _manifest;

    public ModDetailsWindow(ModManifest manifest)
    {
        _manifest = manifest;
        Title = $"{manifest.Name} · CENTRUM Mods";
        SystemBackdrop = new MicaBackdrop();
        Content = BuildContent();
        LocalizationService.LanguageChanged += OnLanguageChanged;
        Closed += (_, _) => LocalizationService.LanguageChanged -= OnLanguageChanged;
        SizeAndCenterWindow();
    }

    private void OnLanguageChanged()
    {
        Title = $"{_manifest.Name} · CENTRUM Mods";
        Content = BuildContent();
    }

    private UIElement BuildContent()
    {
        var root = new Grid { RowSpacing = 18, Background = new SolidColorBrush(Color.FromArgb(255, 20, 18, 30)) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new StackPanel { Spacing = 6 };
        header.Children.Add(new TextBlock { Text = LocalizationService.Get("CENTRUM MODS · FICHE TECHNIQUE"), FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 168, 133, 255)) });
        header.Children.Add(new TextBlock { Text = _manifest.Name, FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Colors.White) });
        header.Children.Add(new TextBlock { Text = _manifest.Summary, FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 190, 185, 204)) });
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var content = new StackPanel { Spacing = 14 };
        content.Children.Add(Section(LocalizationService.Get("Présentation"), _manifest.Description));
        content.Children.Add(Section(LocalizationService.Get("Provenance"), null,
            ("Éditeur / auteur", _manifest.Publisher), ("Version upstream", _manifest.Version),
            ("Dépôt source", _manifest.RepositoryUrl), ("Dernière release connue", _manifest.LastUpstreamRelease),
            ("Release", _manifest.ReleaseUrl)));
        content.Children.Add(Section(LocalizationService.Get("Licence et distribution"), null,
            ("Licence", _manifest.License), ("Texte de licence", _manifest.LicenseUrl),
            ("Distribution", _manifest.DistributionSummary)));
        content.Children.Add(Section(LocalizationService.Get("Exécution et permissions"), null,
            ("Type d’exécution", _manifest.ExecutionModel), ("Comportement", _manifest.RuntimeBehavior),
            ("Permissions", _manifest.PermissionSummary), ("Compatibilité", _manifest.SupportedSystems)));
        content.Children.Add(Section(LocalizationService.Get("Vérification CENTRUM"), _manifest.VerificationSummary));
        content.Children.Add(Section(LocalizationService.Get("Capacités"), string.Join(Environment.NewLine, _manifest.Capabilities.Select(x => "• " + x))));
        content.Children.Add(Section(LocalizationService.Get("Notes techniques"), string.Join(Environment.NewLine, _manifest.TechnicalNotes.Select(x => "• " + x))));

        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Spacing = 10 };
        footer.Children.Add(new HyperlinkButton { Content = LocalizationService.Get("Ouvrir le dépôt source"), NavigateUri = new Uri(_manifest.RepositoryUrl) });
        footer.Children.Add(new HyperlinkButton { Content = LocalizationService.Get("Voir la release upstream"), NavigateUri = new Uri(_manifest.ReleaseUrl) });
        content.Children.Add(footer);

        var scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        return new Border { Padding = new Thickness(28), Child = root, Background = new SolidColorBrush(ColorHelper.FromArgb(255, 20, 18, 30)) };
    }

    private static Border Section(string title, string? body, params (string Label, string Value)[] metadata)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 168, 133, 255)) });

        if (!string.IsNullOrWhiteSpace(body))
            panel.Children.Add(new TextBlock { Text = body, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 230, 227, 238)) });

        foreach (var item in metadata)
        {
            var row = new Grid { ColumnSpacing = 18 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock { Text = LocalizationService.Get(item.Label), FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 160, 155, 175)) });
            var value = new TextBlock { Text = item.Value, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Colors.White), IsTextSelectionEnabled = true };
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            panel.Children.Add(row);
        }

        return new Border
        {
            Padding = new Thickness(16),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 55, 50, 68)),
            Background = new SolidColorBrush(ColorHelper.FromArgb(255, 29, 26, 40)),
            Child = panel
        };
    }

    private void SizeAndCenterWindow()
    {
        try
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            var id = Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = AppWindow.GetFromWindowId(id);
            const int width = 900;
            const int height = 760;
            appWindow.Resize(new SizeInt32(width, height));
            var area = DisplayArea.GetFromWindowId(id, DisplayAreaFallback.Nearest).WorkArea;
            appWindow.Move(new PointInt32(area.X + Math.Max(0, (area.Width - width) / 2), area.Y + Math.Max(0, (area.Height - height) / 2)));
        }
        catch { /* Conserver le placement Windows si les métriques d'écran sont indisponibles. */ }
    }
}
