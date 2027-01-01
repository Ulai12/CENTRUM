# CENTRUM — Mémoire du projet

> Document de continuité destiné aux futures sessions de développement, corrections, améliorations et implémentations.
> Dernière mise à jour : 27 décembre 2026.
> Dépôt de référence : https://github.com/Ulai12/CENTRUM

## 1. Identité et objectif

CENTRUM est une application Windows native qui centre, redimensionne et positionne automatiquement des fenêtres d'applications sur les écrans disponibles. Le projet doit rester un utilitaire Windows léger, fiable, soigné et facile à configurer.

- Nom officiel : **CENTRUM**.
- Dépôt public : `Ulai12/CENTRUM`.
- Branche de travail obligatoire pour les modifications de code : `FRONTEND-iA` (vérifier la branche avant toute modification et avant chaque push).
- Ne pas modifier `main`, `Frontend-IA` ou une autre branche sans demande explicite.
- Langue de l'interface et des commentaires/documents destinés au projet : français, sauf nécessité technique.
- Priorités : fiabilité du positionnement, expérience Windows moderne, performances, accessibilité et stabilité des mises à jour.

## 2. Décisions techniques non négociables

- Langage : C#.
- Interface : WinUI 3 + XAML.
- Framework cible : **.NET 11** (`net11.0-windows10.0.19041.0`).
- SDK UI : Microsoft Windows App SDK 2.7.2 (version constatée dans `Centrum.csproj`).
- Architecture native : Win32 interop lorsque nécessaire pour manipuler les fenêtres et écrans.
- Ne pas rétrograder vers .NET 8.
- Ne pas remplacer WinUI 3 par WPF, WinForms ou une interface web sans demande explicite.
- Préserver l'identité visuelle et les fonctionnalités validées. Ne pas entreprendre une refonte esthétique non demandée.
- Les modifications de code doivent être ciblées, testées et documentées.

## 3. État vérifié du dépôt au 21/12/2026

