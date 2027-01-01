using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Centrum;

/// <summary>
/// Première couche de localisation de l'interface CENTRUM.
/// Les libellés restent définis en français et sont traduits à l'affichage.
/// </summary>
internal static class LocalizationService
{
    private static readonly IReadOnlyDictionary<string, string> FrenchToEnglish =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Vue d’ensemble"] = "Overview",
            ["Règles par application"] = "Application rules",
            ["Raccourcis clavier"] = "Keyboard shortcuts",
            ["Crédits"] = "Credits",
            ["Journal des modifications"] = "Changelog",
            ["Paramètres"] = "Settings",
            ["Centrage auto : Pause"] = "Auto-centering: Paused",
            ["Cliquer pour activer ou mettre en pause le centrage automatique"] = "Click to enable or pause automatic centering",
            ["Paramètres · fenêtres centrées pendant cette session"] = "Settings · windows centered during this session",
            ["CONFIGURATION"] = "SETTINGS",
            ["Personnalise l’apparence, le comportement du placement et le démarrage de Centrum."] = "Customize the appearance, positioning behavior, and CENTRUM startup.",
            ["Langue de l’interface"] = "Interface language",
            ["Choisis la langue utilisée dans CENTRUM."] = "Choose the language used in CENTRUM.",
            ["APPARENCE"] = "APPEARANCE",
            ["Thème de l’application"] = "App theme",
            ["Sombre, clair ou synchronisé avec Windows."] = "Dark, light, or synchronized with Windows.",
            ["Sombre"] = "Dark",
            ["Clair"] = "Light",
            ["Système"] = "System",
            ["Matériau de la fenêtre"] = "Window material",
            ["Choisis Mica, Mica Alt ou Acrylique pour l’arrière-plan de CENTRUM."] = "Choose Mica, Mica Alt, or Acrylic for the CENTRUM background.",
            ["Acrylique"] = "Acrylic",
            ["Animations de l’interface"] = "Interface animations",
            ["Transitions fluides entre les pages. Désactive-les pour réduire les mouvements."] = "Smooth transitions between pages. Disable them to reduce motion.",
            ["Activées"] = "On",
            ["Désactivées"] = "Off",
            ["Activé"] = "On",
            ["Désactivé"] = "Off",
            ["CENTRUM · HISTORIQUE DES VERSIONS"] = "CENTRUM · VERSION HISTORY",
            ["Journal des modifications"] = "Changelog",
            ["Retrouve les nouveautés, améliorations et correctifs de chaque version de CENTRUM."] = "Explore new features, improvements, and fixes in each CENTRUM release.",
            ["Version actuelle · Fondation CENTRUM Mods"] = "Current version · CENTRUM Mods foundation",
            ["ACTUELLE"] = "CURRENT",
            ["Nouveautés"] = "What's new",
            ["Correctifs et fiabilité"] = "Fixes and reliability",
            ["Historique complet"] = "Full history",
            ["Les notes de version sont conservées dans le dépôt officiel. Chaque publication ajoute son propre document afin de garder un historique vérifiable."] = "Release notes are kept in the official repository. Each release adds its own document to maintain a verifiable history.",
            ["Consulter les notes détaillées de la version 0.17.0"] = "Read the full 0.17.0 release notes",
            ["Ouvrir l’historique des versions sur GitHub"] = "Open the release history on GitHub",
            ["Crédits et licences"] = "Credits and licenses",
            ["Technologies, dépendances et licences utilisées par CENTRUM."] = "Technologies, dependencies, and licenses used by CENTRUM.",
            ["APPLICATION"] = "APPLICATION",
            ["CRÉATION & DÉVELOPPEMENT"] = "CREATION & DEVELOPMENT",
            ["CONDITIONS D’UTILISATION"] = "TERMS OF USE",
            ["MENTIONS LÉGALES"] = "LEGAL NOTICE",
            ["DÉPENDANCES & LICENCES"] = "DEPENDENCIES & LICENSES",
            ["Profil développeur · GitHub"] = "Developer profile · GitHub",
            ["Dépôt officiel de CENTRUM"] = "Official CENTRUM repository",
            ["Licence Windows App SDK"] = "Windows App SDK license",
            ["Licence .NET"] = ".NET license",
            ["Licence Velopack"] = "Velopack license",
            ["Langage Rust"] = "Rust language",
            ["Inspiration Modding · Windhawk"] = "Modding inspiration · Windhawk"
        };

    private static readonly IReadOnlyDictionary<string, string> EnglishToFrench =
        FrenchToEnglish.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    public static void Apply(DependencyObject root, bool useEnglish)
    {
        TranslateTree(root, useEnglish);
    }

    private static void TranslateTree(DependencyObject element, bool useEnglish)
    {
        TranslateElement(element, useEnglish);

        int childCount = VisualTreeHelper.GetChildrenCount(element);
        for (int i = 0; i < childCount; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(element, i);
            TranslateTree(child, useEnglish);
        }
    }

    private static void TranslateElement(DependencyObject element, bool useEnglish)
    {
        string Translate(string value)
        {
            if (useEnglish && FrenchToEnglish.TryGetValue(value, out string? english))
                return english;
            if (!useEnglish && EnglishToFrench.TryGetValue(value, out string? french))
                return french;
            return value;
        }

        if (element is TextBlock textBlock)
            textBlock.Text = Translate(textBlock.Text);

        if (element is ContentControl contentControl && contentControl.Content is string content)
            contentControl.Content = Translate(content);

        if (element is TextBox textBox)
        {
            if (textBox.Header is string header)
                textBox.Header = Translate(header);
            textBox.PlaceholderText = Translate(textBox.PlaceholderText);
        }

        if (element is ToggleSwitch toggleSwitch)
        {
            toggleSwitch.OnContent = Translate(toggleSwitch.OnContent?.ToString() ?? string.Empty);
            toggleSwitch.OffContent = Translate(toggleSwitch.OffContent?.ToString() ?? string.Empty);
        }
    }
}
