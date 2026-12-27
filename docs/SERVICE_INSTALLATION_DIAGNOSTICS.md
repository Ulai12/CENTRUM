# CENTRUM Mods — diagnostic d'installation du service

## Journal de diagnostic

À partir de la préparation 0.016, l'installation du service écrit un journal détaillé ici :

`%ProgramData%\CENTRUM\Logs\ModService-install.log`

Le journal contient les étapes de la transaction, le chemin source et la destination, l'état initial du service, les erreurs PowerShell complètes et les opérations de rollback tentées. Il est destiné au diagnostic local et peut contenir des chemins de fichiers de la machine.

## Comprendre le code 90

Le code de sortie **90 n'est pas un code d'erreur Windows ou SCM**. C'est le code générique retourné par le bloc `catch` du script PowerShell lorsque l'une des étapes de l'installation ou de la mise à jour échoue.

Le message visible dans CENTRUM indique maintenant le chemin du journal. Il faut lire l'entrée `FAIL stage=...` la plus récente pour identifier l'étape exacte avant de conclure à une cause racine.

Étapes actuellement journalisées :

- `InspectExistingService` — vérification du service homonyme et de son identité.
- `PrepareStaging` — création du dossier temporaire.
- `CopyAndVerifyPayload` — copie et vérification SHA-256.
- `ApplyServicePermissions` — attribution des droits de lecture/exécution à LocalService.
- `SwapPayload` — remplacement transactionnel du dossier.
- `RegisterService` — création ou reconfiguration dans le Service Control Manager.
- `StartAndVerifyService` — démarrage et attente de l'état `Running`.
- `Rollback` — tentative de restauration de l'état précédent.

## Changement de compatibilité

L'ACL du compte LocalService est désormais attribuée avec son SID bien connu `S-1-5-19` plutôt qu'avec un nom de compte textuel dépendant de la langue du système.

## Limites de validation

La compilation et l'analyse syntaxique PowerShell ne reproduisent pas le Service Control Manager d'une machine utilisateur. La validation finale exige encore des essais Windows réels : première installation, mise à jour d'un service existant, service arrêté/en cours d'exécution, refus UAC, échec de démarrage et restauration après échec.

Ne pas déclarer le code 90 corrigé sur la seule base du fait que le journal est maintenant plus précis. La cause racine devra être confirmée à partir du journal d'une installation qui échoue, puis corrigée et retestée.


## Durcissement de la préparation 0.017

- Les chemins transmis au script PowerShell élevé sont encodés en Base64 UTF-8 et décodés à l'exécution. Ils ne sont plus injectés directement dans des littéraux de chaîne PowerShell.
- Le code 90 reste le code générique du bloc de rollback. Il ne prouve pas que l'installation a échoué pour une cause particulière et n'est pas, en lui-même, un code SCM.
- Le canal IPC est maintenant créé avec sa DACL au moment de sa création ; l'application et l'agent contrôlent également le chemin du processus serveur et appliquent un délai maximal de trois secondes aux lectures de réponse.

## Limites de sécurité encore ouvertes

Les exécutables ne sont toujours pas signés. Il n'existe donc pas encore de racine de confiance vérifiable pour refuser un binaire de service remplacé dans un package utilisateur modifiable. Les constats F1 et F3 de l'audit restent ouverts jusqu'à la mise en place d'une signature Authenticode vérifiée et d'un mécanisme d'installation privilégié signé. Ne pas publier la fondation Mods comme prête au déploiement sur la seule base de la CI.