- Branche par défaut : `main`.
- Dernier commit observé avant le lot de résilience : `623207d4b22032dd6d733bbd7025221babd6ca97` — « docs: record serialized window operation queue ». Le HEAD courant doit toujours être revérifié avant une intervention.
- Version projet dans `Centrum.csproj` : `1.0.10`.
- Badge de version visible dans l'interface : `0.010`.
- Le README indique la convention de versions publiques `0.001`, `0.002`, etc., mappées vers des versions de package SemVer croissantes (`1.0.1`, `1.0.2`, etc.).
- Les fichiers principaux observés : `App.xaml`, `App.xaml.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `WindowEngine.cs`, `MotionSystem.cs`, `Program.cs`, `Centrum.csproj`.
- Documentation existante : `docs/MOTION_SYSTEM.md`, `docs/REMOTE_CONFIGURATION.md`.
- CI de validation : `.github/workflows/build.yml`, publication : `.github/workflows/release.yml`.

## 4. Diagnostic du build signalé — résolution constatée

Une exécution GitHub Actions a échoué sur le commit `dd55af3bf4b691ec9f1d5d45f4ba5c90343343b2` (« Wire Window Motion preferences »).

Erreur principale :
- `MainWindow.xaml.cs` référençait `WindowEngine.WindowMotionEnabled` à plusieurs endroits.
- La propriété n'existait pas encore dans `WindowEngine`.
- Erreur C# : `CS1061: 'WindowEngine' does not contain a definition for 'WindowMotionEnabled'`.

Correction déjà présente sur le HEAD actuel :
- Le commit `a0f1975392aa337fa3e0eb80131cf8d0a1a6fdcf` ajoute `WindowMotionEnabled` dans `WindowEngine`, sa lecture/écriture dans les préférences, et le comportement de déplacement animé.
- Le workflow GitHub Actions run **#43** (ID `50699191582`), associé au commit `623207d4b22032dd6d733bbd7025221babd6ca97`, est terminé avec la conclusion **success**.
- Les étapes « Compiler et publier pour validation », « Vérifier la ressource PRI de CENTRUM » et « Conserver le build de validation » sont toutes marquées **success**.
- La ressource `Centrum.pri` a donc passé la vérification CI de ce run.

**Conclusion opérationnelle :** le build qui avait échoué a été corrigé dans un commit ultérieur et le build x64 actuel est validé par GitHub Actions. Ne pas réappliquer aveuglément un correctif à l'ancienne erreur. Toujours consulter le dernier run avant de modifier le code.

Liens de diagnostic :
- Commit de correction : https://github.com/Ulai12/CENTRUM/commit/a0f1975392aa337fa3e0eb80131cf8d0a1a6fdcf
- Run CI réussi : https://github.com/Ulai12/CENTRUM/actions/runs/50698345508
- Run CI en échec, historique : https://github.com/Ulai12/CENTRUM/actions/runs/50698342253

## 5. Fonctionnalités et comportements repérés

Selon le README et le code consultés :
- Centrage manuel de la dernière fenêtre compatible sur l'écran ciblé.
- Centrage de la fenêtre principale de CENTRUM.
- Centrage automatique configurable, initialement en pause.
- Règles par application.
- Profils/formats de taille et dimensions personnalisées.
- Gestion de plusieurs écrans et modes de sélection du moniteur.
- Possibilité d'ignorer les fenêtres plein écran et de restaurer les fenêtres maximisées selon les préférences.
- Raccourcis clavier globaux configurables.
- Zone de notification : fermer la fenêtre masque CENTRUM lorsque l'option correspondante est active ; le menu de la zone de notification permet de rouvrir ou quitter.
- Préférences locales sous `%LOCALAPPDATA%\Centrum`.
- Matériaux de fenêtre Mica, Mica Alt ou Acrylic.
- Option Dynamic Glass, distincte des matériaux Windows.
- Vérification des mises à jour publiques GitHub Releases et packages d'installation.

## 6. Design et expérience utilisateur

Direction souhaitée :
- Interface Windows moderne, native et premium, minimaliste et cohérente avec WinUI 3.
- Hiérarchie visuelle claire, cartes maîtrisées, navigation latérale, états lisibles.
- Éviter le rendu ancien, les composants décoratifs excessifs et les animations gratuites.
- Respecter les tailles de cibles tactiles et les comportements clavier/accessibilité de Windows.
- Le Dynamic Glass reste facultatif et ne doit pas être imposé.
- Respecter les préférences Windows relatives aux animations. Prévoir un comportement instantané ou réduit lorsque les animations système sont désactivées.
- Ne pas changer l'apparence générale sans demande ou validation explicite.

## 7. Architecture du mouvement

- `MotionSystem.cs` gère les micro-interactions WinUI/Composition (transitions de page et états de boutons).
- `WindowEngine.cs` gère le mouvement natif des fenêtres externes et la préférence `WindowMotionEnabled`.
- La préférence de mouvement des fenêtres est enregistrée dans les paramètres JSON locaux.
- La documentation de référence est `docs/MOTION_SYSTEM.md`.
- Le mouvement des fenêtres doit rester optionnel, court, fluide, précis et compatible avec les préférences d'accessibilité de Windows.

Point de vigilance à évaluer lors d'une prochaine revue : `SetWindowPosAnimated` réalise actuellement une interpolation temporelle avec une boucle synchrone et `Thread.Sleep`. Vérifier sur l'application réelle que cette méthode ne bloque pas excessivement le thread UI, ne provoque pas de saccades et gère correctement la fermeture/disparition de la fenêtre cible. Ne pas modifier sans reproduire et mesurer le comportement.

## 8. Historique et incidents connus

- Un ancien incident de lancement a été signalé après installation/mise à jour : CENTRUM ne s'ouvrait plus. Les rapports Windows Error Reporting mentionnaient notamment `Microsoft.UI.Xaml.dll` 3.3.0.0, exception `0xc000027b`, et un autre rapport `combase.dll` / `0x80004005`.
- L'utilisateur avait demandé de vérifier la présence de `Centrum.pri`. La CI actuelle vérifie explicitement cette ressource après publication.
- Une version précédente avait été jugée insatisfaisante visuellement. Toute évolution future doit préserver le design accepté et éviter les refontes non sollicitées.
- L'utilisateur a précédemment demandé de garder .NET 11, pas .NET 8.
- Les incidents historiques doivent être considérés comme des pistes de diagnostic, pas comme des bugs encore présents sans reproduction.

## 9. Règles de travail pour les prochaines sessions

1. Commencer par vérifier le dépôt, la branche, le HEAD et les derniers workflows GitHub Actions.
2. Lire cette mémoire, le README, `Centrum.csproj` et les fichiers concernés avant toute modification.
3. Confirmer que la branche cible est bien celle voulue. La branche par défaut actuelle est `main`; ne pas supposer que la branche de fonctionnalité est à jour.
4. Ne jamais rétrograder .NET 11 ni remplacer WinUI 3 sans autorisation explicite.
5. Avant de corriger, reproduire ou établir le diagnostic à partir des erreurs et des logs. Distinguer erreurs de compilation, XAML, publication, PRI, installation et démarrage.
6. Faire des modifications minimales et cohérentes. Mettre à jour les documents de conception si l'architecture change.
7. Après chaque lot : lancer/consulter le build x64, vérifier le résultat du contrôle `Centrum.pri`, puis tester le lancement et les fonctions touchées lorsque possible.
8. Ne jamais annoncer un build, une publication ou une installation réussie sans résultat observable.
9. Ne pas publier une release utilisateur simplement parce que le build CI réussit : vérifier les artefacts, la version, l'installateur et le fonctionnement.
10. Ajouter à cette mémoire les décisions durables, les versions, les commits importants, les régressions, les solutions vérifiées et les prochaines étapes. Ne pas y inscrire des hypothèses comme des faits.

## 10. Feuille de route — éléments à évaluer, pas encore validés

- [ ] Revue du mouvement des fenêtres : fluidité, thread UI, fenêtres détruites pendant l'animation et respect du mode animations réduites.
- [ ] Tests multi-écrans : DPI différents, écran principal secondaire, déconnexion/reconnexion d'un moniteur et zones de travail avec barre des tâches.
- [ ] Vérification de la persistance des préférences après redémarrage et mise à jour.
- [ ] Tests de démarrage, réduction dans la zone de notification, instance unique et raccourcis.
- [ ] Vérification de la cohérence entre version affichée, version du package et version des releases.
- [ ] Contrôle de la consommation mémoire et CPU sur un PC modeste.
- [ ] Tests d'accessibilité clavier, contraste, réduction des animations et mise à l'échelle.
- [ ] Vérification des installateurs et du mécanisme de mise à jour sur une installation propre et une mise à niveau.

Ces éléments ne doivent être marqués terminés qu'après vérification réelle.

## 11. Format de mise à jour de cette mémoire

Pour chaque intervention importante, ajouter :
- Date ;
- Objectif et problème constaté ;
- Branche et commit de départ ;
- Fichiers modifiés ;
- Cause racine (si bug) ;
- Solution appliquée ;
- Résultat du build et du test ;
- Commit final ;
- Risques ou tâches restantes.


## 12. Audit et correction du thread UI — 21/12/2026

- Commit de départ : `f1b93d92a71d3be0c4fed90dd3b89679992483bc`.
- Constat statique : `SetWindowPosAnimated` utilise une boucle temporisée de 220 ms avec `Thread.Sleep(15)`. Plusieurs points d'entrée de centrage manuel étaient appelés directement depuis le thread UI WinUI (bouton principal, formats, écran suivant/principal, raccourcis et commandes de la zone de notification). Le centrage au lancement de la fenêtre principale était également dispatché sur le thread UI.
- Risque : l'interface pouvait rester bloquée pendant l'animation, et potentiellement davantage lors de plusieurs opérations successives.
- Correction : ajout de `QueueWindowOperation(Action)` dans `MainWindow.xaml.cs`, qui exécute les opérations de placement via `Task.Run`. Les points d'entrée manuels, raccourcis, commandes de la zone de notification et centrage de la fenêtre principale passent désormais par cette file de travail. `SetStatus` et `OnWindowCentered` continuent de publier leurs changements UI via `DispatcherQueue`.
- Commit initial : `6c103ad6553e0394f56a5a2ccb25f63421a307c6` — « fix: keep animated window positioning off the UI thread ».
- Durcissement immédiat : commit `4bdd3ff1e2bd161fc168835acaf79e30fd99b438` ajoute un `SemaphoreSlim` pour sérialiser les commandes manuelles et le centrage de toutes les fenêtres, afin d'éviter que plusieurs animations utilisateur se chevauchent.
- CI déclenchée pour le premier correctif : run `50699139036`, état initial observé : `in_progress`. Le commit de sérialisation a également déclenché une nouvelle exécution à contrôler. Résultats à vérifier avant de déclarer le correctif validé.
- Limite : cette correction déporte l'exécution synchrone des opérations depuis l'interface, mais ne remplace pas l'animation par une API asynchrone native. Vérifier la concurrence si plusieurs commandes de centrage sont déclenchées rapidement et tester les fenêtres qui disparaissent pendant l'animation.
- Tests matériels non exécutés : pas de validation directe ici sur Windows, DPI mixtes, multi-écrans, performances ou fermeture réelle d'une fenêtre cible. Ces points restent ouverts dans la feuille de route.

---
Fin de la mémoire de référence CENTRUM.


## 13. Validation du lot de sérialisation et durcissement des erreurs — 21/12/2026

- HEAD contrôlé avant cette intervention : `623207d4b22032dd6d733bbd7025221babd6ca97` sur `main`.
- Build GitHub Actions du HEAD précédent : run **#43**, ID `50699191582`, état `completed`, conclusion `success` : https://github.com/Ulai12/CENTRUM/actions/runs/50699191582.
- Vérification du code : le déplacement animé est exécuté hors thread UI ; les opérations sont sérialisées par `SemaphoreSlim`. Le moteur vérifie encore la validité du HWND pendant l'animation et avant le placement final.
- Amélioration appliquée ensuite dans `MainWindow.xaml.cs` : ajout de gestion explicite des exceptions dans `QueueWindowOperation` et `CenterAllWindowsAsync`. Les erreurs sont envoyées à `Debug.WriteLine`, l'utilisateur reçoit un statut compréhensible et le sémaphore est libéré dans `finally`.
- Commit : `381d659630f1148f53a1f6578d9ef237e6101acd` — « fix: handle window positioning operation failures ».
- Statut CI du nouveau commit : à vérifier ; ne pas confondre avec le run #43 qui valide le commit précédent.
- Tests non réalisés dans cet environnement : lancement réel sur Windows, fermeture de la fenêtre cible pendant l'animation, multi-écrans/DPI mixtes, déconnexion d'écran, mesures CPU/mémoire et test complet de l'installateur.
- Prochaine étape : vérifier le build de ce commit, puis préparer une checklist de validation manuelle sur le ThinkPad ; ne pas publier une release sans contrôle des artefacts et de l'installation.


## 14. Build #44 réussi et accessibilité des animations — 21/12/2026

- Le commit `381d659630f1148f53a1f6578d9ef237e6101acd` a été validé par GitHub Actions : run **#44**, ID `50699536567`, `completed / success` : https://github.com/Ulai12/CENTRUM/actions/runs/50699536567.
- Deux corrections complémentaires ont été poussées sur `main` :
  - `8e1872951606d672e53d67c325190972c71202b0` — `fix: honor reduced motion when system settings are unavailable` (`WindowEngine.cs`).
  - `dd50611cb12b54b7369f0ca9e0adf16dbaa42409` — `fix: default to accessible motion behavior on settings errors` (`MotionSystem.cs`).
- Les deux chemins d'animation adoptent maintenant un comportement prudent : si la lecture de `UISettings.AnimationsEnabled` échoue, les animations sont désactivées plutôt que forcées. Cela évite d'ignorer potentiellement une préférence d'accessibilité système.
- Les deux commits d'accessibilité ont été validés par leurs workflows respectifs : run **#46**, ID `50700088720`, `completed / success` (commit `8e1872951606d672e53d67c325190972c71202b0`) et run **#47**, ID `50700091865`, `completed / success` (commit `dd50611cb12b54b7369f0ca9e0adf16dbaa42409`). Les deux étapes de compilation .NET 11 et de vérification de `Centrum.pri` sont réussies.
- Stratégie de langages confirmée pour le projet :
  - C# / .NET 11 : logique et cœur de l'application.
  - XAML / WinUI 3 : interface native.
  - C++/WinRT : uniquement pour les intégrations Windows natives que C# ne couvre pas proprement.
  - PowerShell : scripts d'automatisation et d'administration du projet.
  - Rust : optionnel, uniquement pour un composant isolé qui justifie réellement cette complexité.
- Ne pas ajouter des langages ou dépendances uniquement pour afficher une stack plus longue. Conserver l'application principale native et simple à déployer. La stratégie de localisation de l'interface (langues visibles par l'utilisateur) reste un chantier distinct à préciser.
- Aucun Python : ne pas l'ajouter à la stack, aux scripts, aux outils requis ni aux dépendances de développement de CENTRUM.
- Audit du code d'animation effectué : les transitions WinUI Composition et les animations de déplacement natif consultent toutes deux le réglage utilisateur et `UISettings.AnimationsEnabled`; en cas d'erreur de lecture système, elles retombent sans animation. Les animations de boutons sont attachées une seule fois par élément grâce au `HashSet<Button>`.
- Prochaine étape : poursuivre l'audit des scénarios de cycle de vie et de concurrence des fenêtres, puis préparer une checklist de tests Windows réels. Ne pas déclarer validés les tests matériels qui n'ont pas été exécutés.


## 15. Protection des opérations en attente lors de la fermeture — 21/12/2026

- Commit `b736b5d23e9bb640a619880aaab0ad1afc19882b` — `fix: prevent queued window operations after shutdown`.
- Ajout d'un indicateur de fermeture thread-safe dans `MainWindow`.
- Les opérations de centrage simples et « Tout centrer » vérifient l'état de fermeture avant d'être mises en file et après acquisition du sémaphore. Une opération encore en attente ne démarre donc pas après la fermeture de la fenêtre principale.
- Le sémaphore n'est volontairement pas détruit pendant que des tâches peuvent encore l'attendre ou le libérer.
- Limite : une opération synchrone déjà commencée peut terminer son traitement courant avant la fin de la fermeture. L'annulation au milieu d'une animation n'est pas encore implémentée.
- Validation CI à effectuer pour ce commit. Les tests réels de fermeture pendant une animation et de fermeture avec plusieurs demandes en attente restent à exécuter sur Windows.

## 16. Arrêt des déplacements animés pendant la fermeture — 21/12/2026

- Commit de code : `bc5780c082ab554535406e0dec04abfef8b26b54` — `fix: stop window motion when Centrum shuts down`.
- Le moteur de fenêtres vérifie désormais son état `_disposed` avant et pendant le centrage, entre les fenêtres de l'opération « Tout centrer », à chaque image de l'animation et avant le placement final.
- Lorsque `WindowEngine.Dispose()` est appelé pendant une animation, la boucle interrompt le déplacement au lieu de continuer jusqu'à la fin des 220 ms.
- Le centrage de plusieurs fenêtres s'arrête également entre deux fenêtres si la fermeture commence.
- Cette protection complète le garde-fou de file d'attente du commit `b736b5d23e9bb640a619880aaab0ad1afc19882b`.
- Limite : une instruction Win32 déjà engagée au moment exact de la fermeture ne peut pas être annulée rétroactivement. Les tests de fermeture réelle sur Windows restent à effectuer.
- Build GitHub Actions du commit : à contrôler avant de considérer ce correctif comme validé.

## 17. Correction de compilation — 21/12/2026

- Le Build #52 (run `50700930495`) a échoué pendant la compilation C# avec deux erreurs `CS0120` dans `WindowEngine.cs`.
- Cause : `MoveToMonitorCenter` était encore déclarée `static`, alors que le correctif d'arrêt lui faisait consulter `_disposed` et appeler la méthode d'instance `SetWindowPosAnimated`.
- Correction poussée : commit `e7756a4d9be5989fb8bf9baeff1dcfe09fc45b83` — `fix: align monitor positioning with engine shutdown state`. `MoveToMonitorCenter` est maintenant une méthode d'instance, cohérente avec l'état de vie de `WindowEngine`.
- L'erreur XAML `WMC9999` a été signalée après les erreurs C# et peut être une conséquence de la compilation interrompue ; elle doit être réévaluée après le prochain build.
- Validation CI du commit correctif : en attente.


## 15. Centre de mises à jour et expérience d’installation — 21/12/2026

- La PR #2 (« CENTRUM 0.011 — intégrer la navigation à la barre de titre ») a été fusionnée sur `main` par l’utilisateur ; commit de merge observé : `135d6113c38ea11a48dc42c2b6b8bd73dc4fe17d`. Ne pas réécrire cette PR ni modifier `main` directement.
- Nouveau lot isolé sur la branche `feature/update-center-installer-experience`, créée depuis ce commit de `main`.
- Nouveau composant `UpdateCenterDialog.xaml` / `.xaml.cs` :
  - affiche la version installée et la version cible ;
  - demande une confirmation avant le téléchargement ;
  - utilise le callback de progression de `Velopack.UpdateManager.DownloadUpdatesAsync` pour une barre de progression réelle (0–100 %) ;
  - indique la préparation, l’échec et la réussite du téléchargement ;
  - demande un second clic explicite avant de fermer et relancer l’application pour appliquer la mise à jour.
- `MainWindow.xaml.cs` relie le contrôle existant « Rechercher des mises à jour » à ce composant. La vérification reste basée sur les releases GitHub publiques de CENTRUM. Une version portable/de développement n’est pas présentée comme auto-mise à jour.
- Ressources de marque ajoutées sous `Assets/Brand` : wordmark, symbole, pictogrammes update/uninstall et README d’utilisation.
- Textes MSI revus : accueil, informations, fin d’installation. Ils expliquent les modes « utilisateur actuel » et « tous les utilisateurs », ainsi que la demande UAC uniquement pour l’installation à portée ordinateur.
- Le workflow Velopack existant génère déjà Setup.exe et MSI, utilise `--instLocation Either`, `--instWelcome`, `--instReadme`, `--instConclusion`, l’icône ICO, le splash PNG et la bannière BMP. Les ressources de production existantes sont conservées.
- Limite importante du packaging : le Setup.exe Velopack est un installateur « one-click » ; les pages et le choix de portée sont disponibles dans le MSI. Le flux actuel ne permet pas d’ajouter librement un questionnaire personnalisé au Setup.exe ni une boîte de dialogue personnalisée dans le désinstalleur MSI. L’UAC et les confirmations de désinstallation restent gérés par Windows Installer. Ne pas promettre une question personnalisée de conservation/suppression des données tant qu’un système d’installation dédié n’est pas conçu.
- Audit confirmé : WindowEngine.cs stockait auparavant les préférences dans `%LocalAppData%\Centrum`, qui est aussi le dossier racine du package Velopack (`packId=Centrum`). La désinstallation Velopack supprime ce dossier racine ; l'ancien conseil de simple sauvegarde était donc insuffisant.
- Correctif sur la branche : les préférences et les journaux démarrent maintenant dans `%AppData%\Centrum`, séparé du dossier d'installation et conservé après désinstallation standard.
- Migration au premier lancement : copie `settings.json` et `appearance.txt` de l'ancien emplacement `%LocalAppData%\Centrum` vers `%AppData%\Centrum` seulement si la destination n'existe pas. Les sources ne sont pas effacées.
- Ajout d'une commande **Sauvegarder** dans Paramètres > Mises à jour & À propos : archive ZIP du dossier de préférences dans `Documents\CENTRUM Backups`.
- Limite : Velopack ne permet pas d'afficher une boîte de dialogue personnalisée de conservation/suppression depuis son hook de désinstallation (hook sans UI). La conservation est donc le comportement par défaut ; l'utilisateur peut supprimer manuellement `%AppData%\Centrum` après fermeture/désinstallation. Un désinstalleur complètement personnalisé nécessiterait un bootstrapper distinct.
- Tests réels de migration et de désinstallation à effectuer sur Windows : vérifier migration depuis un dossier local existant, mise à jour in-place, désinstallation standard puis réinstallation, et restauration depuis une archive.
- État de validation : build CI de ce nouveau lot à lancer via PR vers `main`. Aucun résultat de compilation ni test réel de mise à jour/installation/désinstallation n’est encore confirmé.


## 18. Correctifs de stabilité et d’interface — CENTRUM 0.013 — 21/12/2026

- Branche de travail : `fix/0.013-window-lifecycle-ui`, créée depuis `main`. PR brouillon #5 : https://github.com/Ulai12/CENTRUM/pull/5. Ne pas fusionner ni publier avant validation.
- Version du projet préparée : `1.0.13` (version publique prévue : `0.013`). Stack inchangée : WinUI 3 + .NET 11.
- Décision utilisateur : **Dynamic Glass est abandonné**. Ne pas le réintroduire dans l’interface, les paramètres ou le code. Les matériaux conservés sont Mica, Mica Alt et Acrylic, sélectionnables et persistés via `BackdropIndex`.
- Interface : barre de titre native personnalisée sur toute la largeur, NavigationView en dessous, contenu dans la zone principale. Suppression du décalage artificiel de 48 px dans PageHost ; arrière-plan du contenu lié à `PageBackgroundBrush` pour éviter le flash de surface claire et respecter le thème.
- Thème : appliquer explicitement le thème choisi à Root, NavigationView, PageHost et AppTitleBar ; réappliquer le backdrop lors d’un changement de thème.
- Démarrage : le centrage de la fenêtre principale attend le chargement du Root et la première mise en page, puis est exécuté hors du thread UI avec un court délai avant lecture du rectangle HWND. Réessayer après les changements de taille si la première mesure n’est pas disponible.
- Zone de notification : utiliser un état explicite `_isHiddenToTray`, centraliser le masquage et restaurer la fenêtre avec `SW_RESTORE` avant activation. Une restauration demandée par une seconde instance marque le lancement comme déjà traité afin d’éviter qu’un démarrage réduit tardif ne remasque la fenêtre.
- Validation : PR #5 déclenche les workflows Windows/.NET 11 et contrôle de `Centrum.pri`. Les runs observés pendant la préparation sont en cours ; consulter le dernier run associé au HEAD actuel avant toute conclusion. Les tests visuels, multi-écrans/DPI, démarrage normal/réduit, restauration depuis la zone de notification et comportement réel du backdrop doivent être exécutés sur Windows avant fusion/publication.
- Ne pas modifier `main` directement et ne pas publier de release automatiquement. Aucun test matériel n’est réputé réussi sur la seule base d’un build CI.


## 19. Centrage initial et Windows Motion — 21/12/2026

- Demande utilisateur : CENTRUM doit être centrée dès sa première apparition, sans s'afficher d'abord à une position puis se déplacer ; améliorer les animations Windows Motion ; la réduction doit suivre la trajectoire native vers l'icône de l'application ; effectuer un audit complémentaire des bugs.
- Correctif sur `fix/0.013-window-lifecycle-ui` : le centrage principal est maintenant calculé et appliqué dans le constructeur, après le redimensionnement initial et avant `Window.Activate()`. L'ancien mécanisme différé qui attendait `Root.Loaded`, ajoutait 120 ms puis déplaçait la fenêtre est supprimé.
- Le centrage de démarrage est instantané et invisible ; il ne doit pas être confondu avec les animations Window Motion utilisées pour les fenêtres externes.
- Si l'option « démarrer dans la zone de notification » est activée, le centrage initial est ignoré.
- Réduction vers la barre des tâches : `HideToTray()` utilise désormais `SW_MINIMIZE` pour laisser Windows jouer son animation système vers le bouton CENTRUM, puis masque la fenêtre après 320 ms. Une restauration arrête le minuteur avant `SW_RESTORE`. Il s'agit de la trajectoire native vers le bouton de la barre des tâches, pas d'une animation personnalisée vers l'icône de débordement de la zone de notification.
- MotionSystem : transition de page affinée avec une combinaison discrète d'opacité, d'un léger décalage et d'une mise à l'échelle, avec retour à l'état neutre lorsque les animations sont désactivées ou que Windows demande de réduire les animations.
- Audit statique initial : la CI vérifie la compilation et la ressource PRI, mais ne valide pas le comportement visuel réel. Les scénarios à tester sur Windows incluent démarrage normal centré, démarrage réduit, réduction via fermeture, restauration depuis l'icône de notification, restauration pendant les 320 ms de transition, multi-écrans/DPI, et respect de l'option système « animations désactivées ».
- Points de vigilance restant à auditer : la vérification automatique des mises à jour est lancée après l'activation de la fenêtre ; le rafraîchissement de l'aperçu et l'initialisation du moteur ajoutent du travail au démarrage ; la fenêtre peut encore apparaître brièvement avant d'être réduite lorsque « démarrer dans la zone de notification » est activé. Ne pas déclarer ces scénarios corrigés sans test réel.
- Validation : le run GitHub Actions `50800452278` correspond aux premiers correctifs de centrage et de réduction ; son statut doit être vérifié après les commits suivants. Aucun test d'exécution WinUI sur le PC cible n'a été effectué dans cet environnement.
- Ne pas fusionner PR #5 ni publier `0.013` sans autorisation explicite et validation Windows réelle.


- Audit complémentaire du thread d'événements : l'ancienne implémentation de `InvokeOnEventThread` disposait son `ManualResetEventSlim` après un timeout de 2 secondes alors que l'action pouvait encore être en attente ; son `finally` pouvait ensuite appeler `Set()` sur un objet déjà disposé. Correctif poussé : remplacement par `TaskCompletionSource<T>`, qui reste sûr si l'action se termine après le délai. Les exceptions de l'action sont désormais capturées et signalées sans faire tomber la boucle de messages.
- Le délai de 2 secondes reste une limite de réponse : si le thread Windows ne répond pas à temps, l'appelant reçoit la valeur par défaut ; le diagnostic d'un démarrage très lent du thread reste à surveiller.


- Audit démarrage complémentaire : le rafraîchissement de la vue d'ensemble était lancé dans le constructeur, puis à nouveau dans l'événement `Activated`. En mode « démarrer dans la zone de notification », il pouvait donc faire du travail UI inutile juste avant le masquage ; les activations ultérieures pouvaient également déclencher des rafraîchissements en double.
- Correctif poussé : le premier rafraîchissement et son minuteur sont maintenant démarrés seulement après la première activation visible. Le démarrage réduit ignore ce travail ; `RestoreFromTray()` conserve son rafraîchissement immédiat lors de la restauration. Le traitement de première activation ne se répète plus lors des activations suivantes.
- À vérifier sur Windows : première ouverture normale, démarrage réduit sans flash, puis restauration depuis l'icône de notification avec actualisation des données.


- Audit adaptativité : la taille initiale était fixée à 1060 × 760 px sans tenir compte de la zone de travail du moniteur. Sur un écran de faible résolution ou avec une zone utile réduite, CENTRUM pouvait donc être partiellement hors écran malgré son centrage.
- Correctif poussé : `InitializeWindowSize()` interroge maintenant `DisplayArea.WorkArea` et adapte la taille initiale en conservant le format standard lorsque l'espace le permet ; un fallback conserve le dimensionnement antérieur si les métriques d'écran ne sont pas accessibles.
- Référence API : Microsoft Learn, `DisplayArea.GetFromWindowId` et `WorkArea`. À vérifier sur Windows avec écran 1366×768, résolution plus faible, et plusieurs écrans avec DPI différents.

## 20. Réduction native fenêtre par fenêtre — 21/12/2026

- Demande utilisateur confirmée : chaque fenêtre détectée doit pouvoir être réduite individuellement avec le comportement natif Windows, vers son propre bouton de barre des tâches (équivalent fonctionnel recherché au Genie effect de macOS). Ne pas réduire toutes les fenêtres d'un processus ensemble.
- Implémentation sur `fix/0.013-window-lifecycle-ui` : ajout de `WindowEngine.MinimizeWindow(nint hwnd)`. La méthode valide le HWND, remonte à la fenêtre racine, évite une double réduction si la fenêtre est déjà iconic, puis appelle `ShowWindow(hwnd, SW_MINIMIZE)`. Le Shell Windows reste responsable de l'animation et de l'association au bouton de barre des tâches de cette fenêtre.
- Interface : ajout d'un bouton de réduction par ligne dans « Fenêtres ouvertes », ainsi que d'une action « Réduire » dans le panneau de la fenêtre sélectionnée. Les actions sont par HWND, pas par nom de processus.
- Limite technique explicitée : les API publiques Win32 ne permettent pas de forcer une animation macOS Genie personnalisée vers un bouton de barre des tâches arbitraire pour toutes les applications. L'implémentation utilise donc l'animation native Windows afin de respecter la destination réelle du Shell et les regroupements de boutons.
- Build CI déclenché sur le commit `c42e7bf924c44f31b7300b3671517546a763b7ab` : run PR `50802141773`, en cours au moment de la note. Confirmer compilation et ressource PRI avant de considérer le correctif compilé.
- Tests Windows requis : réduire/restaurer deux fenêtres du même processus, deux fenêtres d'applications différentes, fenêtre maximisée, fenêtre déjà réduite, fenêtres sur plusieurs moniteurs, barre des tâches avec regroupement activé/désactivé. Vérifier que le clic sur la ligne A ne réduit jamais la fenêtre B.
- Ne pas fusionner PR #5 ni publier 0.013 sans validation CI et tests réels sur Windows.


## 21. Préparation de CENTRUM 0.014 — 24/12/2026

- Branche de travail : `FRONTEND-iA`. Ne pas fusionner la PR #6 ni modifier `main`.
- Version publique préparée : `0.014`; version package/projet : `1.0.14`; manifeste : `1.0.14.0`. Framework conservé : .NET 11, WinUI 3, x64.
- Demande : corriger les textes qui se chevauchent ou deviennent illisibles dans les différentes pages.
- Correctifs de mise en page préparés : seuils responsives plus prudents ; déplacement vertical des contrôles de paramètres lorsque la largeur disponible est réduite ; adaptation des commandes du panneau de fenêtre sélectionnée et des dimensions personnalisées ; actions de raccourcis empilées sur les vues étroites au lieu de rester sur une ligne trop serrée ; actions « À propos » reflow ; troncature contrôlée des métadonnées longues dans les listes ; 32 libellés et titres statiques longs reçoivent maintenant un retour à la ligne explicite.
- Les changements restent une adaptation de la disposition existante, sans refonte visuelle ni réintroduction de Dynamic Glass.
- Build de référence antérieur : run #101, ID `51618711272`, commit `e8e3ca336921948561d34c27acbedfeee0be829d`, terminé avec succès. Le build du lot 0.014 doit être vérifié après les commits.
- Tests visuels réels non disponibles dans l'environnement de modification : vérifier sur Windows les pages Vue d'ensemble, Règles, Raccourcis, Paramètres et Crédits à largeurs 320/480/680/900/1280 px, avec mise à l'échelle 100/125/150 %, thèmes clair/sombre et contraste élevé. Ne pas déclarer l'absence de chevauchement confirmée avant ces essais.
- La release publique 0.014 n'est pas publiée par cette préparation ; attendre la CI et les tests Windows réels, puis déclencher explicitement le workflow de release avec `0.014` si l'utilisateur le demande.


## 22. Préparation publication 0.014 et contrôle des icônes — 24/12/2026

- L'utilisateur a explicitement demandé de préparer puis publier la version publique 0.014. Cela autorise la publication une fois les vérifications et corrections terminées ; cela n'autorise pas la fusion de la PR #6 ni la modification de `main`.
- Source de continuité : toujours lire et maintenir `CENTRUM_MEMORY.md` sur `FRONTEND-iA` avant les tâches importantes. Ce fichier reste la référence des décisions et des points non validés ; le README est la documentation publique, pas son remplacement.
- Le README a été révisé pour mieux expliquer les fonctions, la compatibilité, les packages réellement produits (Setup.exe, MSI et archive ZIP portable), les mises à jour, la sauvegarde/migration des préférences, le build .NET 11 x64, le versioning et les limites techniques. L'archive ZIP portable est également générée par le workflow de release actuel ; vérifier les assets du run si le packaging évolue.
- Le build de validation #107, run ID `51622363866`, correspond au HEAD `10959d66ebc0f8003fdc2b98fd15355b8a7fbfc5` sur `FRONTEND-iA` et a réussi : compilation/publication de validation, vérification PRI et upload d'artefact. Cela ne valide pas l'affichage réel des pages sur Windows.
- Contrôle des icônes demandé par l'utilisateur : sources repérées dans `MainWindow.xaml` (FontIcon glyphes MDL2/Segoe) et `MainWindow.xaml.cs` (icône de fenêtre depuis `Assets/Centrum.ico`, icône de notification extraite de l'exécutable). Les assets de marque sont dans `Assets/Brand`. Les glyphes visibles doivent être revus sémantiquement et visuellement ; ne pas remplacer à l'aveugle les glyphes ni déclarer la correction faite sans capture/runtime Windows. Demander une capture des icônes qui semblent fausses si le problème exact n'est pas identifiable.
- Workflow de release : `.github/workflows/release.yml` accepte un lancement manuel avec `display_version=0.014`, génère le package `1.0.14`, tag `v1.0.14`, Setup.exe, MSI et archive ZIP portable. Le workflow cible `FRONTEND-iA`. L'intégration GitHub disponible ici expose la lecture du workflow et des runs, mais pas d'action d'écriture permettant de déclencher `workflow_dispatch` ni de créer une release. Ne jamais prétendre que la release a été publiée sans confirmation GitHub.
- Tests Windows encore requis : vérifier les icônes de navigation, les boutons d'action, la barre de titre, la fenêtre et la zone de notification ; tester les pages et le responsive aux largeurs/DPI notés en section 21, thèmes clair/sombre/contraste élevé, puis installation et mise à jour. Si une icône incorrecte est confirmée, corriger sur `FRONTEND-iA`, reconstruire, et seulement ensuite publier.
- État : 0.014 préparée, build CI réussi, README révisé ; release publique non confirmée ; validation visuelle et clarification des icônes toujours ouvertes.


## 23. CENTRUM Mods — fondation initiale — 25/12/2026

- Demande utilisateur : créer une page « Mods » inspirée de Windhawk, avec informations détaillées de provenance et une fenêtre indépendante par mod.
- Décisions validées : service Windows complet ; fenêtres indépendantes ; périmètre de livraison = fondation.
- Dépôt de départ vérifié : branche par défaut `main`, HEAD `25486b5d4be575e685917db8ac476159bf20923d` (refonte des ressources de thème et de la disposition). Build du HEAD : GitHub Actions run `51719071864`, terminé avec succès.
- Branche de travail créée : `feature/centrum-mods-foundation`, basée sur ce HEAD. Ne pas fusionner dans `main` sans instruction explicite.
- Framework conservé : `.NET 11`, cible `net11.0-windows10.0.19041.0`, WinUI 3 et Windows App SDK 2.7.2.
- Interface : ajout d'une entrée de navigation « Mods », d'un catalogue initial et d'une fenêtre de détails indépendante présentant auteur, version, dépôt, release, licence, distribution, modèle d'exécution, compatibilité, permissions, capacités, notes techniques et niveau de vérification.
- Premier mod référencé : `krlvm/DragDropNormalizer`, version upstream 1.0, release connue du 08/06/2022, licence GPL-3.0, modèle `StartupTask`. L'outil applique une modification en mémoire à l'overlay DragDrop puis se termine ; il ne doit pas être maintenu artificiellement comme processus résident.
- Le binaire upstream n'est pas embarqué. Le code source et les métadonnées ont été consultés, mais aucun audit indépendant du binaire ni test de compatibilité matériel par CENTRUM n'est revendiqué. L'élévation est requise par le script upstream pour configurer l'auto-démarrage, pas annoncée pour l'exécution de l'outil.
- Fondation de service : ajout des projets séparés `ModService/Centrum.ModService.csproj` et `ModAgent/Centrum.ModAgent.csproj`, tous deux ciblés .NET 11 Windows x64. Le service utilise le Service Control Manager natif, s'installe sous le compte LocalService dans ProgramData avec confirmation UAC, expose le canal nommé `CENTRUM.ModService.v1` avec ACL dédiée, répond aux demandes d'état et suit les heartbeats de l'agent. L'agent se connecte depuis la session utilisateur. L'application peut lancer l'agent depuis son dossier de package.
- Le service et l'agent sont compilés séparément dans le workflow de validation ; l'artefact de CI est configuré pour conserver les trois sorties.
- Fichiers ajoutés : `Mods/ModManifest.cs`, `Mods/ModCatalog.cs`, `Mods/ModServiceProtocol.cs`, `Mods/ModServiceClient.cs`, `Mods/Catalog/drag-drop-normalizer.json`, `ModDetailsWindow.cs`, projets et sources `ModService/` et `ModAgent/`, `docs/MODS_ARCHITECTURE.md`.
- Fichiers modifiés : `MainWindow.xaml`, `MainWindow.xaml.cs`, `Centrum.csproj`, `.github/workflows/build.yml`, `README.md`.
- Limites explicites de cette fondation : l'installation du service avec confirmation UAC et le démarrage de l'agent sont implémentés ; la désinstallation du service, le lancement/arrêt des mods, le téléchargement et la vérification SHA-256/signature des packages, le catalogue distant, les journaux détaillés et la page d'activité restent à faire. L'état de service reste « non détecté » tant que le service n'est pas installé et démarré.
- Validation requise : compilation .NET 11 de l'application, du service et de l'agent via GitHub Actions ; puis tests Windows réels de l'installation/arrêt du service, ACL IPC depuis une session utilisateur standard, reconnexion de l'agent, multi-session et ouverture/fermeture de la fenêtre de détails.
- Aucune version publique ni release n'a été préparée ou publiée dans ce lot. Aucun merge vers `main` n'est autorisé par cette tâche.


### Correctif CI après première PR — 25/12/2026

- Échec du workflow PR #7 sur le commit `bbf95ca711cb4c4315470b67cabb44c3a2898a89`.
- Cause confirmée dans les logs : `ModDetailsWindow.cs` ne résolvait pas `ColorHelper`, `Colors` et `Win32Interop` (CS0103). Le XAML compiler signalait ensuite WMC9999.
- Correctif commité : `b74cba780ef3b77689ac0029a2149fc3ba62a1e9`, ajout de `using Microsoft.UI;` dans `ModDetailsWindow.cs`, conforme aux imports de la fenêtre principale.
- Le nouveau build doit confirmer la correction ; aucune réussite CI ne doit être annoncée avant la fin du workflow.


### Validation CI et audit statique de la fondation Mods — 25/12/2026

- Branche vérifiée : `feature/centrum-mods-foundation`.
- HEAD vérifié : `c7da6a36fb41794616b4c015ef73fe30dade6b4a`.
- PR #7 : ouverte, brouillon, base `main`, non fusionnée : https://github.com/Ulai12/CENTRUM/pull/7.
- Le run GitHub Actions `51725621919`, associé exactement au HEAD `c7da6a36fb41794616b4c015ef73fe30dade6b4a`, est terminé avec `completed / success` : https://github.com/Ulai12/CENTRUM/actions/runs/51725621919.
- Le run précédent `51725596824`, associé au commit de correction `b74cba780ef3b77689ac0029a2149fc3ba62a1e9`, est également terminé avec succès : https://github.com/Ulai12/CENTRUM/actions/runs/51725596824.
- Étapes confirmées réussies sur le HEAD : compilation/publication WinUI 3 x64, compilation du service Windows Mods, compilation de l'agent de session, vérification de la ressource PRI et conservation de l'artefact de validation.
- Audit statique complémentaire : le serveur IPC accepte actuellement les PID et SessionID déclarés dans le JSON sans les recouper avec l'identité réelle du processus client du canal nommé. L'agent vérifie les processus existants par nom de processus sans filtrer la session Windows, ce qui peut empêcher le lancement d'un agent distinct dans une autre session. Le serveur crée également des tâches de traitement client sans limite explicite de concurrence et ne borne pas la longueur des lignes JSON reçues.
- Ces observations sont des risques à traiter avant d'ajouter des commandes de gestion de mods ; elles ne constituent pas la preuve d'une exploitation ni d'un défaut observé en exécution.
- Le script d'installation copie le service dans ProgramData et ajoute des droits RX à LocalService, mais l'intégrité du binaire copié n'est pas vérifiée et la désinstallation/récupération après mise à jour ne sont pas implémentées. Vérifier explicitement les ACL effectives du dossier sur Windows avant de considérer le service prêt pour un déploiement général.
- Prochaine étape technique recommandée : durcir le canal IPC (identité client issue du handle, PID/session validés, limites de taille et de concurrence, délais d'inactivité), corriger l'unicité de l'agent par session, puis ajouter la désinstallation et la vérification d'intégrité du service. Les tests Windows réels restent obligatoires pour valider ces comportements.
- Aucune fusion vers `main`, aucun package utilisateur et aucune release n'ont été effectués.


### Durcissement IPC et gestion multi-session — 25/12/2026

- CI précédente vérifiée : run `51726236520`, commit `e91374677c3d028d6b2d5b414206d60bad95b0e4`, terminé `success`.
- Correctifs préparés sur `feature/centrum-mods-foundation` : le service récupère désormais le PID réel du client avec `GetNamedPipeClientProcessId`, puis sa session Windows avec `ProcessIdToSessionId`. Les champs PID/session du JSON doivent correspondre à ces valeurs avant d'accepter une requête.
- Le protocole serveur reste limité aux opérations `status`, `agent.heartbeat` et `agent.bye`. Aucun lancement arbitraire de processus n'est exposé.
- Ajout d'une lecture IPC bornée à 4096 caractères, d'une limite de 8 clients simultanés et d'un état de heartbeat contenant la session réelle du client.
- À valider : comportement du canal nommé sous LocalService sur Windows, résolution des API Win32 à la compilation .NET 11, fermeture des clients sur message invalide/trop long et charge simultanée.
- Gestion agent : le lancement doit maintenant considérer uniquement les instances appartenant à la session Windows courante, afin que des sessions distinctes ne se bloquent pas mutuellement.
- Ces changements restent soumis à la CI et aux tests Windows réels ; aucune affirmation de sécurité complète ou de validation runtime n'est faite.


### Implémentation du premier durcissement IPC — 25/12/2026

- Modifications sur `feature/centrum-mods-foundation` :
  - `ModService/Program.cs` : identité client vérifiée via PID du handle de canal nommé et session Windows effective ; comparaison obligatoire avec les champs du message.
  - Protocole serveur limité à `status`, `agent.heartbeat` et `agent.bye`.
  - Messages bornés à 4096 caractères, maximum de huit clients simultanés et délai d'inactivité de 15 secondes.
  - Identifiants de processus natifs conservés en `uint` pour correspondre aux API Win32.
  - `Mods/ModAgentLauncher.cs` : détection d'une instance de l'agent limitée à la session Windows courante ; les autres sessions ne bloquent plus le lancement.
- Commits de cette passe : `32df392`, `d377996`, `89dc3d1`, `83109d8`, `543e013`, `4234e90` (les commits documentation précédents sont également dans l'historique de la branche).
- Dernier build CI confirmé avant cette passe : run `51726236520`, HEAD `e91374677c3d028d6b2d5b414206d60bad95b0e4`, succès. Les runs déclenchés par les commits de durcissement doivent être vérifiés sur le HEAD final avant de considérer cette passe compilée.
- Aucun test Windows d'installation, de multi-session, de délai d'inactivité ou de charge IPC n'a été exécuté ici. La compilation CI ne vaut pas validation runtime.
- PR #7 reste brouillon et non fusionnée ; ne pas fusionner dans `main` ni publier une release sans demande explicite.

### Désinstallation du service et vérification d'intégrité — 25/12/2026

- CI du HEAD de départ `8d0895d195e7268e6ef45147cb8711acb72d7248` : run `51726798163`, terminé `success`. Les étapes de publication WinUI 3 x64, compilation du service, compilation de l'agent et vérification de `Centrum.pri` ont réussi.
- Modifications sur `feature/centrum-mods-foundation` :
  - `Mods/ModServiceInstaller.cs` : avant remplacement, vérification que le service `CentrumModService` pointe vers le binaire CENTRUM attendu et utilise le nom d'affichage et le compte LocalService attendus ; arrêt du service avant copie ; comparaison SHA-256 de chaque fichier copié avec son fichier source ; marqueur de propriété `.centrum-owner`.
  - `Mods/ModServiceInstaller.cs` : ajout de `UninstallBeforeApplicationRemoval()`. Le nettoyage Velopack vérifie l'identité du service avant toute suppression, l'arrête, attend son retrait du Service Control Manager, arrête uniquement les agents dont le chemin exécutable correspond à l'installation actuelle, puis retire le dossier de service dans ProgramData et ses parents s'ils sont vides.
  - `Program.cs` : branchement de `OnBeforeUninstallFastCallback` avant le démarrage WinUI. Les refus UAC, erreurs et délais dépassés sont journalisés dans `%TEMP%\\CENTRUM-Mods-Uninstall.log`.
  - `docs/MODS_ARCHITECTURE.md` : documentation du cycle de vie et des limites.
- Le service homonyme d'une autre application n'est pas reconfiguré ou supprimé si son chemin, son nom d'affichage ou son compte ne correspondent pas aux critères CENTRUM.
- **Limite majeure non résolue :** la documentation Velopack indique que la désinstallation d'un MSI passe par `msiexec` et ne déclenche pas le hook Velopack. Le workflow produit encore un MSI. La suppression automatique du service depuis le parcours MSI n'est donc pas couverte ; ajouter une action personnalisée MSI ou retirer temporairement le MSI avant de déclarer la désinstallation complète.
- Un refus UAC ou un service qui ne s'arrête pas peut laisser le service installé ; le hook Velopack ne peut pas annuler l'opération de désinstallation. Vérifier le journal temporaire en cas d'échec.
- Commits de cette passe : `ba64c5634d1bc657e025395fe451437fa39bc3e4`, `aabdfce7a42ecd55438e32d11aa57db356952f2d`, `8298329cd58396201696eadedc98de2b23d7f561`, `bf669fed047e664bfadc613a405149c1b50f576c`, `8de406adac3766789fa4375089a3b8f1ef600ac6`, `da6f65a0cd021a2da62d87e278116452ee76504b`.
- À faire avant validation : contrôler le diff complet, corriger les éventuels défauts de script PowerShell, lancer la CI sur le HEAD final, puis tester Setup/MSI sur Windows réel (service actif, arrêté, UAC refusé, service homonyme non-CENTRUM, dossiers déjà absents, agent multi-session). Ne pas déclarer le parcours MSI fonctionnel sans action MSI dédiée.
- PR #7 reste ouverte et en brouillon. Aucun merge, package utilisateur ou release n'a été effectué.

### Ajustements finaux du nettoyage Velopack — 25/12/2026

- Dernier code de la passe : commit `e57fa1f1dc9086c345befb0b31983f65a2c75987`; le commit de correction suivant `d2b7ad674de083424dec9ba8c69f26fd8d684786` et le commit de durcissement final `b309044b6b2244ae09766ad8dd8383faa351f3d1` sont également présents sur la branche.
- Le nettoyage tente d'abord d'arrêter l'agent dont le chemin correspond exactement à l'installation courante, sans toucher aux autres installations. Si aucun service n'est enregistré et qu'aucun marqueur de propriété n'existe, il évite l'élévation UAC inutile.
- Le script PowerShell attend l'arrêt de l'agent et du service ; il traite aussi les états de service autres que `Stopped`. Il ne supprime les fichiers ProgramData qu'après vérification de la propriété du service et confirmation de sa disparition du SCM.
- Le workflow de validation déclenché sur le commit `e57fa1f1dc9086c345befb0b31983f65a2c75987` est le run `51727778121` (#137), encore `in_progress` au dernier contrôle. Étapes déjà réussies : initialisation, checkout et installation .NET 11 ; publication WinUI 3 en cours. Ne pas présenter le lot comme validé avant la fin de ce run ou d'un run sur le HEAD final.
- Le mécanisme de rollback complet d'une mise à jour interrompue n'est pas encore implémenté : si la copie ou le contrôle SHA-256 échoue après l'arrêt du service, celui-ci peut rester arrêté. Prévoir un staging/backup atomique et un redémarrage de récupération dans une phase ultérieure.
- La limite MSI reste inchangée : le hook Velopack ne s'exécute pas pendant la désinstallation via `msiexec`. PR #7 reste ouverte et brouillon ; aucune fusion ni release.

### Transparence sur le parcours MSI et mise à jour de la PR — 25/12/2026

- HEAD de la branche après documentation : `e9701580c937bb5532f329e2dd9cee434263b321`.
- Le README signale maintenant explicitement que la désinstallation MSI passe par `msiexec` et ne déclenche pas le hook Velopack ; le nettoyage automatique du service n'est donc pas garanti avec ce format tant qu'une action MSI dédiée n'existe pas.
- Description de la PR #7 actualisée pour refléter le contrôle SHA-256, le nettoyage Velopack, les limites MSI, le refus UAC et l'absence de rollback complet. PR toujours ouverte, brouillon, non fusionnée.
- Run de validation déclenché sur le commit documentaire `e9701580c937bb5532f329e2dd9cee434263b321` : run `51727891975` (#139), état initial `in_progress`. Le run de code `51727778121` (#137) sur `e57fa1f1dc9086c345befb0b31983f65a2c75987` était également encore en cours au dernier contrôle. Vérifier le run correspondant au HEAD final avant de déclarer le build validé.
### Rollback transactionnel et sécurisation du packaging MSI — 25/12/2026

- `Mods/ModServiceInstaller.cs` : installation/mise à jour du service convertie en transaction. Les fichiers sont copiés dans un dossier staging frère de l'installation active, vérifiés un à un par SHA-256, puis les ACL LocalService et le marqueur de propriété sont préparés avant l'arrêt du service.
- Le service actif n'est arrêté qu'après validation du staging. Son dossier est renommé en sauvegarde, le staging prend sa place, le service est configuré et démarré, puis l'état `Running` est confirmé avant suppression de la sauvegarde.
- En cas d'échec de basculement, de configuration ou de démarrage, le script supprime la nouvelle version, restaure le dossier sauvegardé et tente de redémarrer le service précédent. Si la restauration échoue, le dossier de sauvegarde est conservé au lieu d'être supprimé.
- `.github/workflows/build.yml` : ajout d'une validation de syntaxe PowerShell pour les deux scripts embarqués dans `ModServiceInstaller.cs` et pour le script de récupération historique.
- `.github/workflows/release.yml` : suppression de `--msi`, `--instLocation` et `--msiTopBanner`. Le packaging distribué produit Setup Velopack et l'archive portable ; aucun nouveau MSI n'est généré tant qu'une action Windows Installer dédiée ne garantit pas le nettoyage du service pendant uninstall/upgrade/rollback.
- Anciennes installations MSI : ajout de `scripts/Remove-CentrumModService.ps1` et `docs/MODS_RECOVERY.md`. Le script exige une session PowerShell administrateur, vérifie le nom du service, son chemin exact, son nom d'affichage, le compte LocalService et le marqueur s'il existe ; il refuse les services homonymes non conformes, attend l'arrêt et la suppression SCM, puis nettoie uniquement le dossier CENTRUM Mods dans ProgramData.
- `README.md`, `Assets/InstallWelcome.md`, `Assets/InstallReadme.md` et `docs/MODS_ARCHITECTURE.md` actualisés pour ne plus annoncer le MSI comme package disponible et expliquer la récupération des anciennes installations.
- Validation de référence antérieure : run #139 (`51727891975`) sur le commit documentaire `e9701580c937bb5532f329e2dd9cee434263b321`, terminé avec succès. Ce succès ne couvre pas les modifications transactionnelles présentes dans ce lot.
- La CI ajoutée parse les scripts PowerShell mais ne les exécute pas contre le Service Control Manager. Les tests Windows réels restent requis : première installation, mise à jour réussie, échec de copie, échec SHA-256, échec de démarrage, restauration du backup, désinstallation Setup, UAC refusé, récupération MSI historique, service homonyme et plusieurs sessions.
- Limites : aucun MSI n'est désormais produit ; une action MSI dédiée reste un chantier séparé avant toute réactivation. Le rollback transactionnel n'est pas encore validé en runtime sur Windows réel.
- Branche de travail : `feature/centrum-mods-foundation`. PR #7 reste ouverte, en brouillon, non fusionnée. Aucun merge, package final ou release n'a été effectué.
### État final de la passe rollback/MSI — 25/12/2026

- HEAD vérifié via la PR #7 après les changements applicatifs et documentaires : `0dc76376489c686cf291c2fbc62661e1f7a1dfed` avant cette dernière mise à jour mémoire.
- Les validations #137 (`51727778121`) et #139 (`51727891975`) sont terminées avec succès, mais elles portent sur des commits antérieurs. Aucun run n'a été retourné pour le HEAD applicatif `0dc7637...` au dernier contrôle ; ne pas assimiler les anciens succès à une validation de ce lot.
- Le workflow de build parse les deux scripts PowerShell intégrés à `ModServiceInstaller.cs` et `scripts/Remove-CentrumModService.ps1` avec le parseur PowerShell de Windows. Ce contrôle doit encore passer dans une CI sur le HEAD final.
- Le workflow de release ne génère plus de MSI. Setup Velopack et l'archive portable restent les formats de distribution. La génération MSI ne doit pas être réactivée sans action Windows Installer dédiée testée sur uninstall, upgrade et rollback.
- La récupération des installations MSI historiques est documentée dans `docs/MODS_RECOVERY.md` et outillée par `scripts/Remove-CentrumModService.ps1`. Le script refuse les services dont l'identité ne correspond pas précisément à CENTRUM.
- Contrôle runtime non réalisé : l'environnement courant ne fournit pas de session Windows pour installer/arrêter le service, provoquer des échecs de copie/démarrage et vérifier la restauration du backup. Le build et l'analyse syntaxique ne remplacent pas ces essais.
- PR #7 reste ouverte, en brouillon, base `main`. Aucun merge, tag ou release n'a été créé.
### Dernier contrôle de la branche — 25/12/2026

- Dernier commit de code avant cette note : `23d930045b73956f57a1c1f161e6cdb375c16ce1` (nettoyage d'un indicateur PowerShell devenu inutile après la correction de restauration de l'état initial du service).
- Run #153 (`51729289595`) a été déclenché sur le HEAD précédent `86727c9...` et était encore en cours au dernier contrôle ; la compilation de l'application WinUI 3 était en cours. Il ne couvre pas les commits de correction ultérieurs `04b1ba8...` et `23d9300...`.
- Aucun run CI n'a encore été retourné pour le HEAD `23d9300...`. Attendre une validation sur le SHA final avant toute annonce de succès.
- La restauration conserve désormais l'état antérieur du service : un service initialement Running est redémarré après rollback ; un service initialement Stopped reste arrêté ; un service initialement Paused est redémarré puis remis en pause si le rollback réussit.
- Toujours requis : tests Windows runtime et validation du hook Velopack dans sa limite stricte de 30 secondes. Le script d'installation doit rester suffisamment rapide pour ne pas dépasser les délais opérationnels.

### Correction du contrôle syntaxique PowerShell CI — 25/12/2026

- Run #156 (`51729415340`) sur le HEAD applicatif `463268c074bc80721aa7855bd387ecd4b6c480e1` : échec de l'unique job « Build WinUI 3 (x64) ».
- Diagnostic confirmé dans les logs : la publication WinUI 3 x64, la compilation de `Centrum.ModService` et celle de `Centrum.ModAgent` ont toutes réussi. L'échec se produit uniquement dans l'étape « Vérifier la syntaxe des scripts PowerShell du service ».
- Cause racine : le texte du `Write-Host` final contenait des apostrophes typographiques (`’`) dans une chaîne PowerShell délimitée par apostrophes simples. PowerShell reconnaît ces caractères comme des délimiteurs de chaîne, ce qui provoquait « The string is missing the terminator » dans le script temporaire du runner.
- Correction appliquée dans `.github/workflows/build.yml` : remplacement par une chaîne entre guillemets doubles et texte ASCII explicite. Aucun script d'installation, de rollback ou de récupération n'a été modifié ; aucune modification applicative n'était nécessaire.
- Commit CI de correction : fb522966e613f4b0627520aef5234786426a6f3f.
- Le contrôle syntaxique PowerShell et les étapes PRI / artefact doivent être revérifiés dans le nouveau run déclenché par ce commit. Ne pas déclarer le build réussi avant la conclusion effective du run.
- Branche : `feature/centrum-mods-foundation`. PR #7 reste ouverte et en brouillon, base `main`, non fusionnée. Aucun package utilisateur ni release n'a été créé.
- Tests Windows runtime toujours requis pour l'installation/mise à jour transactionnelle, les échecs et rollbacks, les états Running/Stopped/Paused, la désinstallation Velopack, UAC, la récupération MSI historique, les services homonymes et le multi-session.

### Deuxième correction du contrôle syntaxique PowerShell — 25/12/2026

- Run #157 (`51731660631`) : échec de l'étape de parsing PowerShell, tandis que les trois publications/compilations .NET 11 (application, service et agent) passent.
- La première correction avait seulement corrigé le message `Write-Host`. Le parser a ensuite révélé d'autres apostrophes typographiques dans des chaînes PowerShell entre apostrophes simples : `à l’identité`, `ne s’est`, `n’a pas`, `s’est arrêté`.
- Cause : PowerShell traite aussi les apostrophes typographiques comme des délimiteurs lexicaux. Le problème se trouve dans le contenu des scripts, pas dans la compilation C#.
- Correction : remplacement des apostrophes typographiques par des apostrophes ASCII dans `Mods/ModServiceInstaller.cs` (scripts embarqués) et `scripts/Remove-CentrumModService.ps1`. Les messages restent en français ; aucune logique de service ou de rollback n'a été changée.
- Commits de correction : a412f2e8b4e5f94cef0534699906a5658648855f et 18500f69e735338999b944eb91af78595edbff3a.
- Le run CI déclenché par le dernier commit doit valider les scripts embarqués et le script de récupération. Ne pas déclarer le build réussi avant son résultat final.
- PR #7 reste ouverte, brouillon, non fusionnée ; aucune release ni aucun package utilisateur n'a été créé.

### Correction du parseur PowerShell après build #157 — 25/12/2026

- Run CI contrôlé : `51731660631`, job `Build WinUI 3 (x64)`, échec à l'étape « Vérifier la syntaxe des scripts PowerShell du service » ; les trois publications .NET 11 (application, service, agent) avaient réussi.
- Cause racine confirmée dans le premier script PowerShell brut de `Mods/ModServiceInstaller.cs` : une chaîne PowerShell délimitée par apostrophes contenait `l'identité`. L'apostrophe interne terminait la chaîne et le parseur signalait ensuite `Unexpected token 'identité'`.
- Correction ciblée : apostrophe échappée selon la syntaxe PowerShell par doublement (`l''identité`). Le contrôle de syntaxe reste actif ; aucun test n'a été supprimé ou assoupli.
- Fichier modifié : `Mods/ModServiceInstaller.cs`.
- Commit de correction : `aaff28e6308add1c34ca70917f32f76d2a1452a0`.
- Le workflow doit maintenant être contrôlé sur le nouveau HEAD. Cette modification corrige une erreur de parsing statique ; elle ne constitue pas un test runtime de l'installation, du rollback ou de la désinstallation du service.
- PR #7 reste ouverte et en brouillon, non fusionnée. Aucun package utilisateur ni release n'est autorisé par cette correction.


