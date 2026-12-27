# CENTRUM Mods — Architecture de fondation

## Objectif

CENTRUM Mods est une plateforme d'extensions Windows inspirée des gestionnaires de mods comme Windhawk. Chaque fiche doit présenter l'identité, la provenance, la licence, la compatibilité, les permissions, le mode d'exécution et l'état de vérification d'un module.

## Décisions retenues

- **Service complet** : Centrum.ModService.exe est un service Windows indépendant. Il expose un canal IPC local et suit l'état des agents.
- **Agent séparé** : Centrum.ModAgent.exe s'exécute dans la session interactive de l'utilisateur. Les interactions avec le bureau ne sont jamais confiées au service en Session 0.
- **Fenêtres séparées** : chaque mod possède sa propre fenêtre de détails/configuration. Fermer cette fenêtre ne désactive pas le mod.
- **Isolation d'exécution** : les manifestes déclarent le type de cycle de vie (StartupTask, ResidentProcess, SessionExtension ou WindowExtension). Un mod ponctuel ne doit pas être artificiellement maintenu en vie.
- **Permissions minimales** : un mod n'obtient pas les droits administrateur par défaut. L'élévation est réservée aux opérations d'installation qui la nécessitent réellement.

## Canal de service

Le service est installé dans ProgramData sous le compte LocalService, avec des droits de lecture/exécution sur son dossier. Il expose le canal nommé CENTRUM.ModService.v1. La politique de sécurité autorise le système et les administrateurs en contrôle total, et les utilisateurs authentifiés à lire/écrire sur le canal. Le protocole accepte des messages structurés de type status, agent.heartbeat et agent.bye ; il n'expose aucune commande arbitraire de lancement de processus.

L'agent envoie un heartbeat périodique. Le service supprime les entrées périmées et expose un état minimal pour la supervision. Les futures commandes de gestion de mods devront utiliser une liste d'opérations autorisées, une validation stricte du manifeste et une identité de module connue.

## Provenance et confiance

Les fiches doivent distinguer :
1. **Déclaré par l'auteur** : description, version, compatibilité et instructions upstream.
2. **Vérifié dans le dépôt** : code, tags, release, licence et métadonnées consultées.
3. **Vérifié par CENTRUM** : tests, empreintes de fichiers, compatibilité et audit de sécurité réellement exécutés.
4. **Non vérifié** : information absente ou non testée, explicitement signalée.

Un lien vers une release n'est pas une preuve que son binaire est sûr. CENTRUM ne doit pas embarquer un binaire tiers avant d'avoir vérifié la provenance, les conditions de redistribution, la licence et le mécanisme de mise à jour.

## Premier module : DragDropNormalizer

- Dépôt : https://github.com/krlvm/DragDropNormalizer
- Auteur : krlvm
- Version upstream connue : 1.0
- Release connue : 8 juin 2022
- Licence : GPL-3.0
- Cycle de vie : tâche ponctuelle de démarrage (StartupTask).
- Fonctionnement : modifie en mémoire la bitmap de l'overlay du thème DragDrop, puis quitte.
- Permissions : l'exécutable est annoncé sans élévation ; le script d'installation du démarrage automatique demande des droits administrateur.
- Limite : compatibilité indiquée par le projet pour Windows 11 ; aucune validation matérielle ou binaire indépendante par CENTRUM n'est revendiquée.
- Le binaire upstream n'est pas inclus dans cette fondation.

## Étapes suivantes

1. Tester sur Windows réel la désinstallation Setup, la transaction de mise à jour et le rollback ; ajouter une action MSI dédiée avant toute réactivation du format MSI.
2. Signer et versionner les manifestes, calculer les empreintes SHA-256 des packages et vérifier les signatures quand elles existent.
3. Construire le catalogue distant avec cache local, politique anti-downgrade et affichage des dates de vérification.
4. Implémenter le gestionnaire de cycle de vie par type de mod, avec isolation de processus et journalisation.
5. Ajouter une page d'activité, les journaux, la gestion des mises à jour et les contrôles de compatibilité Windows.

## Validation

La CI compile séparément l'application WinUI 3, le service Windows et l'agent de session avec .NET 11. Les tests d'installation du service, ACL du canal, démarrage automatique, arrêt, multi-session et interactions de bureau restent à exécuter sur une machine Windows réelle.


## Audit statique et durcissement requis avant le runtime

La compilation CI ne valide pas la sécurité du canal IPC ni le comportement multi-session. L'inspection statique de la fondation actuelle a relevé les points suivants :

