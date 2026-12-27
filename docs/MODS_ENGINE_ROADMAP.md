# CENTRUM Mods — refonte du moteur (cible Windhawk)

> Document de conception. Il ne signifie pas que le moteur natif ou le cycle de vie complet sont déjà implémentés.
> Branche de travail : `FRONTEND-iA`. Base vérifiée : `fd3ce1323aa15eff2bd6f5ebd508d001045cd92d`.

## 1. Diagnostic vérifié

L'implémentation actuelle est une fondation de supervision, pas encore un moteur de mods fonctionnel :

- `ModCatalog.All` est une collection C# statique contenant une fiche d'exemple.
- `ModManifest` décrit les extensions, mais ne définit pas encore un contrat d'exécution versionné et validé.
- `ModService` expose un canal IPC, vérifie les agents et reçoit les heartbeats ; il n'installe, ne compile et n'exécute aucun mod.
- `ModAgent` vérifie le service et envoie un heartbeat ; son README confirme qu'il ne télécharge, n'installe ni n'exécute de mod.
- La page Mods affiche des fiches et des détails. Elle n'est pas reliée à un gestionnaire d'installation/activation/désactivation.
- Le rapport `docs/MODS_AUDIT_REMEDIATION.md` confirme que le cycle de vie et les tests d'intégration Windows restent ouverts.

Il faut donc créer le véritable pipeline de mods plutôt que tenter de corriger uniquement le service existant.

## 2. Architecture technologique cible

| Couche | Technologie | Responsabilités |
|---|---|---|
| Interface | C# / WinUI 3 | Catalogue, fiches, paramètres, activité, commandes utilisateur |
| Orchestration Windows | .NET 11 | Service SCM, agent de session, IPC, intégration Windows et mises à jour de l'application |
| Cœur de gestion | Rust | Manifestes, validation, versions, catalogue, dépendances, empreintes, installation transactionnelle, rollback, état et API |
| Runtime natif | C++ | ABI des extensions, SDK, adaptateurs Windows et modules chargés dans le processus cible |
| Compilation des mods | Clang/LLVM + C++ | Compilation des sources natives vers les architectures prises en charge |

Ne pas réécrire l'interface WinUI 3 en Rust. Rust doit être une bibliothèque/cœur métier réutilisable (et éventuellement un CLI), pas une couche ajoutée uniquement pour afficher un langage supplémentaire.

## 3. Modèles d'extensions

CENTRUM doit distinguer explicitement les types suivants :

1. **Tool** : processus autonome, sans injection dans une autre application.
2. **StartupTask** : action ponctuelle et terminée après exécution.
3. **ResidentProcess** : processus utilisateur persistant, supervisé par l'agent.
4. **WindowExtension** : extension liée à une fenêtre ou à un processus cible.
5. **NativeProcessMod** : module C++ chargé dans le processus explicitement ciblé, avec ABI et version du runtime compatibles.

Un mod ne doit jamais être maintenu artificiellement en vie si son modèle est ponctuel. Le service Windows ne doit jamais charger des extensions natives tierces dans son propre processus.

## 4. Contrat de package

Chaque extension installable doit avoir un manifeste versionné et validé, comprenant au minimum :

- identifiant stable, nom, éditeur, version SemVer et version du schéma ;
- description, licence, URL source et provenance ;
- modèle d'exécution et point d'entrée ;
- architectures et versions Windows supportées ;
- processus inclus/exclus avec règles explicites ;
- dépendances et versions minimales du runtime ;
- capacités/permissions demandées ;
- empreintes SHA-256 des fichiers et métadonnées de signature ;
- paramètres typés et valeurs par défaut ;
- politique de mise à jour et compatibilité.

Les valeurs déclarées par l'auteur doivent rester distinctes des validations réellement effectuées par CENTRUM. Une empreinte calculée après téléchargement ne prouve pas à elle seule l'authenticité de l'éditeur.

## 5. Rôles des composants

### Rust — Centrum.ModCore

- parser et valider le manifeste ;
- vérifier les identifiants, versions, architectures, dépendances et permissions ;
- vérifier l'intégrité des archives et fichiers ;
- maintenir un état persistant unique : Available, Downloading, Installed, Compiling, Ready, Enabled, Disabled, Failed, Updating, Removing ;
- réaliser les installations et mises à jour transactionnelles ;
- conserver une sauvegarde pour rollback ;
- exposer une API stable au front-end C# et au service .NET ;
- fournir un CLI de diagnostic/maintenance si utile.