### Deuxième correction PowerShell après build #159 — 25/12/2026

- Run #159 (`51756836594`) échoue toujours à l'étape d'analyse syntaxique PowerShell. Les trois publications .NET 11 réussissent.
- Le log identifie une deuxième apostrophe non échappée dans une chaîne PowerShell simple : `s'est arrêté` à la ligne 80 du script embarqué. L'erreur rapportée est `Unexpected token 'est'`.
- Correction appliquée dans `Mods/ModServiceInstaller.cs` : `s''est arrêté`. La première correction `l''identité` est conservée.
- Le contrôle syntaxique n'a pas été retiré ni affaibli. Il doit être relancé sur le nouveau HEAD.
- Ce diagnostic montre que la validation précédente était incomplète : les chaînes PowerShell embarquées doivent être systématiquement contrôlées pour chaque apostrophe littérale. La prochaine CI servira à confirmer qu'aucune autre erreur de parsing ne subsiste.
- Aucun test runtime du SCM, de l'installation, du rollback ou de la désinstallation n'est encore attesté.
- PR #7 reste ouverte, en brouillon et non fusionnée ; aucune release n'est créée.

### Troisième correction du parseur PowerShell — 25/12/2026

- Run #160 (`51759858181`), sur le commit documentaire `2c1fb6e52a75fc5ed3b4f188b9eb2e20d6d826f5` : échec de l'étape « Vérifier la syntaxe des scripts PowerShell du service ». Les publications .NET 11 de l'application WinUI 3, du service et de l'agent ont toutes réussi.
- Le log confirme une apostrophe ASCII non doublée dans le premier script PowerShell embarqué : `n'a pas atteint l'état Running`, qui fermait prématurément la chaîne PowerShell et provoquait `Unexpected token 'a'` à la ligne 108.
- Correction ciblée dans `Mods/ModServiceInstaller.cs` : `n''a pas atteint l''état Running`. La syntaxe PowerShell de doublement des apostrophes est utilisée ; aucune logique de démarrage, d'installation ou de rollback n'a été modifiée.
- Commit de code : `b7e4274c08f6976654d0786e1190344b331b822d`.
- Le contrôle de parsing reste actif et doit être exécuté sur le nouveau HEAD. Ne pas annoncer de build réussi avant le résultat CI correspondant.
- Cette correction confirme uniquement la réparation d'une erreur de syntaxe statique. Les tests Windows runtime du service, du rollback, de la désinstallation, des états Running/Stopped/Paused et du multi-session restent requis.
- Branche `feature/centrum-mods-foundation`. PR #7 reste ouverte, en brouillon et non fusionnée ; aucun package utilisateur ni release n'a été créé.

