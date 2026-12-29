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

public sealed class ModDetailsWindow : Window
{
    private readonly Border _outerContainer;
    private readonly ElementTheme _theme;

    public ModDetailsWindow(ModManifest manifest, ElementTheme theme = ElementTheme.Default)
    {
        _theme = theme;
        Title = $"{manifest.Name} · CENTRUM Mods";
        SystemBackdrop = new MicaBackdrop();
        _outerContainer = BuildCatalogContent(manifest);
        _outerContainer.RequestedTheme = theme;
        Content = _outerContainer;
        SizeAndCenterWindow();
    }

    public ModDetailsWindow(GitHubModDescriptor descriptor, ElementTheme theme = ElementTheme.Default)
    {
        _theme = theme;
        Title = $"{descriptor.Name} · CENTRUM Mods";
        SystemBackdrop = new MicaBackdrop();
        _outerContainer = BuildGitHubModContent(descriptor);
        _outerContainer.RequestedTheme = theme;
        Content = _outerContainer;
        SizeAndCenterWindow();
    }

    public ModDetailsWindow(NativeModDescriptor descriptor, ElementTheme theme = ElementTheme.Default)
    {
        _theme = theme;
        Title = $"{descriptor.Name} · CENTRUM Mods";
        SystemBackdrop = new MicaBackdrop();
        _outerContainer = BuildNativeModContent(descriptor);
        _outerContainer.RequestedTheme = theme;
        Content = _outerContainer;
        SizeAndCenterWindow();
    }

    public void UpdateTheme(ElementTheme theme)
    {
        _outerContainer.RequestedTheme = theme;
    }

    private Border BuildCatalogContent(ModManifest manifest)
    {
        var content = new StackPanel { Spacing = 14 };
        content.Children.Add(Section("Présentation", manifest.Description));
        content.Children.Add(Section("Provenance", null,
            ("Éditeur / auteur", manifest.Publisher),
            ("Version upstream", manifest.Version),
            ("Dépôt source", manifest.RepositoryUrl),
            ("Dernière release connue", manifest.LastUpstreamRelease),
            ("Release", manifest.ReleaseUrl)));
        content.Children.Add(Section("Licence et distribution", null,
            ("Licence", manifest.License),
            ("Texte de licence", manifest.LicenseUrl),
            ("Distribution", manifest.DistributionSummary)));
        content.Children.Add(Section("Exécution et permissions", null,
            ("Type d’exécution", manifest.ExecutionModel.ToDisplayText()),
            ("Comportement", manifest.RuntimeBehavior),
            ("Permissions", manifest.PermissionSummary),
            ("Compatibilité", manifest.SupportedSystems)));
        content.Children.Add(Section("Vérification CENTRUM", manifest.VerificationSummary));
        content.Children.Add(Section("Capacités", string.Join(Environment.NewLine, manifest.Capabilities.Select(x => "• " + x))));
        content.Children.Add(Section("Notes techniques", string.Join(Environment.NewLine, manifest.TechnicalNotes.Select(x => "• " + x))));

        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Spacing = 10 };
        if (Uri.TryCreate(manifest.RepositoryUrl, UriKind.Absolute, out Uri? repoUri))
            footer.Children.Add(new HyperlinkButton { Content = "Ouvrir le dépôt source", NavigateUri = repoUri });
        if (Uri.TryCreate(manifest.ReleaseUrl, UriKind.Absolute, out Uri? relUri))
            footer.Children.Add(new HyperlinkButton { Content = "Voir la release upstream", NavigateUri = relUri });
        if (footer.Children.Count > 0)
            content.Children.Add(footer);