### C++ — Centrum.ModEngine

- définir une ABI native versionnée ;
- exposer un SDK stable aux auteurs de mods ;
- vérifier l'architecture et la compatibilité avant chargement ;
- gérer les callbacks de cycle de vie et les erreurs d'initialisation ;
- isoler les modules par processus cible, sans exécution dans le service privilégié ;
- désactiver un module incompatible et produire des diagnostics exploitables.

Le runtime natif est une frontière de confiance : un module chargé dans un processus hérite des privilèges de ce processus et peut le faire planter. La validation de provenance, l'accord explicite de l'utilisateur, les listes de processus ciblés et les mécanismes de récupération sont obligatoires. Une DLL native dans un processus tiers ne peut pas être présentée comme « sandboxée » simplement parce que le gestionnaire est écrit en Rust.

### .NET — Service et agent

- le service conserve les opérations SCM et la supervision ;
- l'agent reste dans la session interactive ;
- IPC versionné, authentifié autant que possible, borné et auditable ;
- seules des commandes nommées et autorisées sont acceptées ;
- les mods ne reçoivent jamais automatiquement les privilèges LocalService ou administrateur.

## 6. Séquence de réalisation

### Phase A — Contrats et gestionnaire
- formaliser le schéma de manifeste et les enums ;
- créer le workspace Rust et son API ;
- remplacer le catalogue statique par un catalogue validé et un état installé persistant ;
- implémenter installation, activation, désactivation, mise à jour, suppression et rollback pour les mods Tool/StartupTask ;
- brancher la page Mods sur ces vraies opérations.

### Phase B — Runtime isolé
- créer un premier mod de démonstration non privilégié ;
- exécuter Tool et ResidentProcess dans des processus utilisateur séparés ;
- ajouter logs, crash recovery, limites de ressources et tests de cycle de vie ;
- tester installation/mise à jour/désinstallation sur Windows réel.

### Phase C — SDK natif
- définir l'ABI C++ et les callbacks ;
- compiler les mods avec Clang/LLVM ;
- ajouter un moteur x64 d'abord, puis ARM64 et x86 si la matrice de support le justifie ;
- valider la compatibilité des processus cibles et la récupération après crash.

### Phase D — Intégration ciblée des processus
- ajouter les mécanismes de chargement natif ciblé requis par les capacités Windhawk ;
- limiter strictement les processus éligibles et exclure les processus critiques ;
- implémenter l'activation/désactivation sans laisser de modules orphelins ;
- tester les scénarios de démarrage, fermeture, mise à jour de Windows et mises à jour d'applications.

### Phase E — Distribution et confiance
- catalogue distant avec métadonnées signées ;
- vérification Authenticode et chaîne de confiance ;
- mises à jour anti-downgrade, audit de provenance et licences ;
- tests de sécurité, multi-session et compatibilité Windows.

## 7. Critères d'acceptation

La refonte ne sera considérée fonctionnelle que si un mod de test peut être :

1. découvert dans un catalogue réel ;
2. inspecté avant installation ;
3. installé avec validation de package et de compatibilité ;
4. activé puis désactivé, avec état persistant exact ;
5. configuré et relancé sans perte de paramètres ;
6. mis à jour avec rollback en cas d'échec ;
7. supprimé sans laisser de processus, service, fichier ou entrée orpheline ;
8. diagnostiqué avec logs compréhensibles ;
9. rejeté si son manifeste, sa signature, son architecture ou sa version de runtime est invalide.

La CI doit compiler les composants Rust, C++, .NET et exécuter les tests unitaires. Les tests SCM, multi-session, chargement natif et récupération après crash doivent aussi être réalisés sur Windows réel.

## 8. Réutilisation de Windhawk et licences

Windhawk est publié sous GPL-3.0. Une copie ou adaptation de son code distribuée avec CENTRUM peut entraîner des obligations de licence et de fourniture du code source correspondant. Ne pas importer de code Windhawk dans CENTRUM avant une revue de licence et une décision explicite sur la licence du dépôt CENTRUM.