### Quatrième correction PowerShell — script de récupération MSI — 25/12/2026

- Le run CI #161 (`51760221673`) a confirmé que les trois publications .NET 11 réussissaient et que les deux scripts PowerShell embarqués dans `Mods/ModServiceInstaller.cs` passaient l'analyse syntaxique.
- L'erreur restante ne venait donc pas de `ModServiceInstaller.cs`, mais du script autonome `scripts/Remove-CentrumModService.ps1`, analysé ensuite par la même étape CI.
- Ligne 51 : l'apostrophe de `s'est` fermait la chaîne PowerShell. Correction ciblée : `s''est`. Le script conserve ses contrôles d'identité du service, de chemin binaire, de compte LocalService et de marqueur de propriété.
- Commit correctif : `7aca9ec46775e1921398bfc1f46059ceba08a344`.
- Ne pas considérer le pipeline validé avant un nouveau run sur le HEAD contenant ce commit. Le contrôle syntaxique reste activé.
- Les tests Windows runtime de l'installation, du rollback, de la désinstallation Velopack et de la récupération MSI restent requis.
- PR #7 reste ouverte, en brouillon et non fusionnée ; aucun package utilisateur ni release n'a été créé.


### Stabilisation interface et CI 0.015 — 25/12/2026

- Branche de travail : `feature/centrum-mods-foundation`. Ne pas toucher à `main`.
- Incident de restauration : `WindowEngine.cs` avait été remplacé par un pointeur texte de 43 caractères (`@/home/workdir/artifacts/WE_main_partial.cs`). Le contenu C# complet a été récupéré depuis le commit `9fc1f29a0b0fb75f88034eb41c70a6ca0f16b841` (blob SHA `72819d3004096af31c66720766f6c24d8be22232`, 67 749 caractères) et rétabli sur la branche. Commit : `a8167984f10750cf68fd90db9c950d39a0943fb1`. Vérification distante effectuée.
- Avertissement GitHub Actions Node.js 20 : `.github/workflows/build.yml` migré vers `actions/checkout@v6`, `actions/setup-dotnet@v6`, `actions/upload-artifact@v6` (commit `8794d2ee1f5a5b09faa00d07cc0d84be68a35ff6`). `.github/workflows/release.yml` migré vers checkout v6 et setup-dotnet v6 (commit `85c7b84f9e583f7db40fd4202c86f59012724b03`).
- Interface : badge de version XAML aligné sur `0.015`. Ajout d'un compteur vert sur l'icône Paramètres, lié au nombre de fenêtres centrées pendant la session et plafonné visuellement à `99+`. Commit XAML : `482e661bbd176845be2e27f76317861b0bfc777b`; liaison/actualisation du compteur dans `MainWindow.xaml.cs` : `c1b7e43f77288999ebe6301c322db1bd80ae771d`.
- Navigation compacte : masquage du bouton d'ouverture du volet lorsque la largeur est inférieure au seuil compact, maintien du mode `LeftCompact` et fermeture du volet pour éviter une navigation superposée/transparente. À valider visuellement aux largeurs proches du seuil et lors des changements de taille.
- Window Motion : cadence de l'interpolation temporisée par une pause de 8 ms entre les appels `SetWindowPos`, afin d'éviter une boucle qui enchaîne trop vite les positions. Commit moteur : `b690390cf591952baae0bacf88070f83387b80c2`. Cela reste à confirmer par un test manuel sur Windows, option activée et animations système autorisées.
- Raccourcis : la recherche automatique explore désormais 11 combinaisons de modificateurs et toutes les touches déclarées dans `SupportedShortcutKeys`, en priorisant les touches F1–F12. Le flux de personnalisation manuelle reste à valider sur Windows avec des combinaisons libres et en conflit.
- Crédits : ajout de JULAI GAVENOU comme créateur/développeur principal, lien GitHub, conditions d'utilisation, mentions légales et rappel des licences tierces. Aucune adresse, immatriculation ou donnée commerciale non fournie n'a été inventée.
- Aucun numéro de version projet incrémenté : le projet reste en version package `1.0.15` / affichage `0.015`. Aucune release n'a été créée.
- Contrôle au moment de cette note : les fichiers distants ont été relus et les SHA vérifiés. Aucun run CI associé au dernier commit n'était encore visible ; aucun build ne doit être déclaré réussi avant le résultat GitHub Actions. Tests runtime Windows encore requis pour Window Motion, raccourcis et navigation responsive.


## 24. Préparation de CENTRUM 0.016 — fiabilité du service Mods — 25/12/2026

- Demande utilisateur : préparer CENTRUM 0.016, avec priorité absolue aux services Windows Mods qui échouent à l'installation et retournent notamment le code 90.
- État de référence vérifié avant la branche : `main`, HEAD `927e8d551c138feb82ac8aee7126e8f2cea6d2ac` (merge de la fondation Mods PR #7). Les PR #7 et #11 sont fusionnées ; la localisation FR/EN est donc déjà sur main.
- Build de référence sur le HEAD main : validation #278, run `51769532334`, succès ; workflow de release #12, run `51770795634`, succès. Ces résultats ne valident pas les changements 0.016.
- Version de départ vérifiée : application `1.0.15`, service `1.0.15`, agent `1.0.15`, badge `0.015`. Branche dédiée créée depuis main : `feature/centrum-v016-service-reliability`. Ne pas fusionner dans main ni publier de release sans instruction explicite.
- Version préparée sur la branche : application `1.0.16`, service `1.0.16`, agent `1.0.16`, badge visible `0.016`. Framework conservé : .NET 11, WinUI 3, Windows App SDK 2.7.2, x64.
- Diagnostic important : le code 90 n'est pas un code Windows/SCM ; le script PowerShell de l'installateur le retourne explicitement depuis son bloc catch pour toute exception de transaction. Avant cette passe, le message applicatif ne montrait que le code, alors que le script exécuté en élévation masquait sa sortie. La cause racine de l'incident utilisateur n'est donc pas encore confirmée.
- Correctif de diagnostic dans `Mods/ModServiceInstaller.cs` : journalisation par étape et exception complète dans `%ProgramData%\\CENTRUM\\Logs\\ModService-install.log`, indication du chemin de journal dans le message d'échec, traçage des opérations de rollback et des sauvegardes conservées.
- Correctif de compatibilité ACL : attribution des droits RX à LocalService avec le SID bien connu `S-1-5-19` au lieu du nom de compte textuel, afin d'éviter une dépendance à la langue de Windows.
- Documentation ajoutée : `docs/SERVICE_INSTALLATION_DIAGNOSTICS.md`; README mis à jour avec le chemin du journal et le guide de diagnostic.
- Limite : aucune exécution du Service Control Manager sur Windows réel n'a été faite depuis cet environnement. Le journal améliore l'observabilité et le SID ACL réduit un risque de localisation, mais cela ne prouve pas encore que le code 90 est corrigé.
- Prochaine validation : contrôler la CI sur le HEAD complet de cette branche ; demander ensuite le journal exact d'une tentative qui échoue si le code 90 persiste ; corriger la cause précise identifiée. Tester première installation, mise à jour, service Running/Stopped, refus UAC, échec de démarrage, rollback, désinstallation Velopack et absence de service orphelin.
- PR de préparation : #12 (brouillon), https://github.com/Ulai12/CENTRUM/pull/12 ; branche `feature/centrum-v016-service-reliability`, base `main`. Aucun merge ni tag n'a été créé.
- Notes de version préparées dans `docs/releases/0.016.md`. Ne pas annoncer la version comme prête à publier avant CI et tests runtime Windows.


## 25. Durcissement P1 Mods — préparation 0.017 — 27/12/2026

- Demande utilisateur : intégrer le plan de l'audit statique Mods et travailler exclusivement sur la branche `FRONTEND-iA` (nom exact confirmé dans GitHub).
- La branche `FRONTEND-iA` était un ancêtre direct de `main`, avec 135 commits de retard et aucun commit divergent. Elle a été avancée en fast-forward jusqu'au HEAD `3ba7e90c94c98e11b7d333277431d1b8ecb19477` avant les changements. Aucun commit n'a été poussé sur `main`.
- Version préparée : application, service et agent `1.0.17`, badge `0.017`. .NET 11, WinUI 3 et Windows App SDK 2.7.2 conservés.
- F2 — chemins PowerShell élevés : les chemins source, journal, dossier de service, exécutable attendu, agent et chemin de `sc.exe` sont désormais encodés en Base64 UTF-8 côté C#, puis décodés dans les scripts. Ils ne sont plus insérés comme littéraux de chaîne PowerShell. Cela neutralise l'interprétation des caractères du chemin par le parseur ; ce n'est ni une signature ni une validation d'intégrité.
- F5 — identité du serveur IPC : l'application et l'agent obtiennent le PID réel du serveur via `GetNamedPipeServerProcessId`, ouvrent le processus avec `PROCESS_QUERY_LIMITED_INFORMATION`, lisent son chemin avec `QueryFullProcessImageName` et comparent ce chemin au binaire attendu dans ProgramData. Un serveur homonyme depuis un autre chemin est refusé.
- F6 — DACL du canal : le service utilise désormais `CreateNamedPipe` avec un `SECURITY_ATTRIBUTES` et la DACL dès la création, plus `FILE_FLAG_FIRST_PIPE_INSTANCE` sur la première instance et `PIPE_REJECT_REMOTE_CLIENTS`. La modification tardive de l'ACL via `SetSecurityInfo` a été retirée.
- F7 — délais IPC : l'application et l'agent bornent à trois secondes l'attente de la réponse du service. L'agent traite l'expiration comme une indisponibilité transitoire et reprend sa boucle.
- CI : `.github/workflows/build.yml` inclut désormais les pushes sur `FRONTEND-iA` afin que cette branche reçoive son propre contrôle.
- Documentation : `docs/MODS_ARCHITECTURE.md`, `docs/SERVICE_INSTALLATION_DIAGNOSTICS.md` et `docs/releases/0.017.md` mis à jour.
- **F1 et F3 non résolus** : aucun binaire n'est signé. Un hash comparant uniquement source et copie n'est pas une racine de confiance si le package utilisateur peut être remplacé. L'élévation PowerShell construite à l'exécution reste présente. Leur résolution exige une chaîne de signature Authenticode vérifiable et un mécanisme privilégié signé à opérations fixes ; aucun certificat de signature n'est actuellement configuré. Ne pas présenter l'audit P1 comme entièrement clos.
- **Validation non encore attestée** : les modifications doivent passer la CI sur le HEAD final. La création du canal natif, la vérification d'identité du serveur, les scénarios d'installation/rollback et les tests multi-session doivent encore être testés sur Windows réel. Ne pas déclarer la version publiable avant ces contrôles.
- Règle : rester sur `FRONTEND-iA` pour la suite, ne pas fusionner vers `main`, ne pas créer de tag ou release sans demande explicite.


## 26. Remédiation complète de l'audit CENTRUM Mods — 27/12/2026

- Contrainte utilisateur réaffirmée : toutes les modifications futures de CENTRUM doivent être réalisées exclusivement sur `FRONTEND-iA`. Ne pas travailler sur `main` ni créer d'autre branche de travail. La PR #13 peut rester brouillon vers main, sans merge.
- CI sur le HEAD précédent du chantier : deux jobs WinUI 3 (x64) en cours au dernier contrôle ; les nouveaux commits ont ajouté un test runner IPC et des contrôles statiques, à confirmer sur le HEAD final.
- Créé le projet `ModContracts` partagé par l'application, le service et l'agent. DTO IPC unifiés, version de protocole centralisée et méthode `SupportsProtocolVersion`.
- Service : vérification du protocole, du PID/session, contrôle du nom de l'image agent, limitation des heartbeats, quotas de connexions/messages, journal rotatif sous `%ProgramData%\\CENTRUM\\Logs\\Mods`, gestion d'erreurs IPC et attente de disponibilité du canal avant état SCM Running.
- Installateur : crée `%ProgramData%\\CENTRUM\\Logs\\Mods` et accorde l'écriture au SID LocalService pour le journal du service.
- Tests ajoutés : `ModContracts.Tests` (sérialisation, versions et limites) ; `scripts/Test-ModsArchitecture.ps1` ajouté à la CI.
- Documentation : `docs/MODS_AUDIT_REMEDIATION.md` est le suivi central. P1 F1/F3 restent ouverts faute de certificat Authenticode et de helper privilégié signé. F2 est atténué mais le PowerShell dynamique demeure. F5 et l'authentification agent sont partiels sans signature cryptographique. F6/F7 implémentés dans le code, runtime à valider.
- P3 : contrat partagé/versionné implémenté ; catalogue unique/dynamique et matrice de compatibilité mods restent ouverts.
- P4 : gestion complète du cycle de vie (installer, mettre à jour, activer, désactiver, désinstaller) reste ouverte ; l'UI actuelle expose un catalogue statique et des commandes service/agent seulement.
- L'historique accessible ne restitue pas le libellé exact de F4 ni toutes les descriptions détaillées du rapport d'audit. Ne pas inventer ce constat ; demander à l'utilisateur de renvoyer le rapport source pour confirmer que le tracker n'omet aucun critère.
- .NET 11, WinUI 3, Windows App SDK 2.7.2 et x64 restent inchangés. Pas de release publiée.

- Catalogue Mods : `ModCatalog.All` est désormais la source de vérité des fiches et la page Mods génère ses cartes depuis cette collection ; les métadonnées n'ont plus une copie distincte dans le XAML. Le catalogue reste statique et le registre d'installation/activation n'existe pas encore.
- Modèle de tests : le workflow exécute `ModContracts.Tests` et `scripts/Test-ModsArchitecture.ps1` ; ces contrôles doivent être confirmés sur le dernier HEAD et ne remplacent pas les tests Windows runtime.

- Packaging : `Centrum.csproj` exécute maintenant le publish du service et de l'agent dans `Mods/Service` et `Mods/Agent` sous le dossier de publication principal. Le workflow vérifie la présence des deux exécutables ; les chemins de publish sont normalisés en chemins absolus.
- PR #13 mise à jour pour refléter le périmètre P1-P4, les travaux réellement intégrés et les points encore ouverts. Elle reste en brouillon, head `FRONTEND-iA`, base `main`, sans merge.
- Comparaison au dernier contrôle : `FRONTEND-iA` est 64 commits en avance sur `main`, 0 commit en retard ; aucun changement n'a été envoyé sur `main`.


## 27. Réception de l'audit complet F1-F20 — 27/12/2026

- Le rapport source complet a été reçu dans la conversation. Il couvre F1 à F20 et les tests Windows T1 à T10. Toute mention antérieure disant que F4 ou le libellé exact de l'audit étaient inconnus est obsolète.
- F4 = absence de signature de code pour CENTRUM.exe, le service, l'agent et l'installeur Velopack. F1 = racine de confiance/empreinte de référence du service élevé ; F3 = remplacement de PowerShell élevé par un helper signé à opérations fixes.
- Le suivi exhaustif est dans docs/MODS_AUDIT_REMEDIATION.md. Les états sont distingués entre implémenté en code, partiel, ouvert, prérequis externe et tests runtime non exécutés.
- Le CI a révélé sur le HEAD a53dd2b une erreur NETSDK1004 : les projets service/agent lancés par le target de publish imbriqué n'avaient pas encore de project.assets.json. Correction sur FRONTEND-iA : MSBuild lance désormais Restore puis Publish pour chaque composant.
- Correction supplémentaire : ModContracts.Tests/**/*.cs est exclu de la compilation principale pour éviter d'inclure le Program.cs du test runner dans CENTRUM.
- Commits de correction : d29481d9a79ff6a99d3f1d6c937f2720711cd5bb et 012ab0ee85cd4a7cba588c0d0398496826d57d15. Le registre complet a été ajouté dans docs/MODS_AUDIT_REMEDIATION.md au commit 959564a321a44a64803dce68fa276a7a73032da2.
- CI sur le HEAD 959564a321a44a64803dce68fa276a7a73032da2 encore en cours au dernier contrôle ; ne pas annoncer de réussite avant le résultat final.
- La PR #13 reste brouillon, head FRONTEND-iA, base main, non fusionnée. Aucun tag ni release publiée.
- F11 (mutex agent), F12 (agent.bye/arrêt propre), F15 (JSON catalogue réellement chargé/validé), F16 (enum ExecutionModel), F18 (checksums et actions épinglées), F19 (licence du dépôt) restent à traiter ou à décider. F20 impose de respecter GPL-3.0 en cas de redistribution.
- F1/F3/F4 exigent certificat/service de signature fourni par le propriétaire ; ne jamais fabriquer ou commiter des secrets/certificats. F19 nécessite aussi un choix explicite du propriétaire.
- T1 à T10 nécessitent des validations sur Windows réel ; la CI ne remplace pas les scénarios UAC, SCM, Velopack et multi-session.
- Règle permanente : travailler exclusivement sur FRONTEND-iA, ne pas modifier main, ne pas créer de branche parallèle, ne pas fusionner ni publier sans demande explicite.


## 28. Windows Shell / démarrage — 27/12/2026

- L'utilisateur a rappelé deux problèmes distincts de l'audit Mods : entrées CENTRUM dupliquées dans la personnalisation de la zone de notification, et nom de démarrage affiché avec casse `Centrum` ainsi qu'un impact de démarrage élevé.
- Récupération de l'échange du 27/12 : les solutions précédemment mentionnées étaient des pistes, pas des modifications attestées. Ne pas déclarer ces problèmes résolus rétroactivement.
- `MainWindow.xaml.cs` : valeur Run canonique passée à `CENTRUM`. Au lancement, migration de l'ancien nom `Centrum` avec conservation de la ligne de commande et du binaire StartupApproved associé ; aucune autre entrée Run n'est touchée.
- Zone de notification : tooltip désormais invariant `CENTRUM`, inscription idempotente par instance, suppression de la paire HWND/ID avant ajout, fallback NIM_MODIFY et suppression à la fermeture seulement si l'icône a été inscrite.
- `Program.cs` définit l'AppUserModelID stable `Ulai12.CENTRUM` pour éviter les identités shell différentes entre versions.
- `App.xaml.cs` et `MainWindow.xaml.cs` : recherche automatique de mises à jour reportée de 45 secondes pour éviter le travail réseau dans la fenêtre de mesure initiale.
- Ajout de `docs/WINDOWS_SHELL_STARTUP.md` avec les limites et tests manuels. Les anciennes lignes déjà conservées par le cache de notification Windows ne sont pas effacées automatiquement : ne jamais supprimer globalement IconStreams/PastIconsStream car cela toucherait les autres applications.
- Le libellé « impact élevé » est une mesure Windows, non pilotable par le code. Une comparaison avant/après sur plusieurs démarrages à froid est nécessaire.
- CI précédente sur HEAD ef307304 : échec CS5001 pendant le publish imbriqué du service Mods. Le target de packaging a été isolé en commandes `dotnet publish` séparées et ne s'exécute plus qu'après le publish principal. Résultat de validation du nouveau HEAD à surveiller.
- Le script Test-ModsArchitecture.ps1 vérifie désormais l'AppUserModelID, le nom Run en majuscules, le tooltip constant, l'idempotence de l'icône et le contrôle de mise à jour différé.
- Toujours travailler exclusivement sur `FRONTEND-iA`. Ne pas modifier `main`, ne pas fusionner ni publier sans instruction explicite.


## 29. Correctif du script d'architecture CI — 27/12/2026

- Le run #422 (HEAD `c5da7064`) échouait uniquement à l'étape `Vérifier les invariants d’architecture Mods` : PowerShell signalait une erreur de parsing sur l'appel `Assert-Contains` autour de `IsTrustedServiceServer(pipe)` (ligne 35). Les builds WinUI 3, service, agent et les tests de contrats étaient passés.
- Deux corrections ponctuelles de guillemets n'ont pas résolu le problème ; la syntaxe restait fragile selon les arguments.
- Sur `FRONTEND-iA`, toutes les invocations `Assert-Contains` et `Assert-NotContains` ont été normalisées en paramètres nommés `-Path`, `-Text`, `-Description`, avec chaînes PowerShell à apostrophes simples et apostrophes internes doublées.
- Commit de normalisation : `bd2655f5b8f82f60c6c84117d14233e3c4506ed1`. Le script doit encore être validé par un nouveau run CI ; ne pas annoncer la réussite avant conclusion `success`.
- Une première tentative intermédiaire `2c85828f7c41f3bd02226f1d2a6a10598e6a5c28` a été immédiatement corrigée par `bd2655f`; ne pas considérer son contenu comme final.
- Règle inchangée : exclusivement `FRONTEND-iA`, pas de merge, tag ou release sans demande explicite.


## 30. Refonte robuste du contrôle PowerShell CI — 27/12/2026

- Contrôle des runs #427 (ID 52090918251) et #428 (ID 52090938358) : les deux échouaient encore à l'étape du script statique, avec ParserError à la ligne 32. Les compilations .NET 11 de l'application, du service et de l'agent ainsi que les tests ModContracts passaient.
- Cause observée : les appels d'assertion du script restaient fragiles malgré la normalisation des paramètres nommés ; le parseur échouait sur la description de la vérification de journalisation.
- Correction structurelle poussée sur FRONTEND-iA : remplacement des appels d'assertion dispersés par une collection de contrôles structurés ($checks) puis une boucle unique. Les descriptions ont été simplifiées pour éviter les ambiguïtés de quoting. Les vérifications existantes sont conservées.
- Commit : 61b764857ddb2463b064e501cebe183359802a1b — fix: replace fragile architecture assertions.
- Le workflow déclenché par ce commit doit être vérifié ; aucune réussite CI n'est encore attestée à ce stade.
- Aucun merge, tag ou release effectué. .NET 11 et WinUI 3 restent inchangés.


## 31. Centrage automatique immédiat — 27/12/2026

- Sur `FRONTEND-iA`, le délai de centrage automatique accepte désormais `0 ms` (plage 0–1500 ms) et sa valeur par défaut est immédiate. Le curseur de réglage expose explicitement le mode `0 ms · Centrage immédiat, sans animation`.
- Le chemin de centrage automatique saute l'attente artificielle lorsque le délai vaut zéro et force un déplacement natif en une seule opération, même si Window Motion est activé. Les centrages manuels gardent leur comportement configurable.
- La fenêtre principale CENTRUM est déjà centrée par `CenterMainWindow()` avant `Activate()` lorsque `CenterMainOnLaunch` est activé ; cela évite de montrer un déplacement initial de CENTRUM elle-même. Le lancement réduit dans la zone de notification reste volontairement distinct.
- Limite technique : `EVENT_OBJECT_SHOW` est émis au moment où une fenêtre tierce devient visible. Le mode immédiat supprime le délai ajouté par CENTRUM et l'animation de déplacement, mais ne peut garantir l'absence absolue d'une première frame flashée par l'application cible avant le rappel Windows.
- CI et essais Windows réels à contrôler sur le HEAD final ; ne pas présenter le comportement sans flash comme universellement garanti. Aucun tag ni release publié.


## 32. Refonte du moteur Mods inspirée de Windhawk — 27/12/2026

- Diagnostic confirmé sur FRONTEND-iA : `ModCatalog.All` est statique et ne contient qu'une fiche d'exemple ; `ModService` ne fait que la supervision IPC/heartbeats ; `ModAgent` ne télécharge, n'installe ni n'exécute de mod ; `ModDetailsWindow` affiche les métadonnées. Il n'existe pas encore de cycle de vie opérationnel complet.
- La CI du HEAD initial `fd3ce1323aa15eff2bd6f5ebd508d001045cd92d` a été contrôlée : le run #445 / ID 52094395192 est terminé avec conclusion `success`. Cela valide les étapes CI présentes, pas les scénarios d'exécution de mods sur Windows.
- L'utilisateur souhaite atteindre un niveau de capacités comparable à Windhawk et intégrer Rust et les langages natifs nécessaires.
- Architecture cible documentée dans `docs/MODS_ENGINE_ROADMAP.md` : WinUI 3/C# pour l'interface ; .NET 11 pour service et agent ; Rust pour le cœur de gestion (catalogue, validation, installation, versions, rollback, état) ; C++/Clang pour SDK et runtime natif ciblé.
- Les types de mods sont explicitement distingués : Tool, StartupTask, ResidentProcess, WindowExtension, NativeProcessMod. Le service privilégié ne doit jamais charger les modules natifs tiers.
- La roadmap prévoit des phases A à E : gestionnaire et contrats ; runtime out-of-process ; SDK C++ ; intégration native ciblée ; distribution et confiance. Les critères d'acceptation incluent install/enable/disable/configure/update/rollback/remove, logs et absence d'orphelins.
- Aucune implémentation Rust/C++ runtime n'est encore déclarée opérationnelle. Le commit de cette étape ajoute uniquement le document de conception : `7b197a4eca1fc1c1e3c4c89dba7fceaf8e07083c`.
- Windhawk est GPL-3.0 ; aucune copie de code ne doit être importée avant revue de compatibilité des licences et décision explicite sur la licence de CENTRUM. L'approche par défaut est une implémentation indépendante des concepts.
- HEAD actuel après ajout du document : `7b197a4eca1fc1c1e3c4c89dba7fceaf8e07083c`. Branche exclusive `FRONTEND-iA`. Ne pas modifier main, ne pas fusionner, taguer ni publier sans instruction.
- Prochaine étape technique : implémenter le contrat de manifeste et le gestionnaire de cycle de vie réellement relié à la page Mods, puis introduire le crate Rust avec tests et CI. Ne pas commencer par une injection globale ; établir d'abord la chaîne d'installation, d'état, de confiance et de récupération.


## 33. Première brique Rust du moteur Mods — 27/12/2026

- L'utilisateur a confirmé de poursuivre la refonte Mods vers un niveau de capacités comparable à Windhawk, en ajoutant Rust et les langages natifs utiles.
- Création de `native/Centrum.ModCore` (Rust, crate `rlib` + `cdylib`) : parsing JSON strict via serde, schéma versionné, identifiant stable, version SemVer, allowlist d'architectures, permissions déclaratives allowlistées, validation des cibles de processus, chemins relatifs sûrs, détection des doublons et validation de la forme SHA-256.
- Exposition d'une ABI C `centrum_mod_validate_manifest_json` avec buffer borné, aucune conservation du pointeur, codes d'erreur et protection `catch_unwind`.
- Tests unitaires Rust ajoutés pour cas valides, schéma inconnu, path traversal, chemins drive/UNC, doublons case-insensitive, hash incorrect, permission inconnue, absence de cibles natives et version invalide.
- CI Windows modifiée : installation de Rust stable, `cargo test`, `cargo build --release`, puis copie de `centrum_mod_core.dll` vers `artifacts/publish/native` du package de validation.
- Script `scripts/Test-ModsArchitecture.ps1` enrichi pour vérifier la présence du crate, l'ABI, les contrôles FFI et l'intégration CI.
- Roadmap mise à jour dans `docs/MODS_ENGINE_ROADMAP.md`, section 10.
- Limites explicites : le cœur Rust n'est pas encore appelé par l'application C# ; le hash n'est que contrôlé en forme et n'est pas encore recalculé depuis les fichiers ; aucun package n'est encore installé/activé/exécuté ; le runtime C++ n'a pas commencé. Ne pas prétendre que le système Mods est déjà opérationnel.
- Le conteneur de travail n'a pas Rust/Cargo installé ; la validation de compilation doit donc être confirmée par GitHub Actions. Les workflows déclenchés par ces changements doivent être vérifiés sur leur SHA final avant de déclarer le succès.
- Pas de version de l'application, tag ou release publié. .NET 11 et WinUI 3 conservés. Branche exclusive `FRONTEND-iA`.


## 34. Pont Rust/.NET ModCore — 27/12/2026

- Branche de travail vérifiée avant cette étape : `FRONTEND-iA`. HEAD initial : `84136666055b0d28755e7bd82f072008a6c90e82`.
- Ajout de `Mods/ModCoreBridge.cs` dans le processus de l'application WinUI. Le chargement est explicite depuis `AppContext.BaseDirectory/native/centrum_mod_core.dll` ; aucun recours à PATH.
- Le pont contrôle `centrum_mod_core_abi_version` avant d'utiliser `centrum_mod_validate_manifest_json`, convertit le JSON en UTF-8, limite le buffer à 1 Mio et libère la mémoire native dans un bloc `finally`.
- Si la DLL est absente ou ABI-incompatible, le pont renvoie un état structuré « indisponible » plutôt que de bloquer le lancement de CENTRUM.
- Le crate Rust expose désormais une version ABI constante et un test unitaire correspondant.
- Le service Windows privilégié ne charge pas ModCore et n'exécute aucun mod. Le pont ne doit pas être appelé depuis `ModService`.
- Le script `Test-ModsArchitecture.ps1` vérifie la présence du pont, le chemin explicite, la validation ABI, la libération du buffer et l'absence de référence depuis le service.
- Limites : aucun installateur ZIP, calcul réel de SHA-256, installation transactionnelle, activation/désactivation, rollback, UI connectée ou runtime C++ n'est encore implémenté. Le pont n'est qu'une liaison de validation.


## 35. État ModCore visible dans la page Mods — 27/12/2026

- La page Mods affiche désormais l'état de chargement du validateur Rust et la compatibilité ABI.
- Le statut est renseigné au moment de la construction du catalogue via `ModCoreBridge.IsAvailable`.
- L'absence de la DLL en développement reste non bloquante ; l'interface affiche un état indisponible plutôt que de faire échouer le démarrage.
- Le script d'architecture vérifie la présence du statut XAML et son raccordement au pont Rust.
- Cette UI ne donne pas encore accès à des opérations d'installation, d'activation ou de suppression : elle expose uniquement l'état du validateur.


## 36. Gestionnaire ZIP Rust — 27/12/2026

- Ajout de `native/Centrum.ModCore/src/package.rs`, dépendances `sha2` 0.10 et `zip` 2.4, puis export de `install_package` dans le crate.
- Le gestionnaire valide le manifeste avant extraction, limite les entrées (4096), le manifeste (1 Mio), chaque fichier (128 Mio) et la taille totale extraite (256 Mio).
- Il refuse les chemins dangereux, les liens symboliques, les entrées dupliquées, les fichiers non déclarés, les fichiers manquants et les tailles réelles différentes des tailles ZIP annoncées.
- Il calcule SHA-256 sur les octets écrits et compare chaque fichier à la valeur du manifeste.
- L'extraction se fait dans `.staging`; la mise à jour déplace l'ancienne installation dans `.backup`, publie la nouvelle par renommage puis restaure l'ancienne si la publication échoue.
- Tests Rust ajoutés : package valide, SHA-256 altéré, traversal, fichier supplémentaire, remplacement d'une version et nettoyage des dossiers temporaires.
- Le script d'architecture vérifie ces invariants.
- Limites : API d'installation encore non exposée en FFI et non connectée à C# / UI ; pas de téléchargement réseau, signature éditeur, état installé persistant, enable/disable/remove ou runtime C++.


## 37. API d'installation FFI et pont .NET — 27/12/2026

- Correction CI précédente : le test de remplacement gardait une variable `first` inutilisée ; elle est maintenant utilisée dans une assertion sur l'identifiant du package.
- Ajout de `centrum_mod_install_package` dans `native/Centrum.ModCore/src/lib.rs`. L'API accepte des chemins UTF-8 bornés, vérifie les pointeurs, appelle `install_package` et convertit les erreurs en codes FFI. Les paniques sont interceptées.
- Ajout de `ModCoreBridge.InstallPackage(string packagePath)` dans le processus utilisateur. Le chemin de destination est imposé à `%LOCALAPPDATA%/CENTRUM/Mods`, et non fourni librement par la page UI.
- Les chemins sont transmis en UTF-8 et les buffers CoTaskMem sont toujours libérés dans `finally`.
- Le test Rust `ffi_installs_verified_package_from_utf8_paths` couvre l'appel de l'API C et vérifie le payload installé.
- Le pont ne charge toujours pas le code du mod ; il ne fait que vérifier et installer des fichiers.
- Limites : le bouton/choix de fichier n'est pas encore raccordé à la page Mods ; aucun état persistant installé, activation/désactivation/suppression, signature éditeur ou runtime C++ n'est livré.


## 38. Import de packages depuis la page Mods — 27/12/2026

- Ajout d'un bouton `Importer un package ZIP` et d'un sélecteur Windows `FileOpenPicker` initialisé avec le HWND WinUI.
- L'interface appelle `ModCoreBridge.InstallPackage` via `Task.Run`, affiche l'état et désactive le bouton pendant l'opération.
- Après succès, `RefreshInstalledMods` inspecte `%LOCALAPPDATA%/CENTRUM/Mods`, refuse les dossiers reparse, limite la taille des manifestes, valide chaque manifeste avec ModCore et vérifie que le nom du dossier correspond à l'identifiant.
- Les packages détectés sont présentés séparément du catalogue statique. L'entrée catalogue n'est plus étiquetée à tort « Non installé ».
- La page n'exécute toujours aucun code des packages.
- Limites : pas de désinstallation, activation/désactivation, mise à jour, persistance d'état au-delà des manifestes, signature éditeur ni runtime C++.


## 39. Corrections CI du pont d'installation — 27/12/2026

- Le premier workflow après l'ajout du test FFI a révélé que le test appelait le symbole via `super::` (module parent incorrect). Corrigé en `crate::centrum_mod_install_package`.
- L'action de configuration Rust ne trouvait pas de manifeste Cargo à la racine. Ajout de `Cargo.toml` workspace avec `native/Centrum.ModCore` comme membre et resolver 2.
- Dans le run `52100550564`, `cargo test` et `cargo build --release` ont réussi. La publication WinUI/.NET 11 restait en cours au dernier contrôle.
- Les commits correctifs sont sur `FRONTEND-iA`. Pas de PR, merge, tag ou release.


## 40. CI Rust corrigée et package de mod de diagnostic — 27/12/2026

- Vérification de la branche : `FRONTEND-iA`, HEAD initial `0b7344672f39e5d392048fdb463994c989bcbe02`.
- Le run CI `52100860280` a échoué après les tests Rust, le build Rust Release et le publish .NET 11 réussis. Cause exacte : le workflow cherchait `native/Centrum.ModCore/target/release/centrum_mod_core.dll`, alors que le workspace Cargo racine produit `target/release/centrum_mod_core.dll`.
- Le chemin du workflow a été corrigé. Ne pas considérer le nouveau pipeline réussi avant son résultat sur le HEAD final.
- La page Mods affiche maintenant une note de confiance : SHA-256 valide l'intégrité du contenu, mais ne prouve pas l'identité de l'éditeur ; les packages ne sont pas exécutés à ce stade.
- Le bouton d'import est désactivé lorsque ModCore est indisponible, avec la raison d'indisponibilité affichée.
- Ajout du mod de démonstration inoffensif `centrum.sample.diagnostic` : modèle `tool`, permission vide, architecture x64, payload JSON inerte, aucune exécution.
- Ajout de `scripts/New-SampleModPackage.ps1` : calcule le SHA-256 du payload, génère le manifeste, construit un ZIP sans dossier parent et relit le ZIP pour vérifier les entrées et l'empreinte déclarée.
- Le workflow génère le ZIP sous `artifacts/sample-mod/CENTRUM-Diagnostic-Sample.zip`, qui sera inclus dans l'artefact de validation. Ce package est destiné à tester import, validation, intégrité et installation, pas l'activation fonctionnelle d'un runtime.
- Le cycle de vie enable/disable/remove/rollback, la confiance éditeur/signature, la défense complète contre les chemins Windows ambigus et le runtime restent ouverts. Aucun test runtime sur le PC utilisateur n'a été effectué.
- Aucun merge, tag ou release. Branche exclusive `FRONTEND-iA`.


## 41. Renforcement des chemins de packages Windows — 27/12/2026

- ModCore rejette désormais les segments de chemins correspondant aux noms de périphériques Windows réservés (CON, PRN, AUX, NUL, COM1–COM9, LPT1–LPT9 et variantes superscriptées), ainsi que les segments terminés par un point ou une espace et les caractères de contrôle / caractères interdits par Windows.
- Tests ajoutés pour les noms réservés, les extensions, les caractères interdits, les segments ambigus et les chemins Unicode valides.
- Le contrôle reste une défense de validation des noms d'archive ; il ne constitue pas à lui seul une preuve contre toutes les conditions de course ou les jonctions/reparse points dans les ancêtres du dossier d'installation. Ces aspects restent à auditer avant de qualifier l'installateur de durci.
- Les runs CI sur les commits de correction du chemin DLL et des règles de chemins sont encore à contrôler. Aucun succès global ne doit être annoncé avant conclusion finale.


## 42. Cycle de vie local des packages Mods — 27/12/2026

- La CI du commit `6e386db5daacfd07ad23cba3df9c6e2a885d8e79` (run #541) a réussi intégralement : tests et build Rust, publication WinUI/.NET 11, service, agent, contrats IPC, invariants d'architecture, ressource PRI et génération du ZIP de diagnostic.
- Ajout de `Mods/ModLifecycleStore.cs` pour persister les préférences par identifiant dans `%LOCALAPPDATA%/CENTRUM/ModState/installed.json`, avec schéma versionné, validation des IDs, limite de taille, détection des doublons, écriture via fichier temporaire puis remplacement.
- Les états activé/désactivé sont des préférences de gestion uniquement : ils ne démarrent aucun processus, n'exécutent aucun entry point et ne chargent aucun module.
- La page Mods expose maintenant « Autoriser (état) » / « Mettre en pause » avec explication explicite de cette limite.
- Le retrait contrôle que le package est un dossier direct du répertoire géré, refuse les liens/reparse points dans l'arborescence et déplace le dossier vers `Mods/.removed` au lieu de supprimer définitivement ses fichiers.
- Le fichier d'état local et son dossier refusent également les reparse points.
- Ajout de contrôles statiques dans `scripts/Test-ModsArchitecture.ps1`.
- CI à vérifier sur le dernier HEAD après les ajouts du cycle de vie. Aucune activation réelle, exécution de mod, test runtime sur le PC utilisateur, signature éditeur ou sandbox n'est disponible à ce stade.


## 43. Premier moteur Tool déclaratif — 27/12/2026

- Ajout de `Mods/ModToolRunner.cs`, premier exécuteur limité pour les packages dont `executionModel = "tool"`.
- Contrat d'action JSON version 1 : un à trois objets `show_message` avec titre et message bornés. Les propriétés inconnues ou dupliquées, types d'action inconnus, tailles invalides et documents JSON non conformes sont refusés.
- Avant interprétation, le runner revalide le manifeste via ModCore, confirme l'identifiant et le modèle Tool, refuse les permissions non vides, vérifie que le point d'entrée reste dans le package, refuse les reparse points et recalcule SHA-256 du point d'entrée à partir des octets installés.
- L'interface n'affiche « Exécuter » que pour les modèles Tool et désactive la commande lorsque le package est en pause. L'autorisation persistante devient donc un vrai verrou pour cette action déclarative.
- Le mod `centrum.sample.diagnostic` a été transformé en premier mod Tool fonctionnel : après import et autorisation, son action `show_message` doit afficher un message de diagnostic dans CENTRUM.
- Aucun script PowerShell, exécutable, processus enfant, module natif, accès réseau ou injection de processus n'est chargé par ce runner.
- Les modèles StartupTask, ResidentProcess, WindowExtension et NativeProcessMod restent non exécutables. Le runner Tool ne constitue pas un sandbox général et son action unique doit rester strictement allowlistée.
- CI à contrôler sur le HEAD final après ajout du runner, de l'interface et des contrôles statiques. Aucun test runtime sur le PC utilisateur n'a été effectué.


## 44. Tests automatisés du runner Tool — 27/12/2026

- Ajout du projet autonome `ModToolRunner.Tests` ciblant .NET 11, qui compile le même fichier `Mods/ModToolRunner.cs` que l'application avec un stub de validation ModCore réservé aux tests.
- Cas couverts : action `show_message` valide, action inconnue refusée, point d'entrée modifié après installation (SHA-256), propriété JSON inconnue, traversal de chemin et permissions non vides.
- Le workflow Windows CI exécute maintenant ces tests avant les invariants d'architecture.
- Ces tests isolent la logique du runner ; le stub ne remplace pas les tests Rust ni une validation intégrée avec la DLL native. Le workflow principal publie aussi l'application et le cœur Rust séparément.
- Le mod de diagnostic utilise désormais ce modèle Tool déclaratif et le script de génération vérifie aussi l'empreinte SHA-256 des octets relus depuis le ZIP produit.
- Le dernier HEAD doit encore passer la CI avant de déclarer ces ajouts validés. Aucun test runtime sur le PC de l'utilisateur n'a été réalisé.


## 45. Projet de tests autonome et CI Tool — 27/12/2026

- Ajout de `ModToolRunner.Tests`, projet console .NET 11 qui compile le fichier réel `Mods/ModToolRunner.cs` avec un stub ModCore uniquement pour isoler la logique du runner.
- Tests automatisés : action `show_message` valide, action inconnue, point d'entrée altéré après installation, propriété JSON inconnue, traversal et permissions non vides.
- Le workflow exécute `dotnet run --project ModToolRunner.Tests/Centrum.ModToolRunner.Tests.csproj -c Release`.
- `Centrum.csproj` exclut explicitement les sources du projet de test afin que le stub ModCore et le programme de test ne soient pas compilés dans l'application WinUI.
- Le générateur du ZIP recalcule le SHA-256 du payload relu depuis l'archive finale.
- Le dernier HEAD et le nouveau workflow restent à valider par la CI. Les tests isolés utilisent un stub pour la validation de manifeste ; ils ne remplacent pas les tests Rust ni un essai d'intégration complet sur Windows.


## 46. Correction CI du runner Tool — 27/12/2026

- Le run #599 a confirmé les tests Rust et la compilation Rust Release, puis a échoué pendant la publication WinUI/.NET 11.
- Cause exacte : une ancienne ligne `actions.Children.Add(toggleButton)` subsistait après le déplacement de la déclaration du bouton dans la branche `if (isTool)`. Le compilateur signalait `CS0103` dans `MainWindow.xaml.cs`.
- La référence résiduelle a été supprimée dans le commit `a136608a516eecf790297d3949eca057f6970c18`.
- Nouveau run de validation : #606, URL `https://github.com/Ulai12/CENTRUM/actions/runs/52103966141`, encore en cours au moment de cette note. Ne pas annoncer le build final réussi avant son résultat.


