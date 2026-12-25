using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;

namespace Centrum;

/// <summary>
/// Lightweight runtime localization for the WinUI shell.
/// French remains the default language; the selected language is stored per user.
/// </summary>
internal static class LocalizationService
{
    private const string SettingKey = "InterfaceLanguage";
    private const string RegistryPath = @"Software\CENTRUM\Preferences";
    private static readonly Dictionary<string, (string French, string English)> Entries =
        new(StringComparer.Ordinal)
        {
            ["Vue d’ensemble"] = ("Vue d’ensemble", "Overview"),
            ["Règles par application"] = ("Règles par application", "App rules"),
            ["Crédits"] = ("Crédits", "Credits"),
            ["État du centrage automatique"] = ("État du centrage automatique", "Automatic centering status"),
            ["0 fenêtre centrée"] = ("0 fenêtre centrée", "0 windows centered"),
            ["Paramètres"] = ("Paramètres", "Settings"),
            ["Centre tes fenêtres manuellement ou automatiquement sur l’écran de ton choix."] = ("Centre tes fenêtres manuellement ou automatiquement sur l’écran de ton choix.", "Center your windows manually or automatically on the screen of your choice."),
            ["Centrer la fenêtre active"] = ("Centrer la fenêtre active", "Center active window"),
            ["Aucune fenêtre cible détectée pour le moment."] = ("Aucune fenêtre cible détectée pour le moment.", "No target window detected yet."),
            ["Centrer · Compact (55 %)"] = ("Centrer · Compact (55 %)", "Center · Compact (55%)"),
            ["Centrer · Confort (70 %)"] = ("Centrer · Confort (70 %)", "Center · Comfort (70%)"),
            ["Centrer · Large (85 %)"] = ("Centrer · Large (85 %)", "Center · Large (85%)"),
            ["Centrer · Espace de travail (94 %)"] = ("Centrer · Espace de travail (94 %)", "Center · Workspace (94%)"),
            ["Déplacer sur l’écran suivant"] = ("Déplacer sur l’écran suivant", "Move to next display"),
            ["Centrer sur l’écran principal"] = ("Centrer sur l’écran principal", "Center on primary display"),
            ["En pause. Active-le pour centrer chaque nouvelle fenêtre."] = ("En pause. Active-le pour centrer chaque nouvelle fenêtre.", "Paused. Turn it on to center every new window."),
            ["Activé"] = ("Activé", "On"),
            ["Centrer les fenêtres ouvertes"] = ("Centrer les fenêtres ouvertes", "Center open windows"),
            ["Replace les fenêtres visibles sur leur écran, sans modifier le focus."] = ("Replace les fenêtres visibles sur leur écran, sans modifier le focus.", "Reposition visible windows on their displays without changing focus."),
            ["Écran suivant"] = ("Écran suivant", "Next display"),
            ["Déplacer et centrer la fenêtre active sur l’écran suivant"] = ("Déplacer et centrer la fenêtre active sur l’écran suivant", "Move and center the active window on the next display"),
            ["RÈGLES PAR APPLICATION"] = ("RÈGLES PAR APPLICATION", "APP RULES"),
            ["Aucune règle personnalisée"] = ("Aucune règle personnalisée", "No custom rules"),
            ["Choisis les applications à centrer automatiquement ou à ignorer."] = ("Choisis les applications à centrer automatiquement ou à ignorer.", "Choose which apps to center automatically or ignore."),
            ["Gérer les règles"] = ("Gérer les règles", "Manage rules"),
            ["RACCOURCIS & PLACEMENT"] = ("RACCOURCIS & PLACEMENT", "SHORTCUTS & POSITIONING"),
            ["Conflit détecté"] = ("Conflit détecté", "Conflict detected"),
            ["Cible : écran actuel de la fenêtre"] = ("Cible : écran actuel de la fenêtre", "Target: window's current display"),
            ["4/4 raccourcis globaux actifs · 0 fenêtre centrée cette session."] = ("4/4 raccourcis globaux actifs · 0 fenêtre centrée cette session.", "4/4 global shortcuts active · 0 windows centered this session."),
            ["Prêt · Le centrage automatique est en pause."] = ("Prêt · Le centrage automatique est en pause.", "Ready · Automatic centering is paused."),
            ["Historique (0)"] = ("Historique (0)", "History (0)"),
            ["CONTRÔLE DES APPLICATIONS"] = ("CONTRÔLE DES APPLICATIONS", "APP CONTROL"),
            ["Décide quelles applications sont centrées automatiquement ou ignorées."] = ("Décide quelles applications sont centrées automatiquement ou ignorées.", "Choose which apps are centered automatically or ignored."),
            ["Toutes les nouvelles fenêtres sont centrées, sauf les applications exclues."] = ("Toutes les nouvelles fenêtres sont centrées, sauf les applications exclues.", "All new windows are centered, except excluded apps."),
            ["Toutes les apps (sauf exclusions)"] = ("Toutes les apps (sauf exclusions)", "All apps (except excluded)"),
            ["Uniquement les apps autorisées"] = ("Uniquement les apps autorisées", "Allowed apps only"),
            ["Fenêtres ouvertes"] = ("Fenêtres ouvertes", "Open windows"),
            ["Sélectionne une fenêtre pour changer sa règle en un clic ou la centrer immédiatement."] = ("Sélectionne une fenêtre pour changer sa règle en un clic ou la centrer immédiatement.", "Select a window to change its rule in one click or center it immediately."),
            ["Filtrer par titre de fenêtre ou nom de processus…"] = ("Filtrer par titre de fenêtre ou nom de processus…", "Filter by window title or process name…"),
            ["Aucune fenêtre compatible détectée."] = ("Aucune fenêtre compatible détectée.", "No compatible windows detected."),
            ["Centrer cette fenêtre"] = ("Centrer cette fenêtre", "Center this window"),
            ["Réduire cette fenêtre vers son icône de barre des tâches"] = ("Réduire cette fenêtre vers son icône de barre des tâches", "Minimize this window to its taskbar button"),
            ["Réduire"] = ("Réduire", "Minimize"),
            ["Réduire vers le bouton propre à cette fenêtre dans la barre des tâches"] = ("Réduire vers le bouton propre à cette fenêtre dans la barre des tâches", "Minimize to this window's own taskbar button"),
            ["Par défaut"] = ("Par défaut", "Default"),
            ["DIMENSIONS PERSONNALISÉES"] = ("DIMENSIONS PERSONNALISÉES", "CUSTOM SIZE"),
            ["Définis une taille en pixels pour cette application. Le profil sera conservé et réutilisé sur ses prochaines fenêtres."] = ("Définis une taille en pixels pour cette application. Le profil sera conservé et réutilisé sur ses prochaines fenêtres.", "Set a size in pixels for this app. The profile will be saved and reused for its future windows."),
            ["Largeur (px)"] = ("Largeur (px)", "Width (px)"),
            ["Hauteur (px)"] = ("Hauteur (px)", "Height (px)"),
            ["Aucun profil personnalisé enregistré pour cette application."] = ("Aucun profil personnalisé enregistré pour cette application.", "No custom profile saved for this app."),
            ["Règles enregistrées"] = ("Règles enregistrées", "Saved rules"),
            ["Ajouter un processus manuellement (ex : notepad, Code, chrome)…"] = ("Ajouter un processus manuellement (ex : notepad, Code, chrome)…", "Add a process manually (e.g. notepad, Code, chrome)…"),
            ["Aucune règle personnalisée. Le centrage automatique suit le mode global."] = ("Aucune règle personnalisée. Le centrage automatique suit le mode global.", "No custom rules. Automatic centering follows the global mode."),
            ["Supprimer la règle"] = ("Supprimer la règle", "Delete rule"),
            ["CONTRÔLE GLOBAL"] = ("CONTRÔLE GLOBAL", "GLOBAL CONTROL"),
            ["Déclenche les actions Centrum depuis n’importe quelle application."] = ("Déclenche les actions Centrum depuis n’importe quelle application.", "Trigger Centrum actions from any app."),
            ["Réessayer"] = ("Réessayer", "Retry"),
            ["Tout réinitialiser"] = ("Tout réinitialiser", "Reset all"),
            ["Réinitialiser ce raccourci"] = ("Réinitialiser ce raccourci", "Reset this shortcut"),
            ["Centrer toutes les fenêtres ouvertes"] = ("Centrer toutes les fenêtres ouvertes", "Center all open windows"),
            ["Déplacer et centrer sur l’écran suivant"] = ("Déplacer et centrer sur l’écran suivant", "Move and center on the next display"),
            ["Si un autre logiciel réserve déjà une combinaison, clique sur « Trouver libre » pour assigner automatiquement un raccourci global disponible."] = ("Si un autre logiciel réserve déjà une combinaison, clique sur « Trouver libre » pour assigner automatiquement un raccourci global disponible.", "If another app already uses a key combination, select “Find available” to assign a free global shortcut automatically."),
            ["Personnalise l’apparence, le comportement du placement et le démarrage de Centrum."] = ("Personnalise l’apparence, le comportement du placement et le démarrage de Centrum.", "Customize Centrum's appearance, window positioning behavior, and startup options."),
            ["APPARENCE"] = ("APPARENCE", "APPEARANCE"),
            ["Thème de l’application"] = ("Thème de l’application", "App theme"),
            ["Sombre, clair ou synchronisé avec Windows."] = ("Sombre, clair ou synchronisé avec Windows.", "Dark, light, or synchronized with Windows."),
            ["Système"] = ("Système", "System"),
            ["Matériau de la fenêtre"] = ("Matériau de la fenêtre", "Window material"),
            ["Choisis Mica, Mica Alt ou Acrylique pour l’arrière-plan de CENTRUM."] = ("Choisis Mica, Mica Alt ou Acrylique pour l’arrière-plan de CENTRUM.", "Choose Mica, Mica Alt, or Acrylic for the CENTRUM background."),
            ["Animations de l’interface"] = ("Animations de l’interface", "Interface animations"),
            ["Transitions fluides entre les pages. Désactive-les pour réduire les mouvements."] = ("Transitions fluides entre les pages. Désactive-les pour réduire les mouvements.", "Smooth transitions between pages. Turn them off to reduce motion."),
            ["Activées"] = ("Activées", "Enabled"),
            ["Désactivées"] = ("Désactivées", "Disabled"),
            ["Anime les déplacements et redimensionnements déclenchés par CENTRUM. Fonction expérimentale, désactivée par défaut."] = ("Anime les déplacements et redimensionnements déclenchés par CENTRUM. Fonction expérimentale, désactivée par défaut.", "Animate moves and resizes initiated by CENTRUM. Experimental feature, disabled by default."),
            ["Désactivé"] = ("Désactivé", "Off"),
            ["Écran cible"] = ("Écran cible", "Target display"),
            ["Détermine sur quel moniteur la fenêtre est centrée."] = ("Détermine sur quel moniteur la fenêtre est centrée.", "Choose which monitor the window is centered on."),
            ["Écran de la fenêtre"] = ("Écran de la fenêtre", "Window's display"),
            ["Écran du curseur"] = ("Écran du curseur", "Cursor's display"),
            ["Écran principal"] = ("Écran principal", "Primary display"),
            ["Ignorer les fenêtres en plein écran"] = ("Ignorer les fenêtres en plein écran", "Ignore full-screen windows"),
            ["Protège les vidéos et jeux en plein écran contre tout déplacement."] = ("Protège les vidéos et jeux en plein écran contre tout déplacement.", "Prevents full-screen videos and games from being moved."),
            ["Restaurer les fenêtres maximisées"] = ("Restaurer les fenêtres maximisées", "Restore maximized windows"),
            ["Lors d’un centrage manuel, restaure la fenêtre avant de la centrer."] = ("Lors d’un centrage manuel, restaure la fenêtre avant de la centrer.", "When centering manually, restore the window before repositioning it."),
            ["Délai du centrage automatique"] = ("Délai du centrage automatique", "Automatic centering delay"),
            ["SYSTÈME & DÉMARRAGE"] = ("SYSTÈME & DÉMARRAGE", "SYSTEM & STARTUP"),
            ["Démarre automatiquement à l’ouverture de ta session."] = ("Démarre automatiquement à l’ouverture de ta session.", "Start automatically when you sign in."),
            ["Démarrer réduit dans la barre des tâches"] = ("Démarrer réduit dans la barre des tâches", "Start minimized to the taskbar"),
            ["Place la fenêtre Centrum au centre de l’écran lors de son ouverture."] = ("Place la fenêtre Centrum au centre de l’écran lors de son ouverture.", "Center the Centrum window on the screen when it opens."),
            ["Démarre immédiatement le suivi automatique à l’ouverture."] = ("Démarre immédiatement le suivi automatique à l’ouverture.", "Start automatic tracking as soon as the app opens."),
            ["Réduire dans la zone de notification à la fermeture"] = ("Réduire dans la zone de notification à la fermeture", "Minimize to the system tray on close"),
            ["Garde Centrum actif en arrière-plan quand tu fermes la fenêtre."] = ("Garde Centrum actif en arrière-plan quand tu fermes la fenêtre.", "Keep Centrum running in the background when you close the window."),
            ["MISES À JOUR & À PROPOS"] = ("MISES À JOUR & À PROPOS", "UPDATES & ABOUT"),
            ["Centrage intelligent des fenêtres pour Windows 11."] = ("Centrage intelligent des fenêtres pour Windows 11.", "Smart window centering for Windows 11."),
            ["Rechercher des mises à jour"] = ("Rechercher des mises à jour", "Check for updates"),
            ["Créer une archive de tes préférences"] = ("Créer une archive de tes préférences", "Create a backup of your preferences"),
            ["Ouvrir le dossier des préférences"] = ("Ouvrir le dossier des préférences", "Open preferences folder"),
            ["Préférences stockées dans ton profil Windows, séparément des fichiers de l’application. Elles sont conservées après une désinstallation standard."] = ("Préférences stockées dans ton profil Windows, séparément des fichiers de l’application. Elles sont conservées après une désinstallation standard.", "Preferences are stored in your Windows profile, separately from app files. They are retained after a standard uninstall."),
            ["Crédits et licences"] = ("Crédits et licences", "Credits and licenses"),
            ["Technologies, dépendances et licences utilisées par CENTRUM."] = ("Technologies, dépendances et licences utilisées par CENTRUM.", "Technologies, dependencies, and licenses used by CENTRUM."),
            ["CENTRUM — application développée en C# avec .NET 11 et WinUI 3 (Windows App SDK). L’intégration des fenêtres et des matériaux système utilise les API Win32 et DWM de Windows."] = ("CENTRUM — application développée en C# avec .NET 11 et WinUI 3 (Windows App SDK). L’intégration des fenêtres et des matériaux système utilise les API Win32 et DWM de Windows.", "CENTRUM — an app built with C# on .NET 11 and WinUI 3 (Windows App SDK). Window integration and system materials use the Windows Win32 and DWM APIs."),
            ["DÉPENDANCES & LICENCES"] = ("DÉPENDANCES & LICENCES", "DEPENDENCIES & LICENSES"),
            ["Velopack est utilisé pour les mises à jour (licence MIT). Les composants Microsoft .NET et Windows App SDK sont distribués sous leurs licences open source respectives."] = ("Velopack est utilisé pour les mises à jour (licence MIT). Les composants Microsoft .NET et Windows App SDK sont distribués sous leurs licences open source respectives.", "Velopack is used for updates (MIT license). Microsoft .NET and Windows App SDK components are distributed under their respective open-source licenses."),
            ["Langue de l’application"] = ("Langue de l’application", "App language"),
            ["Choisis la langue utilisée dans toute l’interface de CENTRUM."] = ("Choisis la langue utilisée dans toute l’interface de CENTRUM.", "Choose the language used throughout the CENTRUM interface."),
            ["220 ms · Laisse aux nouvelles fenêtres le temps de se stabiliser."] = ("220 ms · Laisse aux nouvelles fenêtres le temps de se stabiliser.", "220 ms · Gives new windows time to settle."),
            ["Découvrez, installez et gérez des extensions Windows avec leurs informations de provenance, leurs licences et leurs détails d’exécution."] = ("Découvrez, installez et gérez des extensions Windows avec leurs informations de provenance, leurs licences et leurs détails d’exécution.", "Discover, install, and manage Windows extensions with provenance, license, and runtime details."),
            ["Le service Windows supervisera les modules en arrière-plan. Un agent dédié restera dans votre session pour les fenêtres, les interactions et les extensions de bureau."] = ("Le service Windows supervisera les modules en arrière-plan. Un agent dédié restera dans votre session pour les fenêtres, les interactions et les extensions de bureau.", "The Windows service will supervise modules in the background. A dedicated agent will remain in your session for windows, interactions, and desktop extensions."),
            ["Service : fondation en préparation"] = ("Service : fondation en préparation", "Service: foundation in progress"),
            ["Agent utilisateur : architecture séparée"] = ("Agent utilisateur : architecture séparée", "User agent: separate architecture"),
            ["Démarrer l’agent"] = ("Démarrer l’agent", "Start agent"),
            ["Vérifier le service"] = ("Vérifier le service", "Check service"),
            ["1 mod référencé"] = ("1 mod référencé", "1 mod referenced"),
            ["Ajuste l’apparence de l’overlay de glisser-déposer de Windows 11 en modifiant une ressource graphique du thème en mémoire."] = ("Ajuste l’apparence de l’overlay de glisser-déposer de Windows 11 en modifiant une ressource graphique du thème en mémoire.", "Adjusts the appearance of the Windows 11 drag-and-drop overlay by changing an in-memory theme graphic resource."),
            ["Source : krlvm · Dernière release upstream connue : 08/06/2022 · Binaire non fourni par CENTRUM"] = ("Source : krlvm · Dernière release upstream connue : 08/06/2022 · Binaire non fourni par CENTRUM", "Source: krlvm · Latest known upstream release: 2022-06-08 · Binary not provided by CENTRUM"),
            ["Non installé"] = ("Non installé", "Not installed"),
            ["Détails du mod"] = ("Détails du mod", "Mod details"),
            ["Chaque fiche distingue les informations confirmées par le dépôt source, les éléments déclarés par l’auteur et les vérifications propres à CENTRUM."] = ("Chaque fiche distingue les informations confirmées par le dépôt source, les éléments déclarés par l’auteur et les vérifications propres à CENTRUM.", "Each entry distinguishes information confirmed by the source repository, author-provided details, and checks performed by CENTRUM."),
            ["La présence d’un dépôt ou d’une licence ne signifie pas qu’un binaire tiers a été audité. Les versions, empreintes, permissions, compatibilités et dates de vérification seront affichées séparément lorsqu’elles sont disponibles."] = ("La présence d’un dépôt ou d’une licence ne signifie pas qu’un binaire tiers a été audité. Les versions, empreintes, permissions, compatibilités et dates de vérification seront affichées séparément lorsqu’elles sont disponibles.", "The presence of a repository or license does not mean a third-party binary has been audited. Versions, hashes, permissions, compatibility, and verification dates will be shown separately when available."),
            ["Langue changée en français."] = ("Langue changée en français.", "Language changed to French."),
            ["Language changed to English."] = ("Langue changée en français.", "Language changed to English."),
            ["CENTRUM a démarré dans la zone de notification."] = ("CENTRUM a démarré dans la zone de notification.", "CENTRUM started in the system tray."),
            ["L’icône de CENTRUM est introuvable dans le dossier Assets."] = ("L’icône de CENTRUM est introuvable dans le dossier Assets.", "The CENTRUM icon could not be found in the Assets folder."),
            ["Impossible de détecter les fenêtres ouvertes pour le moment."] = ("Impossible de détecter les fenêtres ouvertes pour le moment.", "Unable to detect open windows right now."),
            ["Toutes les règles personnalisées ont été supprimées."] = ("Toutes les règles personnalisées ont été supprimées.", "All custom rules have been deleted."),
            ["Saisis une largeur et une hauteur valides."] = ("Saisis une largeur et une hauteur valides.", "Enter a valid width and height."),
            ["Dimensions autorisées : largeur 320–16384 px, hauteur 220–16384 px."] = ("Dimensions autorisées : largeur 320–16384 px, hauteur 220–16384 px.", "Allowed dimensions: width 320–16384 px, height 220–16384 px."),
            ["Thème enregistré."] = ("Thème enregistré.", "Theme saved."),
            ["Le thème est appliqué, mais n’a pas pu être enregistré."] = ("Le thème est appliqué, mais n’a pas pu être enregistré.", "The theme was applied but could not be saved."),
            ["Écran cible mis à jour."] = ("Écran cible mis à jour.", "Target display updated."),
            ["Impossible de modifier le démarrage automatique avec Windows."] = ("Impossible de modifier le démarrage automatique avec Windows.", "Unable to change the Windows startup setting."),
            ["Démarrage automatique avec Windows désactivé."] = ("Démarrage automatique avec Windows désactivé.", "Windows startup disabled."),
            ["Raccourci réinitialisé."] = ("Raccourci réinitialisé.", "Shortcut reset."),
            ["Le centrage de toutes les fenêtres a échoué. Consulte les diagnostics de CENTRUM."] = ("Le centrage de toutes les fenêtres a échoué. Consulte les diagnostics de CENTRUM.", "Centering all windows failed. Check CENTRUM diagnostics."),
            ["Une opération de positionnement a échoué. Consulte les diagnostics de CENTRUM."] = ("Une opération de positionnement a échoué. Consulte les diagnostics de CENTRUM.", "A positioning operation failed. Check CENTRUM diagnostics."),
            ["Centrage auto actif"] = ("Centrage auto actif", "Auto-centering on"),
            ["En pause"] = ("En pause", "Paused"),
            ["Mise à jour de CENTRUM"] = ("Mise à jour de CENTRUM", "CENTRUM update"),
            ["Télécharger la mise à jour"] = ("Télécharger la mise à jour", "Download update"),
            ["Une nouvelle version est disponible"] = ("Une nouvelle version est disponible", "A new version is available"),
            ["CENTRUM téléchargera les fichiers nécessaires avant de redémarrer."] = ("CENTRUM téléchargera les fichiers nécessaires avant de redémarrer.", "CENTRUM will download the required files before restarting."),
            ["VERSION INSTALLÉE"] = ("VERSION INSTALLÉE", "INSTALLED VERSION"),
            ["NOUVELLE VERSION"] = ("NOUVELLE VERSION", "NEW VERSION"),
            ["Prêt à télécharger"] = ("Prêt à télécharger", "Ready to download"),
            ["Le téléchargement ne commencera qu’après ta confirmation."] = ("Le téléchargement ne commencera qu’après ta confirmation.", "The download will only start after you confirm."),
            ["CENTRUM sera fermé puis relancé automatiquement pour terminer l’installation."] = ("CENTRUM sera fermé puis relancé automatiquement pour terminer l’installation.", "CENTRUM will close and restart automatically to complete the installation."),
            ["Téléchargement…"] = ("Téléchargement…", "Downloading…"),
            ["Téléchargement de la mise à jour"] = ("Téléchargement de la mise à jour", "Downloading update"),
            ["Récupération et vérification des fichiers de CENTRUM."] = ("Récupération et vérification des fichiers de CENTRUM.", "Retrieving and verifying CENTRUM files."),
            ["Vérification et préparation des fichiers…"] = ("Vérification et préparation des fichiers…", "Verifying and preparing files…"),
            ["Téléchargement sécurisé des fichiers de mise à jour…"] = ("Téléchargement sécurisé des fichiers de mise à jour…", "Downloading update files securely…"),
            ["Téléchargement terminé"] = ("Téléchargement terminé", "Download complete"),
            ["La mise à jour est prête. Confirme pour redémarrer CENTRUM et l’installer."] = ("La mise à jour est prête. Confirme pour redémarrer CENTRUM et l’installer.", "The update is ready. Confirm to restart CENTRUM and install it."),
            ["Redémarrer et installer"] = ("Redémarrer et installer", "Restart and install"),
            ["Plus tard"] = ("Plus tard", "Later"),
            ["Le téléchargement a échoué"] = ("Le téléchargement a échoué", "Download failed"),
            ["Vérifie ta connexion puis réessaie. Détail : {0}"] = ("Vérifie ta connexion puis réessaie. Détail : {0}", "Check your connection and try again. Details: {0}"),
            ["Fermer"] = ("Fermer", "Close"),
            ["CENTRUM MODS · FICHE TECHNIQUE"] = ("CENTRUM MODS · FICHE TECHNIQUE", "CENTRUM MODS · TECHNICAL DETAILS"),
            ["Présentation"] = ("Présentation", "Overview"),
            ["Provenance"] = ("Provenance", "Provenance"),
            ["Éditeur / auteur"] = ("Éditeur / auteur", "Publisher / author"),
            ["Version upstream"] = ("Version upstream", "Upstream version"),
            ["Dépôt source"] = ("Dépôt source", "Source repository"),
            ["Dernière release connue"] = ("Dernière release connue", "Latest known release"),
            ["Release"] = ("Release", "Release"),
            ["Licence et distribution"] = ("Licence et distribution", "License and distribution"),
            ["Licence"] = ("Licence", "License"),
            ["Texte de licence"] = ("Texte de licence", "License text"),
            ["Distribution"] = ("Distribution", "Distribution"),
            ["Exécution et permissions"] = ("Exécution et permissions", "Execution and permissions"),
            ["Type d’exécution"] = ("Type d’exécution", "Execution model"),
            ["Comportement"] = ("Comportement", "Behavior"),
            ["Permissions"] = ("Permissions", "Permissions"),
            ["Compatibilité"] = ("Compatibilité", "Compatibility"),
            ["Vérification CENTRUM"] = ("Vérification CENTRUM", "CENTRUM verification"),
            ["Capacités"] = ("Capacités", "Capabilities"),
            ["Notes techniques"] = ("Notes techniques", "Technical notes"),
            ["Ouvrir le dépôt source"] = ("Ouvrir le dépôt source", "Open source repository"),
            ["Voir la release upstream"] = ("Voir la release upstream", "View upstream release"),
            ["Service : demande d’installation…"] = ("Service : demande d’installation…", "Service: installation requested…"),
            ["Service : vérification en cours…"] = ("Service : vérification en cours…", "Service: checking…"),
            ["Agent utilisateur : démarré ou déjà actif"] = ("Agent utilisateur : démarré ou déjà actif", "User agent: started or already running"),
            ["Agent utilisateur : exécutable introuvable ou démarrage impossible"] = ("Agent utilisateur : exécutable introuvable ou démarrage impossible", "User agent: executable not found or startup failed"),
            ["Service : connecté — canal local disponible"] = ("Service : connecté — canal local disponible", "Service: connected — local channel available"),
            ["Service : non détecté — installation du service à effectuer"] = ("Service : non détecté — installation du service à effectuer", "Service: not detected — installation required"),
            ["Raccourcis clavier"] = ("Raccourcis clavier", "Keyboard shortcuts"),
            ["Centrage auto : En pause"] = ("Centrage auto : En pause", "Auto-centering: Paused"),
            ["Tableau de bord"] = ("Tableau de bord", "Dashboard"),
            ["Centrer maintenant"] = ("Centrer maintenant", "Center now"),
            ["Exclure cette application du centrage automatique"] = ("Exclure cette application du centrage automatique", "Exclude this app from automatic centering"),
            ["Centrage automatique"] = ("Centrage automatique", "Automatic centering"),
            ["Tout centrer"] = ("Tout centrer", "Center all"),
            ["Configurer les raccourcis"] = ("Configurer les raccourcis", "Configure shortcuts"),
            ["Mode du centrage automatique"] = ("Mode du centrage automatique", "Automatic centering mode"),
            ["Enregistrer le profil"] = ("Enregistrer le profil", "Save profile"),
            ["Appliquer maintenant"] = ("Appliquer maintenant", "Apply now"),
            ["Tout effacer"] = ("Tout effacer", "Clear all"),
            ["Actif globalement"] = ("Actif globalement", "Enabled globally"),
            ["Trouver libre"] = ("Trouver libre", "Find available"),
            ["Activer ou mettre en pause le centrage automatique"] = ("Activer ou mettre en pause le centrage automatique", "Enable or pause automatic centering"),
            ["Lancer Centrum avec Windows"] = ("Lancer Centrum avec Windows", "Launch Centrum with Windows"),
            ["Ouvre Centrum directement dans la zone de notification."] = ("Ouvre Centrum directement dans la zone de notification.", "Open Centrum directly in the system tray."),
            ["Centrer Centrum au lancement"] = ("Centrer Centrum au lancement", "Center Centrum on launch"),
            ["Activer le centrage automatique au lancement"] = ("Activer le centrage automatique au lancement", "Enable automatic centering on launch"),
            ["Une infrastructure commune pour vos extensions"] = ("Une infrastructure commune pour vos extensions", "A shared foundation for your extensions"),
            ["Isolation : un processus distinct selon le type de mod"] = ("Isolation : un processus distinct selon le type de mod", "Isolation: a separate process depending on the mod type"),
            ["Installer le service"] = ("Installer le service", "Install service"),
            ["Extensions disponibles"] = ("Extensions disponibles", "Available extensions"),
            ["Sombre"] = ("Sombre", "Dark"),
            ["Clair"] = ("Clair", "Light"),
            ["Acrylique"] = ("Acrylique", "Acrylic"),
            ["1 règle personnalisée active"] = ("1 règle personnalisée active", "1 active custom rule"),
            ["Matériau de fenêtre enregistré."] = ("Matériau de fenêtre enregistré.", "Window material saved."),
            ["Matériau appliqué, mais non enregistré."] = ("Matériau appliqué, mais non enregistré.", "Material applied but not saved."),
            ["Le matériau demandé n’a pas pu être appliqué."] = ("Le matériau demandé n’a pas pu être appliqué.", "The requested material could not be applied."),
            ["Animations de l’interface activées."] = ("Animations de l’interface activées.", "Interface animations enabled."),
            ["Animations de l’interface désactivées."] = ("Animations de l’interface désactivées.", "Interface animations disabled."),
            ["Le réglage des animations est appliqué, mais n’a pas pu être enregistré."] = ("Le réglage des animations est appliqué, mais n’a pas pu être enregistré.", "The animation setting was applied but could not be saved."),
            ["Window Motion activé : les opérations de CENTRUM sont animées."] = ("Window Motion activé : les opérations de CENTRUM sont animées.", "Window Motion enabled: CENTRUM operations are animated."),
            ["Window Motion désactivé : placement instantané des fenêtres."] = ("Window Motion désactivé : placement instantané des fenêtres.", "Window Motion disabled: windows are positioned instantly."),
            ["Le réglage Window Motion est appliqué, mais n’a pas pu être enregistré."] = ("Le réglage Window Motion est appliqué, mais n’a pas pu être enregistré.", "The Window Motion setting was applied but could not be saved."),
            [" (Maximisée)"] = (" (Maximisée)", " (Maximized)"),
            ["Un seul écran actif détecté"] = ("Un seul écran actif détecté", "Only one active display detected"),
            ["Aucune fenêtre compatible prête à être centrée."] = ("Aucune fenêtre compatible prête à être centrée.", "No compatible windows are ready to be centered."),
            ["1 fenêtre visible prête à être replacée sans changer le focus."] = ("1 fenêtre visible prête à être replacée sans changer le focus.", "1 visible window is ready to be repositioned without changing focus."),
            ["La règle a été modifiée, mais n’a pas pu être enregistrée."] = ("La règle a été modifiée, mais n’a pas pu être enregistrée.", "The rule was changed but could not be saved."),
            ["Fenêtre réduite vers son bouton dans la barre des tâches."] = ("Fenêtre réduite vers son bouton dans la barre des tâches.", "Window minimized to its taskbar button."),
            ["Profil modifié, mais l’enregistrement a échoué."] = ("Profil modifié, mais l’enregistrement a échoué.", "The profile was changed but could not be saved."),
            ["Impossible d’enregistrer le profil personnalisé."] = ("Impossible d’enregistrer le profil personnalisé.", "Unable to save the custom profile."),
            ["Profil personnalisé supprimé pour cette application."] = ("Profil personnalisé supprimé pour cette application.", "Custom profile deleted for this app."),
            ["Aucun profil enregistré pour cette application."] = ("Aucun profil enregistré pour cette application.", "No profile saved for this app."),
            ["Profil personnalisé mis à jour."] = ("Profil personnalisé mis à jour.", "Custom profile updated."),
            ["Mode de centrage automatique enregistré."] = ("Mode de centrage automatique enregistré.", "Automatic centering mode saved."),
            ["Mode modifié, mais non enregistré."] = ("Mode modifié, mais non enregistré.", "Mode changed but not saved."),
            ["Toutes les nouvelles fenêtres sont centrées, sauf les applications marquées « Ne jamais centrer »."] = ("Toutes les nouvelles fenêtres sont centrées, sauf les applications marquées « Ne jamais centrer ».","All new windows are centered except apps marked “Never center”."),
            ["Seules les applications explicitement marquées « Toujours centrer » sont centrées automatiquement."] = ("Seules les applications explicitement marquées « Toujours centrer » sont centrées automatiquement.", "Only apps explicitly marked “Always center” are centered automatically."),
            ["Règle ajoutée, mais non enregistrée."] = ("Règle ajoutée, mais non enregistrée.", "Rule added but not saved."),
            ["La règle a été retirée, mais n’a pas pu être enregistrée."] = ("La règle a été retirée, mais n’a pas pu être enregistrée.", "The rule was removed but could not be saved."),
            ["Effacer toutes les règles ?"] = ("Effacer toutes les règles ?", "Clear all rules?"),
            ["Aucune fenêtre centrée pour le moment"] = ("Aucune fenêtre centrée pour le moment", "No windows centered yet"),
            ["Une fenêtre a été centrée sans changer le focus."] = ("Une fenêtre a été centrée sans changer le focus.", "A window was centered without changing focus."),
            ["Centrum démarrera avec Windows."] = ("Centrum démarrera avec Windows.", "Centrum will start with Windows."),
            ["Sauvegarde créée"] = ("Sauvegarde créée", "Backup created"),
            ["Recherche de mises à jour…"] = ("Recherche de mises à jour…", "Checking for updates…"),
            ["Cette version portable ou de développement ne prend pas en charge les mises à jour intégrées."] = ("Cette version portable ou de développement ne prend pas en charge les mises à jour intégrées.", "This portable or development build does not support in-app updates."),
            ["Fermeture de CENTRUM pour appliquer la mise à jour…"] = ("Fermeture de CENTRUM pour appliquer la mise à jour…", "Closing CENTRUM to apply the update…"),
            ["La recherche de mises à jour a échoué. Réessaie dans quelques instants."] = ("La recherche de mises à jour a échoué. Réessaie dans quelques instants.", "The update check failed. Try again in a moment."),
            ["Le centrage automatique n’a pas pu démarrer."] = ("Le centrage automatique n’a pas pu démarrer.", "Automatic centering could not start."),
            ["Centrer toutes les fenêtres"] = ("Centrer toutes les fenêtres", "Center all windows"),
            ["Actif. Les nouvelles fenêtres compatibles sont centrées."] = ("Actif. Les nouvelles fenêtres compatibles sont centrées.", "Active. New compatible windows are centered."),
            ["Impossible de démarrer le centrage automatique."] = ("Impossible de démarrer le centrage automatique.", "Unable to start automatic centering."),
            ["Conflit détecté — déjà réservé par une autre application"] = ("Conflit détecté — déjà réservé par une autre application", "Conflict detected — already reserved by another app"),
            ["Aucune combinaison libre trouvée automatiquement."] = ("Aucune combinaison libre trouvée automatiquement.", "No available shortcut combination found automatically."),
            ["Le raccourci par défaut est déjà utilisé par une autre application."] = ("Le raccourci par défaut est déjà utilisé par une autre application.", "The default shortcut is already used by another app."),
            ["Tous les raccourcis ont été réinitialisés."] = ("Tous les raccourcis ont été réinitialisés.", "All shortcuts have been reset."),
            ["Certains raccourcis par défaut sont en conflit avec d’autres logiciels."] = ("Certains raccourcis par défaut sont en conflit avec d’autres logiciels.", "Some default shortcuts conflict with other software."),
            ["Sélectionne au moins un modificateur (Ctrl, Maj, Alt ou Win)."] = ("Sélectionne au moins un modificateur (Ctrl, Maj, Alt ou Win).", "Select at least one modifier (Ctrl, Shift, Alt, or Win)."),
            ["Sélectionne au moins un modificateur : Ctrl, Maj, Alt ou Win."] = ("Sélectionne au moins un modificateur : Ctrl, Maj, Alt ou Win.", "Select at least one modifier: Ctrl, Shift, Alt, or Win."),
            ["Raccourci enregistré."] = ("Raccourci enregistré.", "Shortcut saved."),
            ["Raccourci modifié, mais non enregistré."] = ("Raccourci modifié, mais non enregistré.", "Shortcut changed but not saved."),
            ["Ce raccourci est déjà utilisé. Choisis-en un autre."] = ("Ce raccourci est déjà utilisé. Choisis-en un autre.", "This shortcut is already in use. Choose another."),
            ["Centrage auto : Actif"] = ("Centrage auto : Actif", "Auto-centering: On"),
            ["Actif via relais clavier (combinaison déjà utilisée par Windows/un autre logiciel)"] = ("Actif via relais clavier (combinaison déjà utilisée par Windows/un autre logiciel)", "Active via keyboard fallback (shortcut already used by Windows or another app)"),
            ["Le centrage automatique est actif."] = ("Le centrage automatique est actif.", "Automatic centering is active."),
            ["Le centrage automatique est en pause."] = ("Le centrage automatique est en pause.", "Automatic centering is paused."),
            ["CENTRUM n’a pas été installé avec le programme d’installation pris en charge. Consulte les versions disponibles."] = ("CENTRUM n’a pas été installé avec le programme d’installation pris en charge. Consulte les versions disponibles.", "CENTRUM was not installed using the supported installer. Check the available releases."),
            ["Annuler"] = ("Annuler", "Cancel"),
            ["Ouvrir le dossier"] = ("Ouvrir le dossier", "Open folder"),
            ["Sauvegarde impossible"] = ("Sauvegarde impossible", "Backup failed"),
            ["Personnaliser le raccourci"] = ("Personnaliser le raccourci", "Customize shortcut"),
            ["Enregistrer"] = ("Enregistrer", "Save"),
            ["Acrylique n’est pas pris en charge sur cette session Windows."] = ("Acrylique n’est pas pris en charge sur cette session Windows.", "Acrylic is not supported in this Windows session."),
            ["Mica n’est pas pris en charge sur cette session Windows."] = ("Mica n’est pas pris en charge sur cette session Windows.", "Mica is not supported in this Windows session."),
            ["Saisis un nom de processus (ex : notepad ou chrome)."] = ("Saisis un nom de processus (ex : notepad ou chrome).", "Enter a process name (e.g. notepad or chrome)."),
            ["Ctrl + Maj"] = ("Ctrl + Maj", "Ctrl + Shift"),
            ["Maj"] = ("Maj", "Shift"),
            ["Actif. Les nouvelles fenêtres compatibles sont centrées."] = ("Actif. Les nouvelles fenêtres compatibles sont centrées.", "Active. New compatible windows are centered."),
            ["Windows n’a pas pu réduire cette fenêtre."] = ("Windows n’a pas pu réduire cette fenêtre.", "Windows could not minimize this window."),
            ["Tout centrer · profil personnalisé"] = ("Tout centrer · profil personnalisé", "Center all · custom profile"),
            ["Centrée"] = ("Centrée", "Centered"),
            ["Centrée · profil personnalisé"] = ("Centrée · profil personnalisé", "Centered · custom profile"),
            ["Fenêtre centrée."] = ("Fenêtre centrée.", "Window centered."),
            ["Fenêtre maximisée — active la restauration dans Paramètres pour la centrer."] = ("Fenêtre maximisée — active la restauration dans Paramètres pour la centrer.", "Window is maximized — enable restore in Settings to center it."),
            ["Fenêtre maximisée — active la restauration dans Paramètres pour la redimensionner."] = ("Fenêtre maximisée — active la restauration dans Paramètres pour la redimensionner.", "Window is maximized — enable restore in Settings to resize it."),
            ["Fenêtre en plein écran ignorée."] = ("Fenêtre en plein écran ignorée.", "Full-screen window ignored."),
            ["Cette fenêtre n’est plus disponible pour le centrage."] = ("Cette fenêtre n’est plus disponible pour le centrage.", "This window is no longer available for centering."),
            ["Impossible d’appliquer ces dimensions à cette fenêtre."] = ("Impossible d’appliquer ces dimensions à cette fenêtre.", "Unable to apply these dimensions to this window."),
            ["Aucune fenêtre compatible à centrer."] = ("Aucune fenêtre compatible à centrer.", "No compatible windows to center."),
            ["Centrée (écran principal)"] = ("Centrée (écran principal)", "Centered (primary display)"),
            ["Fenêtre active centrée."] = ("Fenêtre active centrée.", "Active window centered."),
            ["La fenêtre active est maximisée (restauration désactivée dans Paramètres)."] = ("La fenêtre active est maximisée (restauration désactivée dans Paramètres).", "The active window is maximized (restore is disabled in Settings)."),
            ["La fenêtre active est en plein écran et n’a pas été déplacée."] = ("La fenêtre active est en plein écran et n’a pas été déplacée.", "The active window is full-screen and was not moved."),
            ["Aucune fenêtre compatible à déplacer."] = ("Aucune fenêtre compatible à déplacer.", "No compatible windows to move."),
            ["Aucun écran détecté."] = ("Aucun écran détecté.", "No displays detected."),
            ["Écran suivant"] = ("Écran suivant", "Next display"),
            ["Fenêtre déplacée et centrée sur l’écran suivant."] = ("Fenêtre déplacée et centrée sur l’écran suivant.", "Window moved and centered on the next display."),
            ["Un seul écran détecté — fenêtre centrée."] = ("Un seul écran détecté — fenêtre centrée.", "Only one display detected — window centered."),
            ["La fenêtre est en plein écran et n’a pas été déplacée."] = ("La fenêtre est en plein écran et n’a pas été déplacée.", "The window is full-screen and was not moved."),
            ["Impossible de déplacer cette fenêtre."] = ("Impossible de déplacer cette fenêtre.", "Unable to move this window."),
            ["Le suivi de la fenêtre active n’a pas pu démarrer."] = ("Le suivi de la fenêtre active n’a pas pu démarrer.", "Active-window tracking could not start."),
            ["Un événement de fenêtre n’a pas pu être traité."] = ("Un événement de fenêtre n’a pas pu être traité.", "A window event could not be processed."),
            ["Automatique · profil personnalisé"] = ("Automatique · profil personnalisé", "Automatic · custom profile"),
            ["Les paramètres enregistrés n’ont pas pu être chargés. Les réglages par défaut sont actifs."] = ("Les paramètres enregistrés n’ont pas pu être chargés. Les réglages par défaut sont actifs.", "Saved settings could not be loaded. Default settings are active."),
            ["Page précédente"] = ("Page précédente", "Previous page"),
            ["Pavé numérique ×"] = ("Pavé numérique ×", "Numpad ×"),
            ["Pavé numérique +"] = ("Pavé numérique +", "Numpad +"),
            ["Pavé numérique −"] = ("Pavé numérique −", "Numpad −"),
            ["Pavé numérique ,"] = ("Pavé numérique ,", "Numpad ,"),
            ["Pavé numérique ÷"] = ("Pavé numérique ÷", "Numpad ÷"),
            ["Personnalise l'overlay de glisser-déposer de Windows 11."] = ("Personnalise l'overlay de glisser-déposer de Windows 11.", "Customize the Windows 11 drag-and-drop overlay."),
            ["Petit utilitaire Windows qui remplace la bitmap utilisée par le thème DragDrop. Le programme applique la modification à la ressource graphique chargée en mémoire, puis se termine. L'effet reste en place jusqu'au redémarrage de Windows."] = ("Petit utilitaire Windows qui remplace la bitmap utilisée par le thème DragDrop. Le programme applique la modification à la ressource graphique chargée en mémoire, puis se termine. L'effet reste en place jusqu'au redémarrage de Windows.", "A small Windows utility that replaces the bitmap used by the DragDrop theme. It updates the graphic resource loaded in memory, then exits. The effect remains until Windows restarts."),
            ["StartupTask — exécution ponctuelle"] = ("StartupTask — exécution ponctuelle", "StartupTask — one-time execution"),
            ["Windows 11 indiqué par le projet source. Les autres versions de Windows ne sont pas confirmées par CENTRUM."] = ("Windows 11 indiqué par le projet source. Les autres versions de Windows ne sont pas confirmées par CENTRUM.", "Windows 11 is listed by the source project. Other Windows versions have not been confirmed by CENTRUM."),
            ["Ouvre le thème DragDrop de la fenêtre de premier plan, remplace la bitmap de l'overlay en mémoire, libère les ressources et quitte. Ce n'est pas un processus résident."] = ("Ouvre le thème DragDrop de la fenêtre de premier plan, remplace la bitmap de l'overlay en mémoire, libère les ressources et quitte. Ce n'est pas un processus résident.", "Opens the DragDrop theme for the foreground window, replaces the overlay bitmap in memory, releases resources, and exits. It is not a resident process."),
            ["L'exécutable principal est annoncé sans élévation. Le script Install.cmd d'origine demande des droits administrateur pour configurer le démarrage automatique."] = ("L'exécutable principal est annoncé sans élévation. Le script Install.cmd d'origine demande des droits administrateur pour configurer le démarrage automatique.", "The main executable is reported to run without elevation. The original Install.cmd script requests administrator rights to configure automatic startup."),
            ["Archive ZIP publiée par le dépôt upstream. Aucun exécutable tiers n'est embarqué dans CENTRUM dans cette fondation."] = ("Archive ZIP publiée par le dépôt upstream. Aucun exécutable tiers n'est embarqué dans CENTRUM dans cette fondation.", "ZIP archive published by the upstream repository. No third-party executable is bundled with this CENTRUM foundation."),
            ["Dépôt, README, code source et métadonnées de release consultés. Le binaire upstream n'a pas fait l'objet d'un audit de sécurité indépendant par CENTRUM."] = ("Dépôt, README, code source et métadonnées de release consultés. Le binaire upstream n'a pas fait l'objet d'un audit de sécurité indépendant par CENTRUM.", "Repository, README, source code, and release metadata reviewed. The upstream binary has not undergone an independent security audit by CENTRUM."),
            ["Personnalisation de l'overlay de glisser-déposer"] = ("Personnalisation de l'overlay de glisser-déposer", "Drag-and-drop overlay customization"),
            ["Application ponctuelle au démarrage"] = ("Application ponctuelle au démarrage", "One-time startup application"),
            ["Aucun processus résident nécessaire"] = ("Aucun processus résident nécessaire", "No resident process required"),
            ["Le code source utilise OpenThemeData avec la classe de thème DragDrop."] = ("Le code source utilise OpenThemeData avec la classe de thème DragDrop.", "The source code uses OpenThemeData with the DragDrop theme class."),
            ["La bitmap de thème est récupérée puis modifiée en mémoire avec les API UxTheme."] = ("La bitmap de thème est récupérée puis modifiée en mémoire avec les API UxTheme.", "The theme bitmap is retrieved and modified in memory using the UxTheme APIs."),
            ["La modification n'est pas persistée dans les fichiers système et peut disparaître au redémarrage."] = ("La modification n'est pas persistée dans les fichiers système et peut disparaître au redémarrage.", "The change is not persisted in system files and may disappear after a restart."),
            ["CENTRUM devra conserver l'attribution, la licence GPL-3.0 et les notices requises si le code ou un binaire est redistribué."] = ("CENTRUM devra conserver l'attribution, la licence GPL-3.0 et les notices requises si le code ou un binaire est redistribué.", "CENTRUM must retain attribution, the GPL-3.0 license, and required notices if the code or a binary is redistributed."),
            ["Service : exécutable absent du package. Réinstalle une version contenant CENTRUM Mods."] = ("Service : exécutable absent du package. Réinstalle une version contenant CENTRUM Mods.", "Service: executable missing from the package. Reinstall a version that includes CENTRUM Mods."),
            ["Service : installation impossible ({ex.Message})."] = ("Service : installation impossible ({ex.Message}).", "Service: installation failed ({ex.Message})."),
            ["Service : Windows a refusé l'installation ou la vérification (code {result})."] = ("Service : Windows a refusé l'installation ou la vérification (code {result}).", "Service: Windows denied installation or verification (code {result})."),
            ["Service : installé, vérifié et opérationnel (compte LocalService)."] = ("Service : installé, vérifié et opérationnel (compte LocalService).", "Service: installed, verified, and running (LocalService account)."),
            ["Service installé, mais le canal local ne répond pas encore. Vérifie l'état du service Windows."] = ("Service installé, mais le canal local ne répond pas encore. Vérifie l'état du service Windows.", "Service installed, but the local channel is not responding yet. Check the Windows service status."),
            ["Installation annulée : l'autorisation administrateur n'a pas été accordée."] = ("Installation annulée : l'autorisation administrateur n'a pas été accordée.", "Installation cancelled: administrator permission was not granted."),
            ["Arrêt de l'agent non confirmé : {ex.Message}"] = ("Arrêt de l'agent non confirmé : {ex.Message}", "Agent shutdown could not be confirmed: {ex.Message}"),
            ["Aucun service CENTRUM Mods enregistré ; aucun nettoyage système supplémentaire requis."] = ("Aucun service CENTRUM Mods enregistré ; aucun nettoyage système supplémentaire requis.", "No CENTRUM Mods service is registered; no additional system cleanup is required."),
            ["Nettoyage Velopack terminé : agent arrêté, service supprimé et dossier ProgramData nettoyé."] = ("Nettoyage Velopack terminé : agent arrêté, service supprimé et dossier ProgramData nettoyé.", "Velopack cleanup completed: agent stopped, service removed, and ProgramData folder cleaned."),
            ["Nettoyage Velopack incomplet (code {result}). Le service ou ses fichiers peuvent nécessiter une intervention administrateur."] = ("Nettoyage Velopack incomplet (code {result}). Le service ou ses fichiers peuvent nécessiter une intervention administrateur.", "Velopack cleanup incomplete (code {result}). The service or its files may require administrator attention."),
            ["Élévation refusée pendant la désinstallation : le service n'a pas été supprimé."] = ("Élévation refusée pendant la désinstallation : le service n'a pas été supprimé.", "Elevation was denied during uninstall: the service was not removed."),
            ["Échec du nettoyage avant désinstallation : {ex}"] = ("Échec du nettoyage avant désinstallation : {ex}", "Pre-uninstall cleanup failed: {ex}"),
            ["Le processus d'installation du service n'a pas démarré."] = ("Le processus d'installation du service n'a pas démarré.", "The service installation process did not start."),
            ["Le processus de nettoyage du service n'a pas démarré."] = ("Le processus de nettoyage du service n'a pas démarré.", "The service cleanup process did not start."),
            ["Le nettoyage du service a dépassé le délai autorisé par Velopack."] = ("Le nettoyage du service a dépassé le délai autorisé par Velopack.", "Service cleanup exceeded the time limit allowed by Velopack."),
            ["Le service existant ne correspond pas à l'identité CENTRUM attendue."] = ("Le service existant ne correspond pas à l'identité CENTRUM attendue.", "The existing service does not match the expected CENTRUM identity."),
            ["Le dossier ProgramData existe sans marqueur de propriété ; remplacement refusé."] = ("Le dossier ProgramData existe sans marqueur de propriété ; remplacement refusé.", "The ProgramData folder exists without an ownership marker; replacement was refused."),
            ["Le marqueur de propriété du dossier ProgramData est invalide."] = ("Le marqueur de propriété du dossier ProgramData est invalide.", "The ProgramData ownership marker is invalid."),
            ["Le package du service est vide."] = ("Le package du service est vide.", "The service package is empty."),
            ["Le service a disparu pendant son arrêt."] = ("Le service a disparu pendant son arrêt.", "The service disappeared while stopping."),
            ["Le service existant ne s'est pas arrêté dans le délai prévu."] = ("Le service existant ne s'est pas arrêté dans le délai prévu.", "The existing service did not stop within the expected time."),
            ["Le nouveau service n'a pas atteint l'état Running."] = ("Le nouveau service n'a pas atteint l'état Running.", "The new service did not reach the Running state."),
            ["Échec de transaction : {failure}"] = ("Échec de transaction : {failure}", "Transaction failed: {failure}"),
            ["ATTENTION : sauvegarde conservée à {backup} ; restauration impossible : {($_.Exception.Message)}"] = ("ATTENTION : sauvegarde conservée à {backup} ; restauration impossible : {($_.Exception.Message)}", "WARNING: backup retained at {backup}; restoration failed: {($_.Exception.Message)}"),
            ["Paramètres · fenêtres centrées pendant cette session"] = ("Paramètres · fenêtres centrées pendant cette session", "Settings · windows centered this session"),
            ["CRÉATION & DÉVELOPPEMENT"] = ("CRÉATION & DÉVELOPPEMENT", "CREATION & DEVELOPMENT"),
            ["Créateur et développeur principal de CENTRUM. Conception du produit, développement logiciel et maintenance du projet."] = ("Créateur et développeur principal de CENTRUM. Conception du produit, développement logiciel et maintenance du projet.", "Creator and lead developer of CENTRUM. Product design, software development, and project maintenance."),
            ["Profil développeur · GitHub"] = ("Profil développeur · GitHub", "Developer profile · GitHub"),
            ["© 2026 JULAI GAVENOU. Tous droits réservés, sous réserve des licences des composants tiers."] = ("© 2026 JULAI GAVENOU. Tous droits réservés, sous réserve des licences des composants tiers.", "© 2026 JULAI GAVENOU. All rights reserved, subject to third-party component licenses."),
            ["CONDITIONS D’UTILISATION"] = ("CONDITIONS D’UTILISATION", "TERMS OF USE"),
            ["CENTRUM est fourni comme outil de productivité Windows. Vous êtes responsable des fenêtres, applications et paramètres que vous choisissez de modifier. Vérifiez les résultats avant d’utiliser CENTRUM dans un environnement professionnel ou critique. Toute redistribution ou modification doit respecter les licences applicables et les droits des composants tiers."] = ("CENTRUM est fourni comme outil de productivité Windows. Vous êtes responsable des fenêtres, applications et paramètres que vous choisissez de modifier. Vérifiez les résultats avant d’utiliser CENTRUM dans un environnement professionnel ou critique. Toute redistribution ou modification doit respecter les licences applicables et les droits des composants tiers.", "CENTRUM is provided as a Windows productivity tool. You are responsible for the windows, applications, and settings you choose to modify. Verify results before using CENTRUM in a professional or critical environment. Any redistribution or modification must comply with applicable licenses and third-party rights."),
            ["Le logiciel est fourni « en l’état », dans les limites autorisées par la loi. Aucune garantie de disponibilité, d’absence d’erreur ou d’adéquation à un usage particulier n’est promise. L’utilisation du logiciel vaut acceptation de ces conditions."] = ("Le logiciel est fourni « en l’état », dans les limites autorisées par la loi. Aucune garantie de disponibilité, d’absence d’erreur ou d’adéquation à un usage particulier n’est promise. L’utilisation du logiciel vaut acceptation de ces conditions.", "The software is provided “as is”, to the extent permitted by law. No guarantee of availability, error-free operation, or fitness for a particular purpose is made. Use of the software constitutes acceptance of these terms."),
            ["MENTIONS LÉGALES"] = ("MENTIONS LÉGALES", "LEGAL NOTICES"),
            ["Éditeur et responsable du projet : JULAI GAVENOU. Projet : CENTRUM. Dépôt et canal public de développement : GitHub · Ulai12/CENTRUM. CENTRUM est un logiciel indépendant et n’est ni édité, ni sponsorisé, ni certifié par Microsoft."] = ("Éditeur et responsable du projet : JULAI GAVENOU. Projet : CENTRUM. Dépôt et canal public de développement : GitHub · Ulai12/CENTRUM. CENTRUM est un logiciel indépendant et n’est ni édité, ni sponsorisé, ni certifié par Microsoft.", "Publisher and project lead: JULAI GAVENOU. Project: CENTRUM. Repository and public development channel: GitHub · Ulai12/CENTRUM. CENTRUM is an independent software project and is not published, sponsored, or certified by Microsoft."),
            ["Windows, WinUI et .NET sont des marques ou technologies de leurs propriétaires respectifs. Les composants tiers restent soumis à leurs propres licences. Les informations d’identification commerciale ou d’immatriculation ne sont pas publiées dans cette version."] = ("Windows, WinUI et .NET sont des marques ou technologies de leurs propriétaires respectifs. Les composants tiers restent soumis à leurs propres licences. Les informations d’identification commerciale ou d’immatriculation ne sont pas publiées dans cette version.", "Windows, WinUI, and .NET are trademarks or technologies of their respective owners. Third-party components remain subject to their own licenses. Business identification or registration details are not published in this version."),
            ["Dépôt officiel de CENTRUM"] = ("Dépôt officiel de CENTRUM", "Official CENTRUM repository")
        };