La voie retenue par défaut est une implémentation indépendante des concepts et contrats documentés, avec attribution des inspirations, sans copier de code source propriétaire à un tiers ni contourner les obligations GPL.

## 9. État au démarrage de la refonte

- Branche : `FRONTEND-iA`.
- HEAD initial vérifié : `fd3ce1323aa15eff2bd6f5ebd508d001045cd92d`.
- .NET 11 / WinUI 3 conservés.
- Service/agent actuels conservés provisoirement comme fondation de supervision.
- Aucun moteur Rust ou C++ complet n'est encore implémenté à la date de ce document.
- Aucun comportement d'injection/chargement natif n'est revendiqué comme opérationnel.


## 10. Première implémentation — 27/12/2026

- Le crate Rust `native/Centrum.ModCore` existe avec les types de manifeste, la validation stricte JSON, les allowlists de modèles/architectures/permissions, la validation des chemins relatifs, des SHA-256 et des cibles de processus.
- L'ABI C `centrum_mod_validate_manifest_json` fournit un point d'entrée stable pour une future intégration C# ; elle ne conserve pas le buffer et convertit les erreurs en codes de retour.
- Les tests Rust couvrent les manifestes valides, schémas inconnus, traversées de chemins, chemins absolus/UNC, doublons insensibles à la casse, empreintes mal formées, permissions inconnues, cibles natives manquantes et versions incorrectes.
- Le workflow Windows installe Rust stable, exécute les tests et compile la bibliothèque DLL. Il place ensuite `centrum_mod_core.dll` dans `artifacts/publish/native` du package de validation.
- Le script PowerShell d'architecture vérifie la présence du crate, de l'ABI et des étapes CI.
- Limites actuelles : le gestionnaire Rust n'est pas encore appelé par l'application C# ; la validation de forme SHA-256 n'effectue pas encore le calcul des empreintes ; aucun package n'est encore installé, activé, exécuté ou désinstallé par ce composant. Le runtime C++ n'est pas commencé.
- Ne pas annoncer le système Mods comme fonctionnel avant l'intégration du cœur Rust, le gestionnaire transactionnel et les tests de cycle de vie.


## 11. Deuxième implémentation — pont Rust/.NET

- Ajout de `centrum_mod_core_abi_version` dans la bibliothèque Rust afin de versionner explicitement le contrat binaire.
- Ajout de `Mods/ModCoreBridge.cs` dans l'application WinUI : chargement par chemin absolu depuis `AppContext.BaseDirectory/native/centrum_mod_core.dll`, contrôle de version ABI, appel Cdecl vers le validateur Rust et libération systématique du buffer UTF-8.
- Le pont expose un résultat structuré et un état « indisponible » lorsque la DLL n'est pas présente ou incompatible ; il ne provoque pas de chargement depuis PATH et ne fait pas échouer le démarrage de l'application.
- La frontière reste dans le processus de l'application utilisateur. Le service Windows ne référence pas ce pont et ne charge pas la DLL Rust.
- Le pont valide uniquement les manifestes. Il ne constitue pas encore un gestionnaire de packages, un vérificateur d'empreintes réelles ni un runtime de mods.
- La CI vérifie les invariants structurels du pont. Le test d'intégration réel du chargement DLL reste à exécuter sur le package Windows publié.


## 12. Affichage de l'état du moteur

- La page Mods affiche maintenant si la DLL Rust est chargée et si son ABI est compatible.
- L'état est informatif : l'absence de la DLL en environnement de développement ne bloque pas l'application.
- Cette intégration ne doit pas être interprétée comme une installation ou une activation de mod ; elle confirme uniquement que le validateur Rust est disponible dans le processus CENTRUM.


## 13. Troisième implémentation — vérification et installation ZIP