## 47. Correction du test ModToolRunner — 27/12/2026

- Le run Windows #606 (52103966141) a confirmé les étapes Rust, publication WinUI/.NET 11, intégration de ModCore, compilation du service et de l'agent, puis tests IPC réussis.
- L'étape ModToolRunner.Tests a échoué car le nom ModToolRunner était résolu comme namespace dans le projet de test, et non comme le type statique Centrum.Mods.ModToolRunner.
- Correction appliquée dans ModToolRunner.Tests/Program.cs : les appels et le type ModToolAction utilisent maintenant le nom pleinement qualifié global::Centrum.Mods.ModToolRunner.
- Commit correctif : beb9bd16e3292b69396715118531da3bae83f41a.
- Le workflow du commit correctif doit encore être observé. Les tests du runner ne sont pas encore validés.
- Le run #606 était déclenché par une fusion de test de PR #13 ; cette note ne demande aucune action sur cette PR.


## 48. Identité officielle de l'éditeur — JULAI LABS (27/12/2026)

Décision confirmée par l'utilisateur :
- Éditeur / studio logiciel officiel : **JULAI LABS**.
- Produit : **CENTRUM**.
- Attribution produit : **A JULAI LABS product**.
- Copyright : **© 2026 JULAI LABS. All rights reserved.**
- Ne pas utiliser `Ulai12` comme nom d'éditeur dans les métadonnées Windows ; il reste le compte propriétaire du dépôt GitHub.