        return WrapLayout("CENTRUM MODS · CATALOGUE", manifest.Name, manifest.Summary, content);
    }

    private Border BuildGitHubModContent(GitHubModDescriptor mod)
    {
        bool enabled = ModLifecycleStore.IsEnabled(mod.Id);
        var content = new StackPanel { Spacing = 14 };
        content.Children.Add(Section("Statut & exécution", null,
            ("État", enabled ? "Activé" : "En pause"),
            ("Exécutable principal", mod.ExecutableRelativePath),
            ("Arguments CLI", string.IsNullOrWhiteSpace(mod.Arguments) ? "Aucun" : mod.Arguments),
            ("Démarrage automatique", mod.RunAtStartup ? "Oui (au lancement de CENTRUM)" : "Non"),
            ("Élévation UAC", mod.RunAsAdmin ? "Oui (administrateur)" : "Non")));
        content.Children.Add(Section("Provenance & intégrité", null,
            ("Éditeur", mod.Publisher),
            ("Version installée", mod.Version),
            ("Licence", mod.License),
            ("Archive source", mod.AssetName),
            ("Empreinte SHA-256", mod.AssetSha256),
            ("Dépôt GitHub", mod.RepositoryUrl)));

        if (mod.AvailableExecutables.Count > 0)
            content.Children.Add(Section("Exécutables détectés", string.Join(Environment.NewLine, mod.AvailableExecutables.Select(e => "• " + e))));

        var footer = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (Uri.TryCreate(mod.RepositoryUrl, UriKind.Absolute, out Uri? repoUri))
            footer.Children.Add(new HyperlinkButton { Content = "Ouvrir le dépôt GitHub", NavigateUri = repoUri });
        if (Uri.TryCreate(mod.ReleaseUrl, UriKind.Absolute, out Uri? relUri))
            footer.Children.Add(new HyperlinkButton { Content = "Voir la release", NavigateUri = relUri });
        if (footer.Children.Count > 0)
            content.Children.Add(footer);

        return WrapLayout("CENTRUM MODS · EXTENSION GITHUB", mod.Name, mod.Summary, content);
    }

    private Border BuildNativeModContent(NativeModDescriptor mod)
    {
        bool enabled = ModLifecycleStore.IsEnabled(mod.Id);
        NativeModRuntimeState runtime = NativeModManager.GetRuntimeState(mod.Id);

        var content = new StackPanel { Spacing = 14 };
        content.Children.Add(Section("Injection DLL x64", null,
            ("État", enabled ? "Activé" : "En pause"),
            ("Statut en direct", runtime.LastStatus),
            ("Bibliothèque DLL", mod.DllRelativePath),
            ("Processus cibles", string.Join(", ", mod.TargetProcesses)),
            ("Processus injectés", runtime.ActiveInjections.Count == 0
                ? "Aucun actuellement"
                : string.Join(", ", runtime.ActiveInjections.Select(r => $"{r.ProcessName}.exe (PID {r.ProcessId})")))));

        content.Children.Add(Section("Provenance & intégrité", null,
            ("Auteur / Source", mod.Publisher),
            ("Version", mod.Version),
            ("Empreinte SHA-256", mod.Sha256),
            ("Code source C++", string.IsNullOrWhiteSpace(mod.SourceRelativePath) ? "Binaire précompilé" : mod.SourceRelativePath)));

        string logsText = runtime.Logs.Count == 0
            ? "Aucun événement d'injection enregistré pendant cette session."
            : string.Join(Environment.NewLine, runtime.Logs.Reverse());
        content.Children.Add(Section("Journal d'injection en direct", logsText));

        if (!string.IsNullOrWhiteSpace(mod.SourceRelativePath))
        {
            string sourcePath = Path.Combine(NativeModManager.GetInstallRoot(), mod.Id, mod.SourceRelativePath);
            if (File.Exists(sourcePath))
            {
                try
                {
                    string code = File.ReadAllText(sourcePath);
                    content.Children.Add(Section("Code source C++", code, isMonospace: true));
                }
                catch { }
            }
        }

        return WrapLayout("CENTRUM MODS · EXTENSION NATIVE DLL", mod.Name, mod.Summary, content);
    }

    private Border WrapLayout(string eyebrow, string title, string subtitle, StackPanel content)
    {
        var root = new Grid { RowSpacing = 18 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new StackPanel { Spacing = 6 };
        header.Children.Add(new TextBlock
        {
            Text = eyebrow,
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = ResolveBrush("AccentTextBrush")
        });
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 26,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Foreground = ResolveBrush("PageTextBrush")
        });
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            header.Children.Add(new TextBlock
            {
                Text = subtitle,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Foreground = ResolveBrush("SecondaryTextBrush")
            });
        }
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var scroll = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        return new Border
        {
            Padding = new Thickness(26),
            Background = ResolveBrush("PageBackgroundBrush"),
            Child = root
        };
    }

    private Border Section(string title, string? body, params (string Label, string Value)[] metadata) =>
        Section(title, body, isMonospace: false, metadata);

    private Border Section(string title, string? body, bool isMonospace, params (string Label, string Value)[] metadata)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = title.ToUpperInvariant(),
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = ResolveBrush("AccentTextBrush")
        });

        if (!string.IsNullOrWhiteSpace(body))
        {
            var bodyBlock = new TextBlock
            {
                Text = body,
                FontSize = isMonospace ? 12 : 13,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
                Foreground = ResolveBrush("PageTextBrush")
            };
            if (isMonospace)
                bodyBlock.FontFamily = new FontFamily("Consolas");
            panel.Children.Add(bodyBlock);
        }

        foreach (var item in metadata)
        {
            var row = new Grid { ColumnSpacing = 18 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock
            {
                Text = item.Label,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = ResolveBrush("SecondaryTextBrush")
            });
            var value = new TextBlock
            {
                Text = item.Value,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = ResolveBrush("PageTextBrush"),
                IsTextSelectionEnabled = true
            };
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            panel.Children.Add(row);
        }

        return new Border
        {
            Padding = new Thickness(16),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            BorderBrush = ResolveBrush("CardStrokeBrush"),
            Background = ResolveBrush("CardSurfaceBrush"),
            Child = panel
        };
    }

    private Brush ResolveBrush(string key)
    {
        if (Application.Current.Resources.TryGetValue(key, out object value) && value is Brush brush)
            return brush;
        return new SolidColorBrush(Colors.Gray);
    }

    private void SizeAndCenterWindow()
    {
        try
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            var id = Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = AppWindow.GetFromWindowId(id);
            const int width = 880;
            const int height = 740;
            appWindow.Resize(new SizeInt32(width, height));
            var area = DisplayArea.GetFromWindowId(id, DisplayAreaFallback.Nearest).WorkArea;
            appWindow.Move(new PointInt32(area.X + Math.Max(0, (area.Width - width) / 2), area.Y + Math.Max(0, (area.Height - height) / 2)));
        }
        catch { /* Conserver le placement Windows si les métriques d'écran sont indisponibles. */ }
    }
}