- Le service doit dériver l'identité du client depuis le handle du canal nommé (PID réel du client) et vérifier la session Windows correspondante. Ne pas faire confiance aux seuls champs `ProcessId` et `SessionId` envoyés dans le JSON.
- L'agent doit détecter une instance existante dans la session Windows courante, et non simplement n'importe quel processus portant le même nom sur la machine ; plusieurs sessions utilisateur doivent pouvoir avoir chacune leur agent.
- Borner la taille des messages IPC, le nombre de clients simultanés et les délais de lecture/connexion. Éviter de créer des tâches client non suivies sans limite.
- Avant d'ajouter des commandes de gestion de modules, utiliser une liste d'opérations autorisées, valider les identifiants et manifestes, et vérifier les droits effectifs du dossier de service dans ProgramData.
- Ajouter la vérification d'intégrité du service après copie/mise à jour, ainsi qu'une procédure explicite de désinstallation et de récupération après mise à jour.
- Ces éléments sont des constats d'audit statique, pas des vulnérabilités exploitées ni des tests d'exécution. Les valider et les corriger avant de traiter le runtime comme prêt au déploiement.



## Durcissement IPC — première passe

- Le service obtient le PID du client depuis le handle du canal nommé avec `GetNamedPipeClientProcessId`, puis la session effective avec `ProcessIdToSessionId`. Les champs déclarés par le client sont contrôlés contre ces valeurs système avant traitement.
- Le protocole est limité à `status`, `agent.heartbeat` et `agent.bye`. Les autres types sont rejetés ; aucune commande générique de lancement de processus n'est acceptée.
- Les lignes JSON sont limitées à 4096 caractères et le nombre de clients simultanés à huit. Le suivi des agents conserve la session vérifiée.
- La présence d'un agent doit être évaluée dans la session interactive courante ; un processus du même nom dans une autre session ne doit pas bloquer le démarrage.
- Cette passe réduit la confiance accordée aux données IPC et borne les ressources du serveur. Elle ne remplace pas les tests d'intégration Windows, l'audit des ACL effectives, ni une future authentification/autorisation par utilisateur pour les commandes sensibles.


## État d'implémentation du durcissement IPC

La première passe est implémentée dans `ModService/Program.cs` et `Mods/ModAgentLauncher.cs` : PID/session vérifiés depuis les API Windows, types de messages autorisés explicitement, longueur de message limitée, concurrence plafonnée à huit clients, délai d'inactivité de 15 secondes, et unicité de l'agent limitée à la session Windows courante.

La CI doit être exécutée sur le HEAD final après ces changements. Les tests d'intégration sur Windows (service sous LocalService, connexion depuis une session standard, sessions simultanées, message trop long, connexion inactive et arrêt du service) restent nécessaires avant d'étendre le protocole à des commandes d'exécution de mods.

## Cycle de vie de l'installation et de la désinstallation

- L'installation vérifie qu'un service portant le nom réservé `CentrumModService` pointe déjà vers le binaire CENTRUM attendu et utilise le compte LocalService avant de le reconfigurer. Un service homonyme pointant ailleurs est refusé.
- Les mises à jour du service sont transactionnelles : les fichiers sont d'abord copiés dans un dossier de staging frère du dossier actif, puis chaque fichier est comparé à sa source par SHA-256 et les ACL LocalService sont préparées. Le service actif n'est arrêté qu'après validation complète du staging.
- Le dossier actif est renommé en sauvegarde, puis le staging prend sa place sur le même volume. Le service est reconfiguré/démarré et son état `Running` est vérifié avant suppression de la sauvegarde.
- Si le basculement, la configuration ou le démarrage échoue, le script retire la nouvelle version, restaure le dossier de sauvegarde et tente de redémarrer le service précédent. Si la restauration échoue, le dossier de sauvegarde est conservé et son chemin est indiqué dans la sortie du script.
- Le désinstalleur Velopack Setup appelle `OnBeforeUninstallFastCallback`. Le nettoyage demande l'élévation nécessaire, vérifie le chemin du binaire, le nom d'affichage et le compte du service, arrête le service, attend sa disparition du SCM, arrête uniquement les agents dont le chemin correspond à l'installation courante, puis supprime le dossier du service et les dossiers parents devenus vides.
- Les erreurs, refus UAC et délais dépassés sont consignés dans `%TEMP%\\CENTRUM-Mods-Uninstall.log`. Un refus d'élévation ou un échec d'arrêt peut laisser le service installé ; le hook Velopack ne peut pas annuler l'opération de désinstallation.
- **Politique MSI :** la documentation Velopack confirme que la désinstallation MSI est gérée par `msiexec` et ne déclenche pas le hook applicatif `OnBeforeUninstallFastCallback`. Aucune extension/action personnalisée MSI n'est exposée par les options documentées de `vpk pack`. Le workflow de release n'utilise donc plus `--msi` : seuls Setup Velopack et l'archive portable sont produits. Réactiver MSI uniquement après ajout d'une action Windows Installer testée qui appelle le même nettoyage privilégié, aussi bien en désinstallation normale qu'en upgrade/rollback.
- Pour les anciennes installations MSI, `scripts/Remove-CentrumModService.ps1` et `docs/MODS_RECOVERY.md` fournissent une récupération manuelle avec contrôle du chemin, du nom d'affichage, du compte LocalService et du marqueur de propriété. Le script refuse les services homonymes non vérifiés.
- La CI parse désormais les deux scripts PowerShell embarqués et le script de récupération ; cela valide leur syntaxe, pas leur comportement sur le Service Control Manager.
- Les tests de désinstallation Setup, de récupération MSI historique, de refus UAC, de service homonyme non-CENTRUM, de mise à jour réussie/échouée et de plusieurs sessions Windows restent obligatoires sur une machine Windows réelle.


