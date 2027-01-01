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
            ["Inspiration Modding · Windhawk"] = "Modding inspiration · Windhawk",
            ["Centre tes fenêtres manuellement ou automatiquement sur l’écran de ton choix."] = "Center your windows manually or automatically on the screen of your choice.",
            ["Centrer la fenêtre active"] = "Center active window",
            ["Aucune fenêtre cible détectée pour le moment."] = "No target window detected yet.",
            ["Déplacer sur l’écran suivant"] = "Move to next screen",
            ["Centrer sur l’écran principal"] = "Center on primary screen",
            ["Centrage automatique"] = "Automatic centering",
            ["En pause. Active-le pour centrer chaque nouvelle fenêtre."] = "Paused. Enable it to center each new window.",
            ["Centrer les fenêtres ouvertes"] = "Center open windows",
            ["Replace les fenêtres visibles sur leur écran, sans modifier le focus."] = "Reposition visible windows on their screens without changing focus.",
            ["Écran suivant"] = "Next screen",
            ["Déplacer et centrer la fenêtre active sur l’écran suivant"] = "Move and center the active window on the next screen",
            ["RÈGLES PAR APPLICATION"] = "APPLICATION RULES",
            ["Aucune règle personnalisée"] = "No custom rules",
            ["Choisis les applications à centrer automatiquement ou à ignorer."] = "Choose which apps to center automatically or ignore.",
            ["Gérer les règles"] = "Manage rules",
            ["RACCOURCIS & PLACEMENT"] = "SHORTCUTS & POSITIONING",
            ["Conflit détecté"] = "Conflict detected",
            ["Cible : écran actuel de la fenêtre"] = "Target: window's current screen",
            ["4/4 raccourcis globaux actifs · 0 fenêtre centrée cette session."] = "4/4 global shortcuts active · 0 windows centered this session.",
            ["Prêt · Le centrage automatique est en pause."] = "Ready · Automatic centering is paused.",
            ["Historique (0)"] = "History (0)",
            ["CONTRÔLE DES APPLICATIONS"] = "APPLICATION CONTROL",
            ["Décide quelles applications sont centrées automatiquement ou ignorées."] = "Choose which applications are centered automatically or ignored.",
            ["Toutes les nouvelles fenêtres sont centrées, sauf les applications exclues."] = "All new windows are centered except excluded applications.",
            ["Uniquement les apps autorisées"] = "Allowed apps only",
            ["Fenêtres ouvertes"] = "Open windows",
            ["Sélectionne une fenêtre pour changer sa règle en un clic ou la centrer immédiatement."] = "Select a window to change its rule with one click or center it immediately.",
            ["Filtrer par titre de fenêtre ou nom de processus…"] = "Filter by window title or process name…",
            ["Aucune fenêtre compatible détectée."] = "No compatible windows detected.",
            ["Centrer cette fenêtre"] = "Center this window",
            ["Réduire cette fenêtre vers son icône de barre des tâches"] = "Minimize this window to its taskbar icon",
            ["Réduire"] = "Minimize",
            ["Réduire vers le bouton propre à cette fenêtre dans la barre des tâches"] = "Minimize to this window's own taskbar button",
            ["Par défaut"] = "Default",
            ["DIMENSIONS PERSONNALISÉES"] = "CUSTOM DIMENSIONS",
            ["Définis une taille en pixels pour cette application. Le profil sera conservé et réutilisé sur ses prochaines fenêtres."] = "Set a size in pixels for this app. The profile will be saved and reused for its future windows.",
            ["Aucun profil personnalisé enregistré pour cette application."] = "No custom profile saved for this application.",
            ["Règles enregistrées"] = "Saved rules",
            ["Aucune règle personnalisée. Le centrage automatique suit le mode global."] = "No custom rules. Automatic centering follows the global mode.",
            ["Supprimer la règle"] = "Delete rule",
            ["CONTRÔLE GLOBAL"] = "GLOBAL CONTROL",
            ["Déclenche les actions Centrum depuis n’importe quelle application."] = "Trigger CENTRUM actions from any application.",
            ["Réessayer"] = "Retry",
            ["Tout réinitialiser"] = "Reset all",
            ["Réinitialiser ce raccourci"] = "Reset this shortcut",
            ["Activer ou mettre en pause le centrage automatique"] = "Enable or pause automatic centering",
            ["Centrer toutes les fenêtres ouvertes"] = "Center all open windows",
            ["Déplacer et centrer sur l’écran suivant"] = "Move and center on the next screen",
            ["Si un autre logiciel réserve déjà une combinaison, clique sur « Trouver libre » pour assigner automatiquement un raccourci global disponible."] = "If another app already uses a shortcut, select Find available to assign a free global shortcut.",
            ["Anime les déplacements et redimensionnements déclenchés par CENTRUM. Fonction expérimentale, désactivée par défaut."] = "Animate moves and resizes triggered by CENTRUM. Experimental feature, disabled by default.",
            ["Écran cible"] = "Target screen",
            ["Détermine sur quel moniteur la fenêtre est centrée."] = "Choose which monitor the window is centered on.",
            ["Écran de la fenêtre"] = "Window's screen",
            ["Écran du curseur"] = "Cursor's screen",
            ["Écran principal"] = "Primary screen",
            ["Ignorer les fenêtres en plein écran"] = "Ignore full-screen windows",
            ["Protège les vidéos et jeux en plein écran contre tout déplacement."] = "Prevent full-screen videos and games from being moved.",
            ["Restaurer les fenêtres maximisées"] = "Restore maximized windows",
            ["Lors d’un centrage manuel, restaure la fenêtre avant de la centrer."] = "When centering manually, restore the window before centering it.",
            ["Délai du centrage automatique"] = "Automatic centering delay",
            ["0 ms · Centrage immédiat, sans animation."] = "0 ms · Immediate centering, without animation.",
            ["SYSTÈME & DÉMARRAGE"] = "SYSTEM & STARTUP",
            ["Démarre automatiquement à l’ouverture de ta session."] = "Start automatically when you sign in.",
            ["Démarrer réduit dans la barre des tâches"] = "Start minimized to the taskbar",
            ["Place la fenêtre Centrum au centre de l’écran lors de son ouverture."] = "Center the CENTRUM window on the screen when it opens.",
            ["Activer le centrage automatique au lancement"] = "Enable automatic centering at startup",
            ["Démarre immédiatement le suivi automatique à l’ouverture."] = "Start automatic tracking immediately when the app opens.",
            ["Réduire dans la zone de notification à la fermeture"] = "Minimize to the notification area when closing",
            ["Garde Centrum actif en arrière-plan quand tu fermes la fenêtre."] = "Keep CENTRUM running in the background when you close the window.",
            ["MISES À JOUR & À PROPOS"] = "UPDATES & ABOUT",
            ["Centrage intelligent des fenêtres pour Windows 11."] = "Smart window centering for Windows 11.",
            ["Rechercher des mises à jour"] = "Check for updates",
            ["Créer une archive de tes préférences"] = "Create a backup of your preferences",
            ["Ouvrir le dossier des préférences"] = "Open preferences folder",
            ["Préférences stockées dans ton profil Windows, séparément des fichiers de l’application. Elles sont conservées après une désinstallation standard."] = "Preferences are stored in your Windows profile, separately from app files. They are kept after a standard uninstall.",
            ["Gérez vos extensions Windows, leur infrastructure locale et leur provenance vérifiée."] = "Manage your Windows extensions, local infrastructure, and verified provenance.",
            ["1 mod référencé"] = "1 mod listed",
            ["Écrire et compiler un mod C++ en DLL x64 à la volée"] = "Write and compile a C++ mod into an x64 DLL",
            ["Démarrer l’agent"] = "Start agent",
            ["Vérifier l’état du service et de l’agent"] = "Check service and agent status",
            ["Vérification…"] = "Checking…",
            ["PACKAGES INSTALLÉS"] = "INSTALLED PACKAGES",
            ["Les packages importés sont vérifiés (manifeste, chemins, SHA-256) avant installation."] = "Imported packages are validated (manifest, paths, SHA-256) before installation.",
            ["Exécution isolée & vérification d’intégrité"] = "Isolated execution & integrity verification",
            ["Les mods Tool sont interprétés par un moteur déclaratif limité à l’affichage de messages. Aucun script, binaire ou module natif tiers n’est chargé. SHA-256 vérifie l’intégrité des fichiers (pas l’identité de l’éditeur) et le retrait déplace le package dans .removed sans suppression définitive."] = "Tool mods are interpreted by a declarative engine limited to displaying messages. No third-party script, binary, or native module is loaded. SHA-256 checks file integrity (not publisher identity); removal moves the package to .removed without permanently deleting it.",
            ["CENTRUM — application développée en C# avec .NET 11 et WinUI 3 (Windows App SDK). L’intégration des fenêtres et des matériaux système utilise les API Win32 et DWM de Windows."] = "CENTRUM is built in C# with .NET 11 and WinUI 3 (Windows App SDK). Window integration and system materials use the Windows Win32 and DWM APIs.",
            ["Créateur et développeur principal de CENTRUM. Conception du produit, développement logiciel et maintenance du projet."] = "Creator and lead developer of CENTRUM. Product design, software development, and project maintenance.",
            ["© 2026 JULAI GAVENOU. Tous droits réservés, sous réserve des licences des composants tiers."] = "© 2026 JULAI GAVENOU. All rights reserved, subject to third-party component licenses.",
            ["CENTRUM est fourni comme outil de productivité Windows. Vous êtes responsable des fenêtres, applications et paramètres que vous choisissez de modifier. Vérifiez les résultats avant d’utiliser CENTRUM dans un environnement professionnel ou critique. Toute redistribution ou modification doit respecter les licences applicables et les droits des composants tiers."] = "CENTRUM is provided as a Windows productivity tool. You are responsible for the windows, applications, and settings you choose to modify. Verify results before using CENTRUM in a professional or critical environment. Redistribution or modification must comply with applicable licenses and third-party rights.",
            ["Le logiciel est fourni « en l’état », dans les limites autorisées par la loi. Aucune garantie de disponibilité, d’absence d’erreur ou d’adéquation à un usage particulier n’est promise. L’utilisation du logiciel vaut acceptation de ces conditions."] = "The software is provided “as is,” to the extent permitted by law. No guarantee of availability, error-free operation, or fitness for a particular purpose is made. Use of the software constitutes acceptance of these terms.",
            ["Éditeur et responsable du projet : JULAI GAVENOU. Projet : CENTRUM. Dépôt et canal public de développement : GitHub · Ulai12/CENTRUM. CENTRUM est un logiciel indépendant et n’est ni édité, ni sponsorisé, ni certifié par Microsoft."] = "Publisher and project lead: JULAI GAVENOU. Project: CENTRUM. Repository and public development channel: GitHub · Ulai12/CENTRUM. CENTRUM is independent software and is not published, sponsored, or certified by Microsoft.",
            ["Windows, WinUI et .NET sont des marques ou technologies de leurs propriétaires respectifs. Les composants tiers restent soumis à leurs propres licences. Les informations d’identification commerciale ou d’immatriculation ne sont pas publiées dans cette version."] = "Windows, WinUI, and .NET are trademarks or technologies of their respective owners. Third-party components remain subject to their own licenses. Business registration or identification details are not published in this version.",
            ["L’écosystème CENTRUM Mods combine plusieurs composants dédiés :"] = "The CENTRUM Mods ecosystem combines several dedicated components:",
            ["• Cœur natif Rust (Centrum.ModCore) : validation des manifestes, contrôle des chemins et vérification d’intégrité SHA-256 (crates sha2 et zip)."] = "• Native Rust core (Centrum.ModCore): manifest validation, path checks, and SHA-256 integrity verification (sha2 and zip crates).",
            ["• Service Windows (CENTRUM.ModService) & Agent de session (CENTRUM.ModAgent) : supervision isolée par canal nommé local."] = "• Windows service (CENTRUM.ModService) & session agent (CENTRUM.ModAgent): isolated supervision over a local named pipe.",
            ["• Moteur d’extensions DLL x64 & compilation C++ à la volée : architecture inspirée de Windhawk (compatible LLVM Clang++, MinGW G++ et MSVC)."] = "• x64 DLL extension engine & on-demand C++ compilation: Windhawk-inspired architecture (compatible with LLVM Clang++, MinGW G++, and MSVC).",
            ["• Intégration GitHub Releases API : découverte, téléchargement et exécution d’utilitaires open source publiés sur GitHub."] = "• GitHub Releases API integration: discover, download, and run open-source utilities published on GitHub.",
            ["Velopack est utilisé pour les mises à jour (licence MIT). Les composants Microsoft .NET, Windows App SDK et les bibliothèques Rust (sha2, zip, serde) sont distribués sous leurs licences open source respectives."] = "Velopack is used for updates (MIT license). Microsoft .NET, Windows App SDK, and Rust libraries (sha2, zip, serde) are distributed under their respective open-source licenses.",
            ["CENTRUM · ESPACE DE TRAVAIL"] = "CENTRUM · WORKSPACE",
            ["Tableau de bord"] = "Dashboard",
            ["En pause"] = "Paused",
            ["Centrer maintenant"] = "Center now",
            ["Formats"] = "Presets",
            ["Centrer · Compact (55 %)"] = "Center · Compact (55%)",
            ["Centrer · Confort (70 %)"] = "Center · Comfort (70%)",
            ["Centrer · Large (85 %)"] = "Center · Large (85%)",
            ["Centrer · Espace de travail (94 %)"] = "Center · Workspace (94%)",
            ["Exclure cette application du centrage automatique"] = "Exclude this app from automatic centering",
            ["Mode : Toutes sauf exclusions"] = "Mode: All except excluded",
            ["Tout centrer"] = "Center all",
            ["Configurer les raccourcis"] = "Configure shortcuts",
            ["Mode du centrage automatique"] = "Automatic centering mode",
            ["Toutes les apps (sauf exclusions)"] = "All apps (except excluded)",
            ["Actualiser"] = "Refresh",
            ["Centrer"] = "Center",
            ["Toujours centrer"] = "Always center",
            ["Ne jamais centrer"] = "Never center",
            ["Largeur (px)"] = "Width (px)",
            ["Hauteur (px)"] = "Height (px)",
            ["Enregistrer le profil"] = "Save profile",
            ["Appliquer maintenant"] = "Apply now",
            ["Supprimer"] = "Delete",
            ["Tout effacer"] = "Clear all",
            ["Ajouter un processus manuellement (ex : notepad, Code, chrome)…"] = "Add a process manually (e.g. notepad, Code, chrome)…",
            ["Ajouter"] = "Add",
            ["Basculer"] = "Toggle",
            ["Actif globalement"] = "Globally active",
            ["Trouver libre"] = "Find available",
            ["ASTUCE"] = "TIP",
            ["COMPORTEMENT DU CENTRAGE"] = "CENTERING BEHAVIOR",
            ["Lancer Centrum avec Windows"] = "Start CENTRUM with Windows",
            ["Ouvre Centrum directement dans la zone de notification."] = "Open CENTRUM directly in the notification area.",
            ["Centrer Centrum au lancement"] = "Center CENTRUM at startup",
            ["Sauvegarder"] = "Save",
            ["CENTRUM EXTENSIONS"] = "CENTRUM EXTENSIONS",
            ["Ajouter depuis GitHub"] = "Add from GitHub",
            ["Nouveau mod (C++)"] = "New mod (C++)",
            ["Importer un package .zip ou une extension .dll x64"] = "Import a .zip package or an x64 .dll extension",
            ["Importer (.zip / .dll)"] = "Import (.zip / .dll)",
            ["CENTRUM MOD SERVICE"] = "CENTRUM MOD SERVICE",
            ["Infrastructure locale (Service Windows · ModCore · Agent)"] = "Local infrastructure (Windows service · ModCore · Agent)",
            ["Installer le service"] = "Install service",
            ["Vos extensions locales"] = "Your local extensions",
            ["Rechercher un mod…"] = "Search for a mod…",
            ["CATALOGUE"] = "CATALOG",
            ["Extensions disponibles"] = "Available extensions",
            ["TRANSPARENCE ET CONFIANCE"] = "TRANSPARENCY & TRUST",
            ["CENTRUM · INFORMATIONS"] = "CENTRUM · INFORMATION",
            ["CENTRUM MODS & ARCHITECTURES"] = "CENTRUM MODS & ARCHITECTURE",
            ["COMPORTEMENT DU CENTRAGE"] = "CENTERING BEHAVIOR",
            ["Service"] = "Service",
            ["ModCore Rust"] = "Rust ModCore",
            ["Agent session"] = "Session agent",
            ["CENTRUM 0.17.0"] = "CENTRUM 0.17.0",
            ["• Introduction du cœur natif CENTRUM ModCore en Rust et de son pont C#."] = "• Introduced the native CENTRUM ModCore in Rust and its C# bridge.",
            ["• Catalogue de mods JSON avec validation, contrôle des chemins et vérification SHA-256."] = "• JSON mod catalog with validation, path checks, and SHA-256 verification.",
            ["• Service Mods et agent de session avec contrats IPC partagés et heartbeat."] = "• Mods service and session agent with shared IPC contracts and heartbeat.",
            ["• Améliorations de la fiabilité du démarrage, de l’icône de notification et des raccourcis."] = "• Improved startup reliability, notification icon behavior, and shortcuts.",
            ["• Validation renforcée des manifestes et des packages ; meilleure gestion des erreurs et des replis."] = "• Stronger manifest and package validation, with improved error handling and fallbacks.",
            ["• Vérifications CI du package, des composants Mods et de la ressource PRI WinUI."] = "• CI checks for the package, Mods components, and WinUI PRI resource.",
        };

    private static readonly IReadOnlyDictionary<string, string> EnglishToFrench =
        FrenchToEnglish.GroupBy(pair => pair.Value, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Key, StringComparer.Ordinal);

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

        if (element is FrameworkElement frameworkElement &&
            ToolTipService.GetToolTip(frameworkElement) is string toolTip)
        {
            ToolTipService.SetToolTip(frameworkElement, Translate(toolTip));
        }
    }
}