Standardisation appliquée sur `FRONTEND-iA` :
- Métadonnées Windows de l'application, du service Mods, de l'agent Mods et des contrats : Company/Authors = JULAI LABS ; Product = CENTRUM.
- Métadonnées de version informative alignées sur la version package existante.
- Métadonnées du crate Rust ModCore : auteur JULAI LABS.
- README et textes d'installation attribuent officiellement CENTRUM à JULAI LABS.
- Politique détaillée ajoutée dans `docs/PUBLISHER_IDENTITY.md`.

Important — signature numérique :
- Les métadonnées de société ne constituent PAS une signature Authenticode.
- Aucun certificat de signature ni secret CI n'est actuellement configuré ou revendiqué.
- Ne jamais annoncer un binaire « signé JULAI LABS » avant acquisition/validation d'un certificat de signature de code, stockage protégé de la clé et activation d'une étape CI de signature + horodatage + vérification.
- Ne jamais committer un certificat PFX, une clé privée ou un mot de passe.
- La mise en place Authenticode est une étape distincte, à planifier lorsque le certificat est disponible.

Versionnement :
- Ne pas changer à la légère le mapping historique Velopack (version publique `0.NNN` vers package `1.0.N`) : une migration de schéma peut être interprétée comme un downgrade par l'updater existant.
- Concevoir une migration SemVer complète avec compatibilité updater avant de modifier les tags ou la version des packages.
- La numérotation CI doit rester indépendante de la version produit.

Validation du contexte :
- Branche vérifiée : `FRONTEND-iA`.
- HEAD de départ : `eabb0a1a0a0c892f4bda1b1fb7d47c56b5bf0b85`.
- GitHub Actions build validation run #619 (ID `52105501487`) : **success** pour ce HEAD.
- Après les modifications d'identité, un nouveau run CI est requis ; ne pas confondre la réussite du run #619 avec la validation des nouveaux changements.

## 49. Versionnement SemVer et identité des builds — 27/12/2026

- Audit réalisé sur FRONTEND-iA : l'ancien schéma Velopack utilisait 0.NNN côté public et 1.0.N côté package ; l'application lit la version d'assembly pour l'affichage et utilise GithubSource avec prerelease=false.
- Le schéma public évolue vers SemVer MAJOR.MINOR.PATCH. Le pont Velopack est package major = public major + 1, en conservant MINOR et PATCH : 0.17.0 devient 1.17.0, tag v1.17.0.
- Le package 1.17.0 est supérieur au dernier package historique 1.0.17. Les anciens tags v1.0.N sont conservés ; le formateur comprend l'ancien mapping et le nouveau.
- L'application, le service Mods, l'agent Mods et ModContracts alignent leurs versions package sur 1.17.0. AssemblyVersion et FileVersion sont dérivées de Version.
- Les builds CI/release ajoutent une identité informative indépendante : +build.<run-number>.<attempt>.sha.<commit>. Cette métadonnée n'influence pas l'ordre des versions Velopack.
- Le workflow de release accepte une version publique SemVer stable et dérive le package/tag correspondant. Les anciennes releases ne sont pas réécrites.
- Les canaux alpha/beta/rc restent non activés : l'updater actuel interroge explicitement le flux stable.
- Documentation de référence : docs/VERSIONING.md. README mis à jour.
- Aucun tag, GitHub Release, PR ou merge n'est créé par cette modification. La CI doit encore valider les changements ; un test d'upgrade Velopack depuis le dernier installateur public reste requis avant de revendiquer la compatibilité runtime.
## 50. Manifeste de provenance des releases — 27/12/2026

- Le workflow de publication génère maintenant CENTRUM-release-manifest.json après Velopack : version publique, package, canal stable, build/run/attempt, commit, ref, workflow, cible Windows x64/.NET 11/WinUI 3.
- Chaque asset Velopack est listé avec taille en octets et SHA-256 calculé avant l'écriture du manifeste ; le manifeste est ajouté aux assets de la GitHub Release.
- Le manifeste améliore la traçabilité, mais ne remplace ni une signature Authenticode, ni une attestation de build signée, ni un test d'installation/mise à jour.
## 51. Ordre d'évaluation des métadonnées de version — 27/12/2026

- Le run de validation #647 a compilé et publié l'application WinUI, puis a révélé que ModService échouait avec CS7034 : la propriété AssemblyVersion était évaluée alors que Version n'était pas encore définie dans le PropertyGroup.
- Correction : Version est maintenant déclarée avant les propriétés AssemblyVersion/FileVersion/InformationalVersion dans ModService et ModAgent.
- Le run #647 est un run antérieur à cette correction et reste en échec ; le run #653 utilise également un commit antérieur à cette correction. Seul un run déclenché sur le HEAD corrigé pourra valider ce point.
- Ne pas annoncer le versionnement entièrement validé avant la conclusion du nouveau build et un test réel d'upgrade Velopack.
## 52. Validation automatisée du versionnement — 27/12/2026