## Durcissement P1 — branche FRONTEND-iA / 0.017

- Les chemins locaux transmis au script élevé d'installation et de désinstallation ne sont plus insérés comme chaînes PowerShell. Ils sont encodés en Base64 UTF-8 côté C#, puis décodés dans le script. Cela supprime l'interprétation des caractères du chemin comme syntaxe PowerShell ; ce mécanisme n'est pas une signature ni une preuve d'intégrité du binaire.
- Le service crée désormais son canal avec une DACL fournie dès l'appel natif `CreateNamedPipe`. La première instance utilise `FILE_FLAG_FIRST_PIPE_INSTANCE`, et les clients distants sont rejetés. L'ACL n'est plus appliquée après l'ouverture du canal.
- L'application et l'agent vérifient le PID du serveur du canal, puis le chemin de son image avec `GetNamedPipeServerProcessId` et `QueryFullProcessImageName`. Un serveur homonyme lancé depuis un autre emplacement est refusé.
- Les lectures de réponse de l'application et de l'agent sont limitées à trois secondes. Une réponse absente ne doit plus immobiliser l'interface ni interrompre durablement la boucle de heartbeat.
- **Non résolu avant publication :** les exécutables ne sont pas signés. L'empreinte SHA-256 calculée uniquement entre une source et sa copie ne constitue pas une racine de confiance contre le remplacement du package utilisateur. F1 et F3 nécessitent un certificat de signature de code et une chaîne de build/distribution signée, ou un installateur privilégié signé à opérations fixes. Ne pas présenter ces points comme corrigés.
- Validation CI : compilation .NET 11 et parsing PowerShell. Les tests Windows runtime de création de canal, identité serveur, installation/rollback et désinstallation restent requis.


## Remédiation P2/P3 — préparation 0.017 (en cours)

- **Contrat IPC partagé :** le projet `ModContracts` est référencé par l'application, le service et l'agent. Les DTO de requête/réponse ne sont plus redéfinis localement dans le service. La version de protocole est explicite et vérifiée par les trois composants.
- **Authentification de l'agent (renforcement partiel) :** le service compare le PID annoncé au PID obtenu depuis le canal, contrôle la session Windows, vérifie que l'image du processus porte le nom exact de l'agent et limite les heartbeats. Ce contrôle n'est pas une preuve cryptographique ; la signature et la validation Authenticode restent nécessaires.
- **Quotas :** au plus 8 clients IPC simultanés, messages de 4096 caractères maximum, 32 messages par connexion, délai d'inactivité de 15 secondes et limitation de fréquence des heartbeats.
- **Journalisation :** journal du service dans `%ProgramData%\\CENTRUM\\Logs\\Mods\\ModService.log`, rotation à 1 Mio avec un fichier précédent. Le programme ne doit pas tomber en panne si le journal n'est pas accessible.
- **Démarrage SCM :** le service n'annonce `Running` qu'après la création du canal IPC. Un délai de démarrage de 10 secondes est appliqué.
- **Tests automatisés :** projet de tests sans dépendance externe pour la sérialisation/version du contrat ; script CI de vérification des invariants d'architecture et de sécurité.
- **Encore ouvert :** authentification cryptographique de l'agent, signature Authenticode, helper d'installation privilégié signé, tests d'intégration SCM réels, catalogue dynamique unique, cycle de vie des mods et tests multi-session.


## Catalogue unique — première étape

- `ModCatalog.All` est désormais la source de vérité des fiches connues.
- La page Mods construit ses cartes depuis cette collection ; les métadonnées de nom, résumé, version, licence, éditeur et distribution ne sont plus recopiées dans le XAML.
- Le catalogue reste local et statique. Il n'existe pas encore de catalogue distant signé ni de registre central de l'état installé/activé. Ces deux capacités restent dans le périmètre P3/P4.


## Packaging des composants

Le publish de `Centrum.csproj` appelle maintenant le publish .NET 11 du service et de l'agent et les place dans les chemins attendus par le runtime : `Mods/Service/CENTRUM.ModService.exe` et `Mods/Agent/CENTRUM.ModAgent.exe`. La CI vérifie leur présence dans le dossier publié principal. Cela corrige le décalage entre les chemins attendus par `ModServiceInstaller` / `ModAgentLauncher` et les sorties séparées du workflow de build.