    private static readonly Dictionary<string, string> ReverseEntries = BuildReverseEntries();
    private static string _language = "fr";

    public static string Language => _language;
    public static bool IsEnglish => _language == "en";
    public static event Action? LanguageChanged;

    public static void Initialize()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryPath, writable: false);
            _language = key?.GetValue(SettingKey) as string == "en" ? "en" : "fr";
        }
        catch
        {
            _language = "fr";
        }
    }

    public static void SetLanguage(string language)
    {
        _language = language == "en" ? "en" : "fr";
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RegistryPath, writable: true);
            key?.SetValue(SettingKey, _language, RegistryValueKind.String);
        }
        catch
        {
            // Localization remains available for the current session if settings cannot be written.
        }

        LanguageChanged?.Invoke();
    }

    public static string Get(string frenchText)
    {
        if (Entries.TryGetValue(frenchText, out var entry))
            return IsEnglish ? entry.English : entry.French;
        if (ReverseEntries.TryGetValue(frenchText, out string? french))
            return IsEnglish && Entries.TryGetValue(french, out var reverse) ? reverse.English : french;

        if (IsEnglish)
        {
            if (frenchText.Contains("Ctrl + Maj", StringComparison.Ordinal))
                return frenchText.Replace("Ctrl + Maj", "Ctrl + Shift", StringComparison.Ordinal);

            if (frenchText.StartsWith("Tes préférences ont été archivées.\\n\\n", StringComparison.Ordinal))
                return "Your preferences have been backed up.\\n\\n" + frenchText["Tes préférences ont été archivées.\\n\\n".Length..];
            if (frenchText.StartsWith("CENTRUM n’a pas pu créer l’archive.\\n\\nDétail : ", StringComparison.Ordinal))
                return "CENTRUM could not create the backup.\\n\\nDetails: " + frenchText["CENTRUM n’a pas pu créer l’archive.\\n\\nDétail : ".Length..];

            var clearRules = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Cette action supprimera les (\d+) règles personnalisées enregistrées\.$");
            if (clearRules.Success) return $"This will delete {clearRules.Groups[1].Value} saved custom rules.";

            var hotkeyConflict = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Conflit système détecté sur (.+) raccourci\(s\) — relais clavier actif\.$");
            if (hotkeyConflict.Success) return $"System conflict detected on {hotkeyConflict.Groups[1].Value} shortcut(s) — keyboard fallback active.";
            var customProfile = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Profil personnalisé · (.+) × (.+)$");
            if (customProfile.Success) return $"Custom profile · {customProfile.Groups[1].Value} × {customProfile.Groups[2].Value}";
            var customSize = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Fenêtre ajustée à (.+) × (.+) px et centrée\.$");
            if (customSize.Success) return $"Window resized to {customSize.Groups[1].Value} × {customSize.Groups[2].Value} px and centered.";
            var serviceInstallFailure = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Service : installation impossible \((.+)\)\.$");
            if (serviceInstallFailure.Success) return $"Service: installation failed ({serviceInstallFailure.Groups[1].Value}).";
            var servicePermissionFailure = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Service : Windows a refusé l'installation ou la vérification \(code (.+)\)\.$");
            if (servicePermissionFailure.Success) return $"Service: Windows denied installation or verification (code {servicePermissionFailure.Groups[1].Value}).";
            var numericPad = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Pavé numérique (.+)$");
            if (numericPad.Success) return $"Numpad {numericPad.Groups[1].Value}";
            var centeredPercent = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Centrée \((\d+) %\)$");
            if (centeredPercent.Success) return $"Centered ({centeredPercent.Groups[1].Value}%)";
            var windowPercent = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Fenêtre ajustée à (\d+) % et centrée\.$");
            if (windowPercent.Success) return $"Window resized to {windowPercent.Groups[1].Value}% and centered.";
            var activeWindowPercent = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Fenêtre active ajustée à (\d+) % et centrée\.$");
            if (activeWindowPercent.Success) return $"Active window resized to {activeWindowPercent.Groups[1].Value}% and centered.";
            var installVersion = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Installation de la version (.+)…$");
            if (installVersion.Success) return $"Installing version {installVersion.Groups[1].Value}…";
            var currentVersion = System.Text.RegularExpressions.Regex.Match(frenchText, @"^CENTRUM est à jour · Version (.+)\.$");
            if (currentVersion.Success) return $"CENTRUM is up to date · Version {currentVersion.Groups[1].Value}.";
            var savedProfile = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Profil enregistré : (.+) × (.+) px · réutilisé automatiquement pour (.+)\.$");
            if (savedProfile.Success) return $"Saved profile: {savedProfile.Groups[1].Value} × {savedProfile.Groups[2].Value} px · automatically reused for {savedProfile.Groups[3].Value}.";
            var iconFailure = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Impossible d’appliquer l’icône de CENTRUM : (.+)$");
            if (iconFailure.Success) return $"Unable to apply the CENTRUM icon: {iconFailure.Groups[1].Value}";
            var backdropFailure = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Impossible d’appliquer ce matériau de fenêtre : (.+)$");
            if (backdropFailure.Success) return $"Unable to apply this window material: {backdropFailure.Groups[1].Value}";

            var updatedRule = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Règle mise à jour pour (.+)\.$");
            if (updatedRule.Success) return $"Rule updated for {updatedRule.Groups[1].Value}.";
            var toggledRule = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Règle basculée pour (.+)\.$");
            if (toggledRule.Success) return $"Rule toggled for {toggledRule.Groups[1].Value}.";
            var addedRule = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Règle ajoutée pour (.+)\.$");
            if (addedRule.Success) return $"Rule added for {addedRule.Groups[1].Value}.";
            var removedRule = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Règle supprimée : (.+)\.$");
            if (removedRule.Success) return $"Rule removed: {removedRule.Groups[1].Value}.";
            var excluded = System.Text.RegularExpressions.Regex.Match(frenchText, @"^(.+) est désormais exclue du centrage automatique\.$");
            if (excluded.Success) return $"{excluded.Groups[1].Value} is now excluded from automatic centering.";
            var updateAvailable = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Mise à jour (.+) disponible\.$");
            if (updateAvailable.Success) return $"Update {updateAvailable.Groups[1].Value} is available.";
            var updateFailed = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Mise à jour impossible : (.+)$");
            if (updateFailed.Success) return $"Update failed: {updateFailed.Groups[1].Value}";
            var preferencesFolder = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Dossier des préférences : (.+)$");
            if (preferencesFolder.Success) return $"Preferences folder: {preferencesFolder.Groups[1].Value}";
            var savedDimensions = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Dimensions personnalisées enregistrées pour (.+)\.$");
            if (savedDimensions.Success) return $"Custom dimensions saved for {savedDimensions.Groups[1].Value}.";
            var assignedShortcut = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Raccourci disponible assigné : (.+)\.$");
            if (assignedShortcut.Success) return $"Available shortcut assigned: {assignedShortcut.Groups[1].Value}.";
            var centeredWindows = System.Text.RegularExpressions.Regex.Match(frenchText, @"^(\d+) fenêtres ont été centrées sans changer le focus\.$");
            if (centeredWindows.Success) return $"{centeredWindows.Groups[1].Value} windows were centered without changing focus.";
            var centeredFailure = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Échec du centrage de toutes les fenêtres : (.+)$");
            if (centeredFailure.Success) return $"Centering all windows failed: {centeredFailure.Groups[1].Value}";
            if (frenchText == "Un seul écran actif détecté") return "Only one active display detected";
            if (frenchText == "Le centrage automatique est en pause.") return "Automatic centering is paused.";

            var centered = System.Text.RegularExpressions.Regex.Match(frenchText, @"^(\d+) fenêtres centrées$");
            if (centered.Success) return $"{centered.Groups[1].Value} windows centered";
            if (frenchText == "1 fenêtre centrée") return "1 window centered";

            var rules = System.Text.RegularExpressions.Regex.Match(frenchText, @"^(\d+) règles personnalisées actives$");
            if (rules.Success) return $"{rules.Groups[1].Value} active custom rules";
            var history = System.Text.RegularExpressions.Regex.Match(frenchText, @"^Historique \((\d+)\)$");
            if (history.Success) return $"History ({history.Groups[1].Value})";

            var shortcuts = System.Text.RegularExpressions.Regex.Match(frenchText, @"^(\d+)/(\d+) raccourcis globaux actifs$");
            if (shortcuts.Success) return $"{shortcuts.Groups[1].Value}/{shortcuts.Groups[2].Value} active global shortcuts";

            if (frenchText == "Aucune règle personnalisée") return "No custom rules";
            if (frenchText == "Cible : écran où se trouve le curseur") return "Target: display under cursor";
            if (frenchText == "Cible : écran principal") return "Target: primary display";
            if (frenchText == "Mode : Toutes sauf exclusions") return "Mode: All except excluded";
            if (frenchText == "Mode : Apps autorisées uniquement") return "Mode: Allowed apps only";
            if (frenchText == "Toujours centrer") return "Always center";
            if (frenchText == "Ne jamais centrer") return "Never center";
            if (frenchText == "Plein écran") return "Full screen";
            if (frenchText == "Maximisée") return "Maximized";
            if (frenchText == " (Plein écran)") return " (Full screen)";
            if (frenchText == " · Plein écran") return " · Full screen";
            if (frenchText == " · Maximisée") return " · Maximized";
            if (frenchText == "Mode : Toutes sauf exclusions") return "Mode: All except excluded";
        }

        if (IsEnglish)
        {
            if (frenchText.StartsWith("Règle basculée pour ", StringComparison.Ordinal) && frenchText.EndsWith(".", StringComparison.Ordinal))
                return "Rule toggled for " + frenchText["Règle basculée pour ".Length..^1] + ".";
            if (frenchText.StartsWith("Règle supprimée : ", StringComparison.Ordinal) && frenchText.EndsWith(".", StringComparison.Ordinal))
                return "Rule deleted: " + frenchText["Règle supprimée : ".Length..^1] + ".";
            if (frenchText.StartsWith("Règle ajoutée pour ", StringComparison.Ordinal) && frenchText.EndsWith(".", StringComparison.Ordinal))
                return "Rule added for " + frenchText["Règle ajoutée pour ".Length..^1] + ".";
            if (frenchText.StartsWith("Dossier des préférences : ", StringComparison.Ordinal))
                return "Preferences folder: " + frenchText["Dossier des préférences : ".Length..];
            if (frenchText.StartsWith("CENTRUM est à jour · Version ", StringComparison.Ordinal))
                return "CENTRUM is up to date · Version " + frenchText["CENTRUM est à jour · Version ".Length..];
            if (frenchText.StartsWith("Mise à jour ", StringComparison.Ordinal) && frenchText.EndsWith(" disponible.", StringComparison.Ordinal))
                return "Update " + frenchText["Mise à jour ".Length..^" disponible.".Length] + " available.";
            if (frenchText.StartsWith("Installation de la version ", StringComparison.Ordinal))
                return "Installing version " + frenchText["Installation de la version ".Length..].TrimEnd('…') + "…";
            if (frenchText.StartsWith("Impossible d’appliquer ce matériau de fenêtre : ", StringComparison.Ordinal))
                return "Unable to apply this window material: " + frenchText["Impossible d’appliquer ce matériau de fenêtre : ".Length..];
            if (frenchText.StartsWith("Impossible d’appliquer l’icône de CENTRUM : ", StringComparison.Ordinal))
                return "Unable to apply the CENTRUM icon: " + frenchText["Impossible d’appliquer l’icône de CENTRUM : ".Length..];
            if (frenchText.StartsWith("Mise à jour impossible : ", StringComparison.Ordinal))
                return "Update failed: " + frenchText["Mise à jour impossible : ".Length..];
            if (frenchText.StartsWith("Cette action supprimera les ", StringComparison.Ordinal) && frenchText.EndsWith(" règles personnalisées enregistrées.", StringComparison.Ordinal))
            {
                string count = frenchText["Cette action supprimera les ".Length..^" règles personnalisées enregistrées.".Length];
                return "This will delete " + count + " saved custom rules.";
            }
            if (frenchText.StartsWith("Profil enregistré : ", StringComparison.Ordinal))
                return "Saved profile: " + frenchText["Profil enregistré : ".Length..].Replace(" · appliqué aux prochaines fenêtres de ", " · applied to future ", StringComparison.Ordinal).Replace(" px", " px", StringComparison.Ordinal) + (frenchText.EndsWith(".", StringComparison.Ordinal) ? " windows." : string.Empty);
            if (frenchText.StartsWith("Règle ajoutée pour ", StringComparison.Ordinal))
                return "Rule added for " + frenchText["Règle ajoutée pour ".Length..].TrimEnd('.') + ".";
            if (frenchText.StartsWith("Tes préférences ont été archivées.\n\n", StringComparison.Ordinal))
                return "Your preferences have been backed up.\n\n" + frenchText["Tes préférences ont été archivées.\n\n".Length..];
            if (frenchText.StartsWith("CENTRUM n’a pas pu créer l’archive.\n\nDétail : ", StringComparison.Ordinal))
                return "CENTRUM could not create the archive.\n\nDetails: " + frenchText["CENTRUM n’a pas pu créer l’archive.\n\nDétail : ".Length..];
            if (frenchText.StartsWith("Impossible de modifier le démarrage automatique", StringComparison.Ordinal))
                return "Unable to change the Windows startup setting.";
            if (frenchText.StartsWith("Sélectionne au moins un modificateur", StringComparison.Ordinal))
                return frenchText.Replace("Sélectionne au moins un modificateur", "Select at least one modifier", StringComparison.Ordinal).Replace("Maj", "Shift", StringComparison.Ordinal);
        }

        return frenchText;
    }

    public static void Apply(FrameworkElement root)
    {
        ApplyElement(root);
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            if (VisualTreeHelper.GetChild(root, i) is FrameworkElement child)
                Apply(child);
        }
    }

    private static void ApplyElement(FrameworkElement element)
    {
        if (element is TextBlock textBlock)
            textBlock.Text = Get(textBlock.Text);

        if (element is TextBox textBox)
            textBox.PlaceholderText = Get(textBox.PlaceholderText);

        if (element is ToggleSwitch toggleSwitch)
        {
            toggleSwitch.OnContent = Get(toggleSwitch.OnContent?.ToString() ?? string.Empty);
            toggleSwitch.OffContent = Get(toggleSwitch.OffContent?.ToString() ?? string.Empty);
        }

        if (element is ContentControl contentControl && contentControl.Content is string content)
            contentControl.Content = Get(content);

        object? toolTip = ToolTipService.GetToolTip(element);
        if (toolTip is string toolTipText)
            ToolTipService.SetToolTip(element, Get(toolTipText));

        string automationName = AutomationProperties.GetName(element);
        if (!string.IsNullOrEmpty(automationName))
            AutomationProperties.SetName(element, Get(automationName));
    }

    public static void ApplyDialog(ContentDialog dialog)
    {
        dialog.Title = Get(dialog.Title?.ToString() ?? string.Empty);
        dialog.PrimaryButtonText = Get(dialog.PrimaryButtonText ?? string.Empty);
        dialog.SecondaryButtonText = Get(dialog.SecondaryButtonText ?? string.Empty);
        dialog.CloseButtonText = Get(dialog.CloseButtonText ?? string.Empty);
        if (dialog.Content is string content)
            dialog.Content = Get(content);
        else if (dialog.Content is FrameworkElement contentElement)
            Apply(contentElement);
        Apply(dialog);
    }

    private static Dictionary<string, string> BuildReverseEntries()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in Entries)
            if (!result.ContainsKey(pair.Value.English))
                result.Add(pair.Value.English, pair.Key);
        return result;
    }
}