- Ajout de `native/Centrum.ModCore/src/package.rs` et des dépendances Rust `sha2` et `zip`.
- Le gestionnaire lit un manifeste racine limité à 1 Mio, le valide avant toute écriture et refuse les archives trop volumineuses ou contenant trop d'entrées.
- Seuls les fichiers déclarés par le manifeste sont extraits. Les chemins absolus, traversées, séparateurs Windows ambigus, liens symboliques, doublons et fichiers non déclarés sont rejetés.
- Le gestionnaire calcule SHA-256 sur les octets réellement extraits, contrôle la taille réelle et totale, et exige que tous les fichiers déclarés soient présents.
- L'installation est préparée dans `.staging`. Le remplacement d'une version existante passe par `.backup` et des renommages sur le même volume ; en cas d'échec de publication, la version précédente est restaurée.
- Des tests Rust couvrent l'installation valide, les empreintes incorrectes, la traversée de chemin, les fichiers inattendus et le remplacement d'une version.
- Limites : ce gestionnaire Rust n'est pas encore exposé au pont C# ni appelé par l'interface ; il n'effectue aucun téléchargement, aucune signature éditeur et aucune exécution de mod. La restauration après coupure brutale de courant et la défense contre un acteur local ayant les mêmes droits restent à compléter avant distribution large.


## 14. Quatrième implémentation — API d'installation C ABI et C#

- Ajout de `centrum_mod_install_package` : reçoit deux buffers UTF-8 bornés, appelle le gestionnaire ZIP Rust, ne conserve aucun pointeur et intercepte les paniques.
- Codes d'erreur FFI documentés côté pont : intégrité, manifeste, contenu interdit, limites, cible, transaction et accès disque.
- `ModCoreBridge.InstallPackage` appelle cette API depuis le processus utilisateur, vérifie que le fichier choisi existe et porte l'extension ZIP, et installe dans `%LOCALAPPDATA%/CENTRUM/Mods`.
- Les buffers UTF-8 alloués par .NET sont libérés dans `finally`. Le service Windows privilégié n'est pas impliqué.
- Un test Rust appelle le contrat FFI avec des chemins UTF-8 et vérifie le fichier installé.
- Cette étape ne fournit pas encore de sélecteur de fichier ou de bouton dans l'interface, ni de registre persistant, enable/disable/remove, signature éditeur ou runtime natif.


## 15. Cinquième implémentation — import ZIP dans la page Mods

- Ajout d'un bouton `Importer un package ZIP` avec le sélecteur Windows natif.
- L'interface appelle `ModCoreBridge.InstallPackage` en tâche de fond ; les opérations disque ne bloquent donc pas le thread UI.
- La destination reste le dossier géré `%LOCALAPPDATA%/CENTRUM/Mods`.
- Après installation, la page relit les manifestes, les revalide avec Rust et affiche les packages dont le dossier correspond à l'identifiant du manifeste.
- Les dossiers reparse, manifestes absents, invalides ou trop volumineux sont ignorés dans la liste.
- Le catalogue source statique est maintenant libellé « Catalogue » au lieu de prétendre qu'un élément est installé.
- Limites : cette interface ne lance aucun code installé. Activation/désactivation, suppression, mise à jour, provenance/signature et runtime restent à construire.


## 16. Corrections CI et validation de l'intégration

- Déclaration d'un workspace Cargo à la racine pour permettre à l'action de configuration Rust et à son cache de détecter le crate imbriqué.
- Correction du test FFI : l'appel depuis le sous-module de test utilise désormais le chemin absolu de crate `crate::centrum_mod_install_package`.
- Le run GitHub Actions `52100550564` confirme les tests Rust et le build Release Rust réussis. Au dernier contrôle, la publication WinUI/.NET 11 était encore en cours ; aucun succès global n'est annoncé avant la fin du workflow.


## 17. Package de diagnostic et correction CI — 27/12/2026

- Le workflow cherchait la DLL sous le répertoire local du crate, mais le workspace Cargo racine place le binaire compilé dans `target/release/centrum_mod_core.dll`. Le chemin de copie a été corrigé.
- L'interface désactive le bouton d'import lorsque le pont ModCore est indisponible et affiche le motif d'indisponibilité.
- La page Mods indique explicitement que SHA-256 confirme l'intégrité du package, pas l'identité de son éditeur, et qu'aucun code de mod n'est exécuté actuellement.
- Ajout de `samples/Mods/CENTRUM.DiagnosticSample` : payload JSON inerte, sans permission ni exécution.
- Le script `scripts/New-SampleModPackage.ps1` calcule l'empreinte du payload, produit un manifeste conforme au schéma 1, crée le ZIP et relit les entrées pour vérifier la cohérence du package.
- La CI génère `artifacts/sample-mod/CENTRUM-Diagnostic-Sample.zip` avant de publier l'artefact de validation.
- Ce mod sert à tester l'import, la validation du manifeste, la vérification SHA-256 et l'installation transactionnelle. Il ne valide pas encore enable/disable/remove ni l'exécution d'un mod.
- Le nouveau run CI doit être contrôlé sur le HEAD final avant de déclarer la réussite.