- Ajout de scripts/Test-VersionMetadata.ps1 et branchement dans le workflow Build validation : les quatre projets (application, service, agent, contrats) doivent déclarer la même version SemVer stable et dériver AssemblyVersion/FileVersion de Version.
- Le parseur de version du workflow de release et le script de contrôle rejettent désormais les numéros SemVer avec zéros initiaux.
- Run CI #666 (ID 52108454091), déclenché sur le commit du workflow de validation, était encore en cours lors de cette mise à jour. Il inclut le correctif d'ordre des propriétés Version dans ModService/ModAgent.
- Les runs #647 et #653 portent sur des commits antérieurs à la correction de cet ordre et ne valident donc pas le HEAD corrigé. Le run #647 a échoué avec CS7034 sur la version d'assembly du service ; ce défaut a été corrigé.
- Le workflow de publication YAML a été réécrit puis corrigé pour les expressions GitHub Actions ; il n'a pas encore été exécuté sur une vraie publication. Ne pas lancer de release avant validation CI et revue du mapping.

## 53. Correction du validateur de métadonnées de version — 27/12/2026

- Le run CI #676 (ID `52109249680`) a échoué avant compilation : `scripts/Test-VersionMetadata.ps1` contenait une expression régulière mal fermée, une erreur de parsing PowerShell et un fragment de script dupliqué en fin de fichier.
- Le script a été entièrement nettoyé : expression régulière SemVer stable ancrée, contrôles cohérents des quatre projets, suppression du fragment dupliqué.
- Commit correctif sur `FRONTEND-iA` : `4d7d41200f19ff16e7663f278822b4534dacc185`.
- Nouveau run CI push #678 (ID `52110162356`) déclenché ; état encore en cours au moment de cette note. Ne pas annoncer le build validé avant sa conclusion.
- Aucun tag ni GitHub Release créé. Le test réel de migration Velopack depuis l'ancien installateur reste obligatoire avant publication.

## 54. Nettoyage des avertissements des tests ModContracts — 27/12/2026

- GitHub a signalé deux avertissements CS8794 dans `ModContracts.Tests/Program.cs` : les motifs relationnels sur les constantes `MaximumConcurrentClients` et `ClientResponseTimeoutSeconds` étaient toujours vrais à la compilation.
- Les assertions ont été conservées mais déplacées vers un helper `IsWithinRange(int value, int minimum, int maximum)`, afin de vérifier les bornes à l'exécution sans comparaison constante simplifiable par le compilateur.
- Commit : `ad80c4e4e4aa8d17cf41385dcbb279a8e5ca2367`, branche `FRONTEND-iA`.
- CI Build #682 (ID `52110990312`) déclenchée, en attente au moment de cette note. Ne pas annoncer les avertissements éliminés dans le build final avant vérification de ses annotations.
- Aucun tag ou release créé.


## 55. Portage des correctifs d'audit Mods F11/F12/F15/F16/F18 — 27/12/2026

- Le patch local Claude `093ae089` a été contrôlé et porté sur le HEAD distant courant de `FRONTEND-iA` (`b301e9dc87110019332e382c7302a8b4f3530a93`) ; aucun reset ni force-push.
- F11 : mutex nommé `Local\\CENTRUM.ModAgent.<sessionId>` détenu par l'agent ; le launcher ne parcourt plus les processus par nom.
- F12 : notification `agent.bye` avec connexion limitée à une seconde ; le heartbeat/expiration reste le mécanisme de secours.
- F15 : catalogue lu depuis `Mods/Catalog/*.json`, avec limites de taille/nombre, validation des champs, URL HTTPS, identifiant et modèle d'exécution ; JSON copié via `None Update` pour éviter un doublon d'élément SDK.
- F16 : `ModExecutionModel` enum et libellés d'affichage ; lecture JSON validée pour la valeur de l'enum.
- F18 : workflow release ramené à un seul job valide ; actions épinglées par SHA ; `target_commitish` utilise `${{ github.sha }}` ; `SHA256SUMS.txt` est généré après le manifeste et couvre les fichiers de release dont le manifeste.
- Limite : SHA-256 vérifie l'intégrité après publication, pas l'identité de l'éditeur. La signature Authenticode (F4) reste non configurée.
- Le schéma JSON n'a pas réintroduit les anciens champs `verification` (objet) et `requiresElevationToRun` ; leur retour est requis dans la phase A du schéma catalogue avant validation finale.
- Statut : code préparé pour CI ; tests build/Rust/contrats et tests runtime Windows T10 restent à exécuter. Aucun tag ou GitHub Release créé.


## 56. Préparation de la release CENTRUM 0.17.0 — 27/12/2026

- État GitHub vérifié : `main` pointe sur le merge commit `06779dd17e63e46b06ee7d270c993ac0013098bc`, issu de la PR #13 ; le build de validation associé (# run ID `52113498675`) est terminé avec succès et toutes ses étapes sont vertes.
- Dernière GitHub Release publiée observée : `v1.0.15` / affichage `0.015`. Aucun tag ni release `v1.17.0` n'existe à la vérification du 27/12/2026.
- Version publique prévue : `0.17.0`; package Velopack : `1.17.0`; tag prévu : `v1.17.0`. Les quatre projets principaux déclarent déjà `1.17.0`.
- Défaut découvert dans l'ancien workflow de release : contrairement au workflow de validation, il ne compilait pas Rust ModCore et ne copiait pas `centrum_mod_core.dll` dans `publish/native`, alors que le pont C# charge cette bibliothèque depuis ce chemin.
- Préparation sur `FRONTEND-iA` : ajout de l'installation Rust stable, tests cargo, tests de contrats IPC et du runner Tool, contrôle d'architecture, compilation de la DLL Rust, copie dans le package et vérification explicite de l'application, du service, de l'agent et de la DLL native.
- Les notes `docs/releases/0.017.md` sont révisées pour utiliser les versions SemVer correctes, décrire les fonctionnalités réellement présentes et expliciter les limites de sécurité et de validation Windows. Le workflow doit les utiliser comme corps de la GitHub Release.
- Limites toujours ouvertes : aucun certificat Authenticode, aucun test réel d'installation/mise à jour Velopack ou de cycle de vie SCM/multi-session sur Windows ; la fondation Mods ne doit pas être présentée comme un moteur de mods natifs complet.
- Aucun tag, GitHub Release ou merge n'est créé pendant cette préparation. Attendre le CI du nouveau HEAD et la validation Windows avant toute publication.


## 57. Protocole de validation Windows 0.17.0 — 27/12/2026

- Après fusion de la préparation release, la branche de travail `FRONTEND-iA` était en avance nulle et en retard de deux commits sur `main`. Synchronisation effectuée par avance rapide vers le commit `a57185727b64b7220dc7aaeba7380b72469fd545`, sans modification directe de `main`.
- Création de `docs/VALIDATION_WINDOWS_0.17.0.md` : prérequis, fiche système, scénarios bloquants P0 (installation propre, démarrage, service, agent, IPC, désinstallation, mise à niveau), robustesse P1, commandes de collecte de diagnostics en lecture seule et compte rendu.
- Le protocole rappelle que la CI ne remplace pas les essais Windows réels, qu'Authenticode n'est pas configuré et qu'aucun nettoyage manuel de service ne doit être tenté pour contourner un échec.
- Commit du protocole et correction des commandes PowerShell : consulter l'historique Git de `FRONTEND-iA` pour les SHAs exacts.
- Statut : protocole préparé, aucun test Windows réel exécuté par l'assistant. La release `v1.17.0` demeure bloquée jusqu'à réussite documentée des scénarios P0 et validation explicite avant publication. Aucun tag ni GitHub Release créé.

- Artefact de validation CI repéré pour démarrer les tests portables : run #52114803974, artefact `Centrum-validation-win-x64`, commit source `1ba2f46a9c33bf2bba61f2372253110980834ee1`, expiration annoncée le 03/01/2027. Il ne contient pas de Setup Velopack ; il ne permet donc pas de valider l'installation propre, l'upgrade ou la désinstallation via l'installateur. La documentation précise cette limite et l'empreinte SHA-256 de l'archive.


## 32. Compatibilité de l'installateur Mods avec Windows PowerShell 5.1 — 27/12/2026

- Retour utilisateur après installation de la version package 1.17.0 : les Mods ne fonctionnaient pas et le service Windows ne s'installait pas.
- Le journal réel `%ProgramData%\\CENTRUM\\Logs\\ModService-install.log` établit la cause : étape `CopyAndVerifyPayload`, exception PowerShell `[System.IO.Path] ne contient pas de méthode nommée GetRelativePath`, puis code de rollback 90.
- Cause racine : `ModServiceInstaller.cs` lance explicitement `powershell.exe` de Windows PowerShell 5.1. Son runtime .NET Framework ne fournit pas `System.IO.Path.GetRelativePath`, méthode utilisée par le script d'installation.
- Vérifications utilisateur : aucun service CENTRUM n'est enregistré ; les exécutables ModService/ModAgent et `native/centrum_mod_core.dll` existent bien dans `%LOCALAPPDATA%\\CENTRUM\\current`. Le problème observé est donc bien le script d'installation, pas l'absence de ces composants dans le package.
- Correctif sur `FRONTEND-iA` : remplacement de `Path.GetRelativePath` par `Get-SafeRelativePath`, qui canonicalise le chemin racine et le candidat, vérifie le préfixe avec `OrdinalIgnoreCase`, puis calcule le chemin relatif avec `Substring`. Cette approche reste compatible avec .NET Framework/Windows PowerShell 5.1 et empêche un fichier hors du dossier source d'être copié.
- Contrôles statiques ajoutés dans `scripts/Test-ModsArchitecture.ps1` pour exiger le helper et interdire le retour de `[IO.Path]::GetRelativePath(`.
- Commits : correctif installateur `12457627745b2fddad4758650cf21e7eca49f116` ; garde CI `71ea74fde4fbd13c90c324aac0ab7effefc90d87`.
- CI build validation run #706 / ID `52119084469` déclenché sur le commit de test ; état observé en cours, résultat final à vérifier.
- La version 1.17.0 déjà installée reste affectée : ce correctif n'est pas encore dans une release publique. Ne pas demander à l'utilisateur de réessayer le même installateur. Après CI, PR vers main puis nouvelle version corrective/release seulement avec accord explicite.
- Limite : ce correctif traite la cause du non-enregistrement du service. Le fonctionnement de bout en bout des Mods et le runtime du service doivent encore être testés sur Windows après installation d'un package corrigé. Ne pas annoncer l'ensemble du moteur Mods comme fonctionnel.


## 2026-12-29 — Mods, thèmes et menu de notification

Branche de travail : `FRONTEND-iA` uniquement.

### Modifications intégrées

- La fiche détaillée des mods utilise désormais une palette claire/sombre réactive au thème Windows, avec une hiérarchie plus lisible pour provenance, licence, exécution, permissions, compatibilité, capacités et notes techniques.
- Les cartes du catalogue Mods ont été réorganisées en deux zones (informations puis actions), avec textes multilignes et adaptation de la zone d'actions aux largeurs compactes.
- Le catalogue et les packages installés sont reconstruits lors d'un changement de thème afin de ne pas conserver les anciens pinceaux clair/sombre.
- Le compteur de fenêtres centrées a été déplacé dans l'icône du bouton Paramètres de la navigation, pour rester visible en mode compact.
- Les crédits mentionnent désormais ModCore Rust et les dépendances Serde, Serde JSON, SHA-2 et zip, avec leurs dépôts upstream. Les liens restent des références de projet ; vérifier les notices exactes avant toute redistribution.
- La boîte de mise à jour distingue la version publique affichée (ex. `0.17.0`) de la version package GitHub/Velopack (ex. `1.17.0`). Le décalage est le mapping SemVer prévu dans `docs/VERSIONING.md`, pas une seconde version de l'application.
- Le menu de zone de notification Win32 a été remplacé par une petite fenêtre WinUI native, ancrée près du pointeur, sans bouton de barre des tâches, avec actions de centrage, bascule automatique, ouverture et fermeture de CENTRUM.

### Limites à conserver clairement

- `ModService` et `ModAgent` sont bien des processus distincts distribués avec l'application, mais le protocole actuel couvre principalement l'état du service et le heartbeat des agents. Ne pas présenter cette fondation comme un gestionnaire complet de cycle de vie des mods.
- Le moteur ne doit pas charger ou exécuter arbitrairement des binaires tiers. Toute extension du cycle de vie doit conserver une liste d'opérations autorisées, l'isolation par session, la validation des manifestes et une séparation stricte entre service privilégié et agent utilisateur.
- Les fiches détaillées concernent le catalogue connu ; une fiche dédiée aux packages importés hors catalogue reste une amélioration distincte.
- La version GitHub existante `v1.17.0` désigne le package. Le titre historique de cette release peut encore afficher `1.17.0`, tandis que le numéro public de l'application est `0.17.0`.

### Validation

- Commits de cette passe : `1b6d89c`, `68b4bec`, `4087047`, `ba1dbe7` (et correctifs intermédiaires associés).
- Le build GitHub Actions du dernier commit doit être vérifié avant de considérer cette passe comme validée. Les échecs des premiers commits de la série provenaient d'un placeholder XAML malformé, corrigé ensuite ; ne pas les confondre avec l'état du dernier commit.
- Aucun tag ni release n'a été créé dans cette passe.


## 2026-12-29 — Validation CI et raccourcis du menu de notification

- Le workflow GitHub Actions **#721** sur `FRONTEND-iA` a réussi pour le commit `4cda7b1` : build WinUI 3 x64 et contrôles du pipeline terminés sans échec.
- Le menu de notification gagne des raccourcis directs vers **CENTRUM Mods** et **Paramètres**, en complément des commandes de centrage existantes.
- Les raccourcis restaurent d'abord la fenêtre principale, puis sélectionnent la page via son `Tag` de navigation ; ils ne dépendent pas d'indices fragiles dans les collections NavigationView.
- La hauteur du flyout est ajustée pour accueillir les deux commandes supplémentaires.
- Validation à refaire sur le commit de cette modification : build CI, test d'ouverture du flyout, activation des deux raccourcis, vérification de la fermeture automatique et des limites d'écran.
- Aucun tag ni release créé.


## 2026-12-29 — Synchronisation du thème des fenêtres secondaires

- Les fiches détaillées Mods et le menu de notification reçoivent désormais le thème choisi dans les paramètres de CENTRUM au moment de leur création.
- `ApplyRequestedTheme` propage également les changements de thème aux fiches Mods déjà ouvertes et au menu de notification actuellement visible.
- Cette synchronisation évite que les fenêtres secondaires restent calées sur le thème Windows alors que l'application principale utilise un thème explicite différent.
- Validation attendue : build WinUI 3 x64, puis essais en thèmes Sombre, Clair et Automatique, y compris lors d'un changement de thème avec une fiche Mods déjà ouverte.


## 2026-12-29 — Recherche Mods et validation de la synchronisation du thème

- La recherche du catalogue couvre maintenant l'identifiant, le nom, le résumé, la description, l'éditeur, la version, la licence, le modèle d'exécution, les capacités et les notes techniques.
- La frappe et le changement de tri reconstruisent uniquement le catalogue ; le rafraîchissement des packages installés reste réservé aux reconstructions complètes afin d'éviter des accès disque inutiles.
- Suppression d'une auto-affectation sans effet de `ModPackageStatusText` qui n'apportait aucune conservation d'état.
- La fiche détaillée s'appuie sur les champs effectivement présents dans `ModManifest` : provenance, version, dépôt/release upstream, licence, distribution, modèle d'exécution, permissions, compatibilité, vérification, capacités et notes techniques. Aucun statut de signature ou hash n'est inventé.
- La branche `FRONTEND-iA` reste la seule branche de travail. Le commit de synchronisation du thème `d498650` a un workflow en cours au moment de cette note ; le résultat final doit être vérifié avant validation.
- Le run précédent du commit `28971513` a échoué sur des références à `Window.RequestedTheme` dans l'ancien état du code ; le correctif `d498650` remplace ces références par `SetRequestedTheme` sur les racines visuelles. Ce run historique ne constitue pas le résultat du HEAD actuel.
- Aucun tag, release ou merge n'est créé dans cette passe.


## 2026-12-29 — Réparation du contrôle CI Mods

- Le workflow échouait dans le script d'invariants, pas dans la compilation WinUI ni dans les tests Rust/IPC/Tool.
- Le contrôle statique attendait encore l'ancien parcours `manifests`, alors que le catalogue filtré parcourt désormais `visible` après recherche et tri.
- Mise à jour du test d'architecture pour vérifier le parcours effectif du catalogue filtré.
- Les résultats CI doivent être relus sur le nouveau commit ; aucune release ni fusion n'est effectuée.


## 2026-12-29 — Durcissement de l'affichage des fiches Mods

- Vérification du catalogue actuel : un manifeste JSON est présent (drag-drop-normalizer.json) et ses URL source, release et licence sont des URL HTTPS absolues.
- La validation du catalogue impose déjà des URL HTTPS obligatoires. La fiche détaillée ajoute néanmoins une défense locale : les liens de dépôt, release et licence ne sont créés que si leur URI est absolue et en HTTPS.
- Le lien de licence devient une action directe plutôt qu'une simple URL affichée en texte.
- Les lignes de métadonnées vides ou composées d'espaces ne sont plus rendues, afin d'éviter des rangées sans valeur si un manifeste est construit par un autre chemin.
- La CI du commit 35bd84d a réussi : build WinUI 3 x64, cœur Rust, service, agent, contrats IPC, runner Tool, invariants d'architecture, scripts PowerShell et intégration package.
- Cette validation CI ne remplace pas un essai interactif sur Windows ; les fenêtres secondaires doivent encore être vérifiées en thèmes clair/sombre et sur écran compact.
- Aucun tag, release ou merge créé.


## 2026-12-29 — Audit complémentaire du canal ModService / ModAgent

- Le workflow Build validation #730 (run ID `52483781340`) a réussi sur le commit `1832a9f8943e6980eefc5604197515ea44b8155d` : compilation WinUI x64, ModCore Rust, service, agent, tests de contrats IPC, runner Tool, invariants d'architecture, scripts PowerShell et intégration package sont verts.
- Revue statique du cycle service/agent : le service utilise un canal nommé local avec ACL explicite, refuse les clients distants, borne les messages, le nombre de clients et les requêtes, compare PID/session aux identifiants du canal, et expire les heartbeats inactifs. L'agent vérifie le chemin absolu du binaire service avant d'envoyer ses messages.
- Point de durcissement restant : `IsTrustedAgentProcess` dans `ModService/Program.cs` valide actuellement le nom de fichier `CENTRUM.ModAgent.exe` et la session Windows, mais pas le chemin absolu ni l'identité de signature du binaire. Un autre exécutable renommé pourrait donc satisfaire ce contrôle de présence. Le canal n'expose actuellement aucune commande privilégiée d'exécution, mais ce contrôle est insuffisant comme frontière de confiance pour de futures commandes Mods.
- La correction doit être conçue avant d'ajouter des commandes : définir une identité agent vérifiable et compatible avec les installations multi-utilisateurs/Velopack (chemin attendu fiable, identité utilisateur/session et/ou signature Authenticode), puis couvrir les cas positifs et négatifs par tests. Ne pas simplement coder en dur un chemin AppData unique dans le service LocalService.
- Autre limite : les tests CI sont principalement compilation et tests de contrats/architecture ; ils ne prouvent pas le cycle réel SCM, les ACL sous LocalService, le multi-session, le redémarrage/upgrade ou la désinstallation sur Windows. Le protocole `docs/VALIDATION_WINDOWS_0.17.0.md` reste nécessaire.
- Aucun changement de code service/agent n'a été effectué pendant cet audit ; aucune release, PR ou fusion créée.


