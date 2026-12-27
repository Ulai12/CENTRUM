# Avant d’utiliser CENTRUM

**CENTRUM est un produit de JULAI LABS.** © 2026 JULAI LABS. Tous droits réservés.

- Système pris en charge : Windows 10 version 2004 (build 19041) ou ultérieure, dont Windows 11.
- L’application est publiée avec son runtime .NET : aucune installation séparée de .NET 11 n’est nécessaire.
- Les raccourcis de CENTRUM sont disponibles depuis le menu Démarrer et le Bureau.
- Fermer la fenêtre principale peut réduire CENTRUM dans la zone de notification selon le réglage choisi.
- Les mises à jour sont vérifiées depuis les versions officielles publiées sur GitHub.

### Autorisations

CENTRUM fonctionne normalement avec les droits du compte Windows connecté. L’installation de CENTRUM se fait dans le profil Windows actuel. Certaines fonctions facultatives de CENTRUM Mods peuvent demander une autorisation administrateur au moment où tu les actives, afin d’installer leur service Windows dédié. N’accorde cette autorisation que si tu as choisi d’activer cette fonction.

CENTRUM n’a pas besoin d’un accès administrateur permanent pour centrer les fenêtres ordinaires.

### Préférences et sauvegarde

Les préférences et les journaux de CENTRUM sont enregistrés dans `%AppData%\Centrum`, dans le profil Windows de l’utilisateur. Ce dossier est indépendant du dossier d’installation Velopack : une désinstallation standard supprime les fichiers de l’application, mais laisse les données utilisateur dans leur emplacement séparé.

À la première ouverture de cette version, CENTRUM copie automatiquement les anciens fichiers `settings.json` et `appearance.txt` depuis l’ancien emplacement `%LocalAppData%\Centrum` vers le nouvel emplacement. Les fichiers d’origine ne sont pas supprimés pendant la migration.

Tu peux créer une archive ZIP de tes préférences depuis **Paramètres > Mises à jour & À propos > Sauvegarder**. L’archive est placée dans **Documents\CENTRUM Backups**.

### Désinstallation

La désinstallation standard est accessible depuis **Paramètres Windows > Applications > Applications installées**. Le programme de désinstallation Setup de CENTRUM exécute le nettoyage du service CENTRUM Mods avant de retirer l’application et peut demander une confirmation administrateur.

Les préférences restent dans `%AppData%\Centrum` après la désinstallation afin de permettre une réinstallation sans perdre la configuration. Si tu souhaites les supprimer définitivement, ferme CENTRUM après la désinstallation puis supprime ce dossier depuis ton profil Windows. Fais une sauvegarde ZIP avant toute suppression si tu veux pouvoir récupérer tes réglages.