## 18. Validation des chemins Windows

- La validation des chemins de fichiers du manifeste et de l'archive refuse maintenant les noms de périphériques Windows réservés, les suffixes point/espace, les caractères de contrôle et les caractères interdits par Windows.
- Des tests unitaires couvrent ces cas et conservent les chemins Unicode ordinaires.
- Cette couche ne règle pas toutes les courses filesystem ni les reparse points dans les ancêtres du répertoire cible. Une revue dédiée reste requise avant de qualifier le package manager de pleinement durci.


## 19. Cycle de vie local — première étape

- Un registre local versionné persiste l'état de préférence de chaque package.
- Les commandes d'autorisation et de mise en pause modifient uniquement cette préférence ; elles n'exécutent pas le package.
- Le retrait vérifie les chemins et reparse points, puis déplace le package dans `Mods/.removed` pour conserver une possibilité de récupération.
- La suppression définitive, la restauration depuis quarantaine, les mises à jour/rollback, le démarrage réel des modèles Tool/StartupTask, les signatures d'éditeur et le runtime isolé restent à implémenter.
- Les invariants d'architecture vérifient la présence des composants de persistance et de retrait.


## 20. Premier modèle exécutable : Tool déclaratif

- Le modèle `tool` dispose maintenant d'un interpréteur limité aux actions JSON `show_message` (schéma 1, une à trois actions, champs bornés).
- L'exécution est conditionnée par l'état autorisé du package.
- Le runner revalide le manifeste, le modèle, les permissions, le chemin d'entrée, les reparse points et l'empreinte SHA-256 réelle avant d'interpréter le JSON.
- Le package de diagnostic sert désormais de mod fonctionnel de bout en bout pour le modèle Tool : import ZIP, installation, autorisation locale, action de message, mise en pause et retrait en quarantaine.
- Aucun code arbitraire n'est chargé. Les autres modèles et les capacités de runtime général restent à construire.


## 21. Tests du modèle Tool

- Projet .NET 11 autonome `ModToolRunner.Tests` ajouté et branché dans la CI Windows.
- Tests négatifs et positifs sur l'allowlist `show_message`, le SHA-256 du point d'entrée, les propriétés inconnues, les chemins traversants et les permissions.
- La validation ModCore y est simulée par un stub uniquement pour isoler le runner ; l'intégration native réelle reste couverte par le pipeline de publication et les tests Rust distincts.
- Le générateur du package de diagnostic recalcule également le hash du payload relu depuis le ZIP final.


## 22. Validation automatisée du Tool

- La CI exécute un projet de tests .NET 11 dédié au runner Tool.
- Les sources de test sont explicitement exclues de la compilation de l'application WinUI.
- Le générateur du mod de diagnostic vérifie l'empreinte du fichier source et celle du payload relu depuis le ZIP.
- Le résultat de la CI sur le HEAD final est requis avant de considérer cette étape comme validée.


## 23. Correction de compilation

- La CI a détecté une référence résiduelle à `toggleButton` hors de la portée où il est désormais déclaré uniquement pour les packages Tool.
- Cette ligne a été retirée. La validation doit être reconduite sur le commit `a136608a` avant toute installation de test.


## 24. Correction du nom de type dans les tests Tool — 27/12/2026

- Le run Windows #606 a échoué uniquement à l'étape de compilation du projet de test Tool après les validations Rust, WinUI/.NET 11, service, agent et IPC.
- Cause : collision de résolution entre le namespace du projet de tests et le type statique ModToolRunner.
- Les références dans ModToolRunner.Tests/Program.cs sont maintenant explicitées en global::Centrum.Mods.ModToolRunner.
- Commit : beb9bd16e3292b69396715118531da3bae83f41a.
- Résultat du nouveau run à confirmer ; ne pas considérer les tests Tool comme verts avant la conclusion CI.