## 2026-12-29 — Drain contrôlé des connexions IPC à l'arrêt

- Le run CI `52484279785` du commit documentaire `b6e303f` a été observé en cours d'exécution ; le résultat final doit être confirmé séparément.
- Audit du cycle SCM : le serveur IPC lançait les handlers clients en fire-and-forget et pouvait signaler `Stopped` avant que tous les handlers aient terminé leur fermeture.
- Le service suit maintenant les tâches IPC actives dans un `ConcurrentDictionary`, retire les entrées à leur terminaison et attend les handlers restants après l'arrêt du serveur, avec une limite de cinq secondes et journalisation d'un dépassement/incident.
- Le test statique d'architecture vérifie l'enregistrement des handlers et le drain à l'arrêt. Le README du service documente le comportement.
- Cette modification n'authentifie pas cryptographiquement l'agent. Le dépôt ne configure pas actuellement de signature Authenticode dans le workflow de release ; renforcer l'identité cryptographique exige une chaîne de signature/certificat configurée. Ne pas prétendre que le nom de fichier ou le chemin constitue une authentification forte.
- Les scénarios SCM/IPC réels restent à exécuter sur Windows ; la compilation CI ne prouve pas le comportement réel de l'arrêt du service.
- Aucun tag, release ou merge créé.


## 2026-12-29 — Restauration SCM au rollback et limites du callback Velopack

- Le rollback de l'installation du service capture maintenant le chemin binaire SCM, le mode de démarrage, le compte, le nom affiché, la description et le paramètre DelayedAutoStart avant de modifier le service.
- En cas d'échec après le début du remplacement, le rollback restaure le payload précédent puis réapplique les paramètres SCM capturés avant de rétablir l'état initial Running/Paused. Une restauration incomplète produit désormais le code distinct 91 ; le code 90 signifie que le rollback s'est terminé sans erreur de restauration détectée.
- Le rétablissement de l'état Running/Paused est maintenant vérifié, y compris lorsque le service était déjà en pause avant l'échec ; l'échec de suppression d'un service nouvellement créé est également détecté.
- L'arrêt de l'agent dans le callback de désinstallation est borné à cinq secondes ; le script élevé dispose d'un budget de vingt secondes pour rester dans la fenêtre maximale de trente secondes du callback Velopack.
- Limite importante confirmée par la documentation Velopack : le callback `OnBeforeUninstallFastCallback` ne peut pas annuler l'opération de désinstallation. Un refus UAC ou un échec du nettoyage peut donc laisser le service/fichiers ProgramData présents alors que l'application est supprimée. Le journal temporaire indique explicitement `UNINSTALL_INCOMPLETE`.
- La CI peut vérifier la compilation et la syntaxe PowerShell, mais ne valide pas la restauration réelle de paramètres SCM, le comportement UAC ni la désinstallation sur Windows. P0-07 et P1-01 restent bloquants pour déclarer ce parcours fiable.
- Référence officielle : https://docs.velopack.io/integrating/hooks (FastCallback : 30 secondes, aucun mécanisme de cancellation).
- Aucun tag, release ou merge créé.


## 2026-12-29 — Callback de désinstallation Velopack rendu non interactif

- Le run CI 52485592478 du commit d1a5449 échouait à l'analyse PowerShell : deux messages de rollback contenaient des apostrophes typographiques dans des chaînes délimitées par apostrophes simples. Les chaînes ont été passées en guillemets doubles ; le contrôle CI des scripts embarqués détecte ce type de régression.
- Le callback OnBeforeUninstallFastCallback n'ouvre désormais plus de demande UAC : le script de nettoyage est lancé sans Verb=runas, sans fenêtre, avec redirection des sorties et un délai de 18 secondes.
- Cette correction respecte le contrat non interactif du FastCallback, mais ne résout pas à elle seule le retrait du service système lorsque Velopack lance le callback avec un jeton utilisateur standard. L'échec de droits est consigné en UNINSTALL_INCOMPLETE ; le service peut rester présent.
- Le Setup Velopack standard est per-user, tandis que ModService est un service système. Une suppression fiable exige une étape de désinstallation réellement élevée ou une refonte de cette frontière. Le MSI Velopack ne doit pas être considéré comme une solution sans vérification : les hooks MSI per-machine peuvent également s'exécuter sans élévation.
- Le workflow actuel ne produit pas de MSI ni de custom action privilégiée. P0-07 reste bloquant ; aucune release, aucun tag ni merge.


## 2026-12-29 — Désinstallation autonome du service pour le callback Velopack

- CI précédente confirmée : le run Build validation #735 (ID 52486330664) sur a7763da est terminé avec success.
- Le FastCallback Velopack ne peut ni afficher une UI ni demander une élévation ; le service Windows système ne doit donc pas dépendre d'un script runas pendant ce callback.
- Le protocole IPC accepte désormais service.uninstall. Le service vérifie le SID réel du client via NamedPipeServerStream.RunAsClient et le compare au SID propriétaire enregistré dans ProgramData. Il marque sa propre entrée SCM pour suppression avec OpenService(..., DELETE), puis signale son arrêt.
- Le script d'installation élevé configure SERVICE_SID_TYPE_UNRESTRICTED et ajoute au DACL SCM une ACE limitée à DELETE pour le SID virtuel du service. Le droit n'est pas accordé au groupe Users ni au compte générique LocalService.
- Le propriétaire initial est conservé lors des mises à jour dans .centrum-install-owner. Sur le payload ProgramData, il reçoit lecture + suppression (DELETE/DELETE_CHILD) mais pas écriture ; le binaire reste non modifiable par le propriétaire depuis son compte utilisateur.
- Le callback Velopack envoie la demande IPC, attend la sortie du processus, vérifie que l'entrée SCM a disparu, valide le marqueur, le SID propriétaire et l'absence de reparse points, puis supprime le payload. Aucun UAC, aucun script PowerShell externe.
- Les installations antérieures à cette migration doivent d'abord faire installer/mettre à jour le service par le mécanisme Mods pour recevoir le fichier SID propriétaire et les ACL dédiées. Sinon, l'opération échoue de façon sûre et le log indique UNINSTALL_INCOMPLETE.
- CI à lancer sur ce commit ; les tests réels restent impératifs : SID du service dans le jeton LocalService, droit SCM DELETE, impersonation pipe avec utilisateur propriétaire/non propriétaire, suppression différée de l'entrée SCM, suppression NTFS avec ACL Delete-only, migration d'une installation précédente et refus sûr en cas d'échec. P0-07 reste bloquant jusqu'à ces tests.
- Référence Velopack : https://docs.velopack.io/integrating/hooks — le callback ne peut ni afficher d'UI ni annuler la désinstallation et reste borné à 30 secondes.
- Aucun tag, release ou merge créé.

- Durcissement complémentaire : le SID propriétaire est capturé dans le processus CENTRUM avant l'élévation UAC puis transmis au script élevé ; on ne déduit pas le propriétaire du compte éventuellement saisi dans la boîte UAC. Une mise à jour est refusée si le SID du compte appelant diffère du propriétaire déjà enregistré, afin d'éviter qu'un autre utilisateur prenne le contrôle du service global.
- Le contrôle d'absence SCM est conservateur : seul le code Win32 1060 est interprété comme « service absent » ; délai, erreur d'accès ou autre code laisse le service en état incertain et bloque la suppression du payload.


## 2026-12-29 — Correction du contrôle de syntaxe PowerShell après refonte Velopack

- Le run CI Build validation #745 (ID `52488609961`) a compilé l'application WinUI x64, le service et l'agent Mods ; les tests Rust, IPC, Tool et invariants d'architecture ont réussi.
- L'unique échec provenait d'un contrôle CI obsolète : il attendait deux scripts PowerShell interpolés dans `ModServiceInstaller.cs`, alors que la refonte du callback Velopack a supprimé le script de désinstallation externe et conservé un seul script embarqué d'installation. Le script de récupération MSI reste vérifié séparément depuis `scripts/Remove-CentrumModService.ps1`.
- Le workflow vérifie désormais exactement un script embarqué d'installation et le script de récupération externe. Ce changement ajuste le test au nouvel agencement ; il ne modifie pas le code d'installation ou de désinstallation.
- Le nouveau run CI doit confirmer la correction. Les tests SCM, ACL, SID, Named Pipe et désinstallation restent à réaliser sur Windows réel.
- Aucun tag, release ou merge créé.


## 2026-12-29 — Récupération contrôlée d'un service Mods arrêté à la désinstallation

- Le workflow Build validation #746 (run ID `52490466671`) a réussi sur le commit `e44bc9185dc3834bc656058043f594fa0ba206f4` ; compilation WinUI x64, service, agent, tests et contrôles d'architecture sont terminés avec succès.
- Le callback Velopack peut désormais traiter le cas d'un service arrêté, mais uniquement après validation du marqueur CENTRUM, du SID propriétaire courant, de la présence du binaire et de l'absence de points de réanalyse.
- Le script d'installation accorde au seul SID propriétaire le droit SCM START (`RP`) ; le SID virtuel du service conserve le droit DELETE (`SD`). Aucun droit STOP, CHANGE_CONFIG ou écriture sur le binaire n'est ajouté au propriétaire.
- Le callback interroge l'état SCM via API Win32. Il démarre seulement l'état Stopped, attend un état StartPending/Running dans une fenêtre de quatre secondes, puis utilise l'IPC propriétaire authentifié pour demander l'auto-suppression. Un service StopPending, désactivé, inaccessible ou non prêt est laissé intact.
- Budgets resserrés : arrêt agent 5 s, démarrage SCM 4 s, IPC 6 s, attente de suppression 8 s. Ces délais gardent une marge théorique sous les 30 secondes du FastCallback, mais les appels SCM et l'I/O doivent encore être mesurés sur Windows réel.
- Le script d'architecture vérifie le démarrage conditionnel, le contrôle propriétaire préalable et la limitation des droits SCM.
- Risques non couverts par CI : interprétation effective de l'ACE RP pour un SID utilisateur standard, démarrage du service depuis un callback Velopack non élevé, délais SCM sur machine lente, pipe prêt après démarrage et suppression différée de l'entrée SCM. Exécuter les scénarios Windows de `docs/VALIDATION_WINDOWS_0.17.0.md` avant toute release.
- Aucun tag, release, PR ou merge créé.


## 2026-12-29 — Tolérance au délai de disponibilité du pipe IPC

- Après démarrage SCM, l'état `RUNNING` peut précéder de peu l'ouverture effective du listener IPC. Le client de désinstallation réessaie maintenant la connexion avec de nouveaux handles pendant 5,5 secondes maximum, dans le timeout global de six secondes.
- La vérification du processus serveur (chemin exact du binaire) reste obligatoire avant l'envoi de `service.uninstall`. Les retries ne rejouent jamais une commande après connexion.
- Les tests d'architecture vérifient la présence du retry et son budget. Le workflow CI doit confirmer la compilation ; le comportement de timing reste à tester sur Windows réel.


## 2026-12-29 — Refonte catalogue Mods et cohérence des modales

Branche : `FRONTEND-iA` uniquement. Aucun tag ni release créé.

### Modifications
- Catalogue Mods converti en grille adaptative à une ou deux colonnes selon la largeur disponible, avec cartes alignées, métadonnées lisibles, résumé limité et état vide explicite.
- Le recalcul de la grille est déclenché par le redimensionnement de la zone de page ; le catalogue est également reconstruit au changement de thème.
- Toutes les boîtes de dialogue natives utilisées par MainWindow passent par `ShowThemedDialogAsync`, qui impose le thème choisi dans CENTRUM et applique une surface, un texte et une bordure cohérents.
- `UpdateCenterDialog` applique sa propre palette claire/sombre et écoute `ActualThemeChanged`.
- `ModDetailsWindow` utilise une vraie surface de page adaptée au thème au lieu de laisser le fond entièrement transparent ; les cartes et textes suivent le thème demandé.
- Le catalogue conserve la recherche, le tri, les métadonnées de provenance et les liens vers les fiches détaillées.

### Commits
- `93de4dd1` — grille adaptative Mods et premières corrections de thème.
- `a4937116` — palette commune pour les modales.
- `c5002031` — suppression d'un recalcul redondant pendant les changements de layout.

### Limites fonctionnelles
- Le service Windows et l'agent de session existent, mais ne constituent pas encore un runtime général pour tous les modèles d'extensions.
- Le modèle Tool reste volontairement limité à une liste d'actions déclaratives ; ne pas charger arbitrairement de DLL ou d'exécutables tiers.
- Mise à jour/rollback des packages, restauration depuis quarantaine, signatures Authenticode, authentification cryptographique de l'agent et tests d'intégration Windows réels restent distincts de cette passe UI.
- Le menu de notification et le badge de compteur doivent encore être validés visuellement sur une session Windows réelle.
- Le workflow du commit final `c5002031` doit être vert avant installation ou publication.


## 2026-12-29 — Correctif CI, modales globales et badge de navigation

- Le workflow 52504369090 a révélé que le contrôle d'architecture cherchait l'ancien parcours `foreach (ModManifest manifest in visible)`, alors que le catalogue responsive itère désormais sur la collection filtrée/triée `items`. Le test a été aligné sur le code actuel, sans supprimer l'invariant.
- Les ContentDialogs de MainWindow (retrait de package, confirmations, sauvegarde, raccourcis et centre de mise à jour) utilisent désormais `ShowThemedDialogAsync`. Le seul appel direct restant est à l'intérieur de cette méthode d'abstraction.
- Le compteur dans la navigation Paramètres utilise le contrôle natif WinUI `NavigationViewItem.InfoBadge` plutôt qu'une grille personnalisée dans le contenu de l'élément. Cela permet le placement natif en mode panneau développé et compact.
- Les invariants CI vérifient maintenant le conteneur InfoBadge et la liaison du compteur.
- Les crédits XAML comprennent déjà .NET 11, Windows App SDK / WinUI 3, Velopack, Rust, Serde, Serde JSON, SHA-2 et zip ; aucune entité tierce supplémentaire n'a été ajoutée sans dépendance correspondante.
- Le mapping de version est intentionnel : SemVer publique `0.17.0` ↔ package Velopack `1.17.0`. La version affichée doit être `0.17.0`, tandis que la version technique du package reste `1.17.0`. Ne pas supprimer ce pont historique.
- La fondation service/agent est présente, mais l'agent actuel envoie un heartbeat et le runner Tool n'autorise que des actions déclaratives `show_message`. Aucun exécutable tiers ni module natif n'est chargé. La gestion complète d'extensions résidentes ou natives n'est pas déclarée terminée.


## 2027-01-01 — Compilateur autonome, journal des versions et localisation FR/EN

- Branche de travail : `FRONTEND-iA`.
- HEAD observé après cette passe : `ab3c831821087e202441d05465cbceedb2358445`.
- Aucun changement volontaire sur `main`.
- Le PR #17 avait déjà été fusionné dans `main` avant cette intervention ; les changements de cette passe ont été écrits directement sur `FRONTEND-iA`.

### Compilateur C++ autonome
- `Mods/ModCodeCompiler.cs` recherche désormais en priorité `Tools/Compiler/bin/clang++.exe` sous le répertoire de l'application.
- Le compilateur embarqué est identifié comme `CENTRUM C++ Compiler (LLVM-MinGW)` et utilise la cible Windows x64 GNU.
- Les toolchains Windhawk, LLVM, MinGW et MSVC restent des solutions de repli.
- `.github/workflows/build.yml` et `.github/workflows/release.yml` téléchargent LLVM-MinGW UCRT x64 version `20261215`, vérifient le SHA-256 attendu `3a8a99a53ba23f48e8f9c41214e3170a97aeb1b0b7d9dd2eb4e2c514669a2797`, copient la toolchain dans `Tools/Compiler` et lancent un test de compilation DLL x64.
- L'archive est volumineuse (environ 191 MB). La taille finale du package Velopack et l'impact sur les mises à jour doivent être mesurés.
- La validation GitHub Actions du commit `35b089d91d140e6232939194b620d0a902527f2f` était encore en cours lors de la dernière vérification ; l'étape de publication .NET était en cours et le test du compilateur intégré n'avait pas encore été atteint. Ne pas déclarer le compilateur validé avant le résultat final du workflow.

### Journal des modifications
- Ajout d'une entrée de navigation `changelog` et d'une page dédiée dans `MainWindow.xaml`.
- La page affiche les principaux changements de la version 0.17.0 et renvoie vers les notes détaillées.
- Ajout de `docs/releases/0.018.md` comme document de préparation, explicitement non publiable avant les validations restantes.
- Le workflow de release choisit désormais le fichier de notes selon la version publique (par exemple 0.18.0 → `docs/releases/0.018.md`).

### Localisation
- Ajout de `LanguageSelector` dans les paramètres, avec français et anglais.
- Le choix est conservé dans `%LOCALAPPDATA%\\Centrum\\language.txt`.
- Ajout de `LocalizationService.cs` et d'une première couverture des textes statiques XAML, y compris navigation, tableau de bord, règles, paramètres, mods, crédits et journal.
- La localisation est réappliquée après la navigation pour couvrir les éléments dynamiques ajoutés aux pages.
- Limite connue : les textes dynamiques générés dans les boîtes de dialogue, les messages d'état et certaines fenêtres secondaires ne sont pas encore intégralement localisés. Ne pas annoncer une couverture totale tant que ces cas ne sont pas traités et testés.
- Une vérification statique des libellés XAML a trouvé 227 valeurs distinctes, dont les noms propres, nombres et termes techniques qui restent volontairement inchangés ; les libellés visibles principaux sont couverts par le dictionnaire.

### Commits notables
- `45aa281d560861f9ce2e41d02888ce4810945ee6` — détection et invocation du compilateur CENTRUM embarqué.
- `e3e50b3a47f36a6c06b9aebdbe2418f3f3f48968` — toolchain intégrée au build de validation.
- `86f6869be3ff6289c1282a941e842c2fcadb315c` — toolchain intégrée au workflow de release.
- `505f10f54dec287926d0f8689e0922ee5cc79bc5` / `3043de85c4115808130dd0e0a3c331858d30bfff` — page Change Log et navigation.
- `bb622ccbfbd8bba735af3896ac26bab35b60e0e1` / `6ae03e74919049fe4c23978b46d52e465c285d27` / `b2477fec8e9a1fbf65fce1696f3b448ac99f69b4` — sélecteur de langue et première couche de localisation.
- `36b8b80ad665e2156f4f08db7a38de5cd5123343` / `ba8b10c59c1209f5354cf744406a08fa089738bf` / `ab3c831821087e202441d05465cbceedb2358445` — extension du dictionnaire, traduction des infobulles et réapplication après navigation.

### À faire avant livraison
- Attendre le résultat du dernier build GitHub Actions de `FRONTEND-iA` et corriger toute erreur.
- Vérifier que le package de validation contient `Tools/Compiler/bin/clang++.exe` et que le smoke test DLL x64 réussit.
- Tester sur Windows réel avec Windhawk absent, puis vérifier la compilation d'un mod de test et le chargement prévu par le runtime CENTRUM.
- Compléter les traductions des dialogues, messages dynamiques et fenêtres secondaires ; vérifier le changement de langue et sa persistance après redémarrage.
- Tester la page Change Log et la navigation en mode compact et développé.
- Ne pas publier de release tant que les validations Windows réelles et la taille finale du package ne sont pas confirmées.
