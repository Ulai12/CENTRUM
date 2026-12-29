# CENTRUM 0.17.0 — protocole de validation Windows

**Éditeur :** JULAI LABS  
**Version publique candidate :** 0.17.0  
**Package Velopack attendu :** 1.17.0  
**Plateforme :** Windows x64 · .NET 11 · WinUI 3  
**Statut initial :** en attente de validation sur Windows réel

> Ce document est une grille de test. Aucun scénario ci-dessous n'est considéré comme réussi avant qu'il ait été exécuté et que son résultat ait été consigné. La réussite CI ne valide pas le comportement du programme d'installation, du Gestionnaire de services Windows ou de l'interface sur une machine réelle.

## 1. Règles avant test

1. Utiliser de préférence une machine virtuelle ou un environnement Windows de test avec instantané restaurable. Ne pas commencer par une machine contenant des données importantes.
2. Vérifier que le package testé provient du dépôt officiel `Ulai12/CENTRUM` et conserver son commit SHA et ses empreintes SHA-256.
3. Ne pas lancer de script de nettoyage manuel, `sc delete`, ni supprimer directement un dossier de service pour « débloquer » un test.
4. Sauvegarder les préférences si elles doivent être conservées : `%APPDATA%\Centrum`. La désinstallation standard ne les supprime pas automatiquement.
5. Ne pas confondre les versions : affichage public `0.17.0`, package Velopack `1.17.0`, tag prévu `v1.17.0`.
6. Authenticode n'étant pas configuré, Windows peut afficher un avertissement d'éditeur inconnu. Ne pas présenter le package comme signé par JULAI LABS.

## 2. Préparer la fiche de test

Ouvrir PowerShell et exécuter ces commandes de lecture seule :

```powershell
$env:COMPUTERNAME
Get-ComputerInfo | Select-Object WindowsProductName, WindowsVersion, OsBuildNumber, OsArchitecture
[System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture
dotnet --list-runtimes
Get-CimInstance Win32_Processor | Select-Object -ExpandProperty Name
Get-CimInstance Win32_OperatingSystem | Select-Object TotalVisibleMemorySize, FreePhysicalMemory
```

Consigner également :
- Version de CENTRUM actuellement installée ;
- méthode d'installation actuelle (Velopack Setup, ancienne MSI, archive portable ou aucune) ;
- résolution et facteur de mise à l'échelle de chaque écran ;
- présence éventuelle d'une installation antérieure du service Mods.

## 2 bis. Artefact de validation déjà disponible

Un artefact CI Windows x64 est disponible pour commencer les essais portables :

- Workflow : [Build validation — run #52114803974](https://github.com/Ulai12/CENTRUM/actions/runs/52114803974)
- Artefact : `Centrum-validation-win-x64`
- Commit source : `1ba2f46a9c33bf2bba61f2372253110980834ee1`
- Empreinte SHA-256 de l'archive d'artefact : `b623de90f2b18e62b272f115689121b462629799a839cc5ffb30d3baf541641c`
- Expiration annoncée : **3 janvier 2027**.

Télécharger l'artefact depuis la page du workflow, extraire l'archive dans un dossier de test, puis lancer uniquement le binaire issu de `artifacts/publish`. Cette archive est un build de validation, **pas un Setup Velopack** : elle permet de commencer les tests de démarrage, d'interface et de composants, mais ne valide ni l'installation propre via Setup, ni le flux d'upgrade/désinstallation Velopack. Ne pas remplacer manuellement une installation existante avec ces fichiers.

Le commit de l'artefact précède uniquement les ajouts documentaires du présent protocole ; il correspond au code de préparation 0.17.0 validé par CI. Pour les scénarios d'installation et de mise à niveau, il faudra un Setup candidat distinct qui ne soit pas publié comme release stable.

## 3. Scénarios bloquants (P0)

| ID | Scénario | Procédure | Résultat attendu |
| --- | --- | --- | --- |
| P0-01 | Installation propre | Sur un environnement sans CENTRUM, lancer le Setup candidat et suivre le parcours normal. | Installation terminée sans erreur ; CENTRUM apparaît dans les applications installées et se lance. |
| P0-02 | Premier démarrage | Ouvrir CENTRUM après installation, puis le fermer et le rouvrir. | Pas de crash ; fenêtre, navigation et paramètres essentiels accessibles. |
| P0-03 | Présence des composants Mods | Vérifier les composants installés et le service Windows associé, sans modifier leur configuration. | Le service attendu est présent uniquement si l'installation de la fonctionnalité l'a effectivement enregistré ; aucun composant manquant ou doublon inexpliqué. |
| P0-04 | Cycle du service | Depuis l'interface CENTRUM, déclencher l'installation/activation prévue, puis vérifier son état dans Services. | L'opération se termine ; le service atteint l'état attendu et reste stable. |
| P0-05 | Agent de session | Ouvrir une session Windows, lancer CENTRUM et observer le processus agent associé. Fermer CENTRUM normalement. | Une seule instance agent par session ; démarrage et arrêt propres, sans processus orphelin. |
| P0-06 | Communication IPC | Utiliser la fonctionnalité Mods qui sollicite le service et observer les retours dans l'application. | Réponse dans les délais prévus ; pas de blocage UI ni d'erreur IPC répétée. |
| P0-07 | Désinstallation | Désinstaller depuis le mécanisme normal de Windows/Velopack. | Le service CENTRUM est arrêté et retiré par le mécanisme prévu ; aucun dossier de service actif ou processus orphelin. Les préférences utilisateur restent intactes. |
| P0-08 | Mise à niveau | Depuis la dernière version publique installée, appliquer le package candidat par le flux de mise à jour prévu. | Mise à niveau sans réinstallation manuelle ; données et préférences conservées ; version affichée cohérente. |

**Arrêt immédiat :** si l'installation échoue, si le service tiers/homonyme ne peut pas être identifié avec certitude, si CENTRUM ne démarre plus ou si la désinstallation laisse un service actif, arrêter le scénario. Conserver les journaux et ne pas forcer la suppression.

## 4. Scénarios de robustesse (P1)

| ID | Scénario | Procédure | Résultat attendu |
| --- | --- | --- | --- |
| P1-01 | Refus UAC | Lors d'une opération qui demande explicitement l'élévation, refuser la demande. | Opération annulée proprement ; CENTRUM reste utilisable ; aucun état partiellement installé. |
| P1-02 | Service déjà présent | Répéter l'opération de service sur une installation existante. | Mise à jour idempotente ou message explicite ; pas de second service ni de fichiers incohérents. |
| P1-03 | Démarrage automatique | Redémarrer Windows après avoir configuré le démarrage de CENTRUM. | Un seul lancement ; état conforme au paramètre choisi. |
| P1-04 | Zone de notification | Masquer puis restaurer la fenêtre depuis l'icône de notification ; quitter via la commande prévue. | Une seule icône CENTRUM ; restauration fiable ; fermeture réelle après Quitter. |
| P1-05 | Entrée Démarrage | Examiner Gestionnaire des tâches → Applications de démarrage. | Nom de produit lisible « CENTRUM », entrée unique, chemin cohérent. |
| P1-06 | Paramètres Windows | Examiner les sections où CENTRUM est déclaré (applications, personnalisation et barre d'état). | Pas d'entrées dupliquées ou de composants internes exposés comme applications autonomes sans justification. |
| P1-07 | Charge au repos | Laisser CENTRUM inactif pendant 5 minutes, puis relever CPU et mémoire. | Pas de consommation CPU soutenue ni de croissance mémoire anormale. Noter les valeurs, sans conclure à partir d'un seul relevé. |
| P1-08 | Écrans et DPI | Tester le centrage sur chaque écran, y compris avec des facteurs DPI différents si disponibles. | Coordonnées et dimensions cohérentes avec la zone de travail ; pas de fenêtre hors écran. |
| P1-09 | Reprise après échec | Provoquer uniquement une interruption non destructive prévue par le test (par exemple annuler une demande UAC), puis relancer l'opération. | L'état précédent est conservé ou restauré ; aucune intervention manuelle sur le service nécessaire. |

## 5. Collecte des diagnostics

En cas d'échec, relever d'abord l'heure exacte et le scénario, puis exécuter les commandes de lecture seule suivantes :

```powershell
Get-Service |
  Where-Object { $_.Name -match 'Centrum' -or $_.DisplayName -match 'Centrum' } |
  Format-List Name, DisplayName, Status, StartType

Get-Process |
  Where-Object { $_.ProcessName -match 'Centrum' } |
  Select-Object ProcessName, Id, Path

$installLog = Join-Path $env:ProgramData 'CENTRUM\Logs\ModService-install.log'
if (Test-Path -LiteralPath $installLog) {
  Get-Content -LiteralPath $installLog -Tail 200
}

Get-WinEvent -FilterHashtable @{
  LogName = 'Application'
  StartTime = (Get-Date).AddHours(-2)
} -ErrorAction SilentlyContinue |
  Where-Object { $_.ProviderName -match 'Application Error|Windows Error Reporting|.NET Runtime' } |
  Select-Object -First 30 TimeCreated, ProviderName, Id, LevelDisplayName, Message
```

Les journaux peuvent contenir des noms d'utilisateur, chemins locaux ou autres informations personnelles. Les masquer avant de les partager publiquement. Ne jamais envoyer de mots de passe, jetons, clés privées ou fichiers personnels.

Journal d'installation du service documenté :  
`%ProgramData%\CENTRUM\Logs\ModService-install.log`

Le code de sortie `90` indique qu'une transaction d'installation a échoué et que le rollback s'est terminé sans erreur de restauration détectée. Le code `91` indique que le rollback est incomplet : examiner toutes les lignes `Rollback ... failed` et ne pas relancer une installation avant d'avoir vérifié l'état du service et du dossier de sauvegarde. Examiner aussi la dernière ligne `FAIL stage=...` du journal.

**Architecture de désinstallation autonome :** le callback Velopack reste non interactif et ne demande jamais UAC. Le nettoyage du service est délégué au service lui-même : pendant l'installation élevée, un SID de service dédié reçoit uniquement le droit SCM DELETE, et le SID du propriétaire reçoit sur le payload ProgramData les droits NTFS de lecture/suppression, sans droit d'écriture. Le callback envoie une commande IPC ; le service authentifie le SID réel du client par impersonation du canal, marque sa propre entrée SCM pour suppression, puis s'arrête. Le callback attend la disparition confirmée de l'entrée SCM (seul le code 1060 « service absent » est considéré comme succès ; toute autre erreur reste incertaine), vérifie le marqueur de propriété et l'absence de reparse points, puis supprime le payload. Le SID propriétaire est capturé avant l'élévation UAC ; une mise à jour par un autre compte Windows est refusée.

**Migration requise :** les installations antérieures à cette architecture ne disposent pas forcément des ACL/SID nécessaires. Elles doivent d'abord mettre à jour/réinstaller le service via la page Mods. Si le service ne répond pas à la commande, si le SID propriétaire ne correspond pas, si la suppression SCM échoue ou si le processus ne s'arrête pas, le callback journalise UNINSTALL_INCOMPLETE et laisse les fichiers en place. Le callback ne tente aucun contournement UAC.

**Limite restante :** ce changement élimine la dépendance à l'élévation interactive au moment de la désinstallation, mais il n'est pas encore validé sur Windows réel. Les droits SCM et NTFS, l'impersonation, la suppression différée SCM et le nettoyage du payload doivent être vérifiés dans P0-07/P1-01. Une CI verte ne suffit pas à déclarer la désinstallation garantie.
## 6. Critères de décision release

La release `v1.17.0` reste **bloquée** tant que les points suivants ne sont pas réunis :

- [ ] P0-01 à P0-08 exécutés et réussis sur Windows x64 ;
- [ ] aucune régression de lancement ou de mise à jour ;
- [ ] service et agent installés, démarrés, arrêtés et retirés correctement ;
- [ ] migration depuis la version publique précédente validée ;
- [ ] package, manifeste de provenance et sommes SHA-256 cohérents ;
- [ ] limites connues et absence de signature Authenticode clairement indiquées.

Les P1 doivent être exécutés avant la publication si le scénario est applicable à la machine. Tout échec P0 bloque la release et doit être diagnostiqué avant une nouvelle tentative.

## 7. Compte rendu à compléter

Copier ce modèle pour chaque campagne :

```text
CENTRUM 0.17.0 — Rapport de validation Windows
Date/heure :
Machine :
Windows / build :
Architecture :
Version source installée :
Package candidat / SHA-256 :
Commit testé :

P0-01 Installation propre : PASS / FAIL / N/A — preuve :
P0-02 Premier démarrage : PASS / FAIL / N/A — preuve :
P0-03 Composants Mods : PASS / FAIL / N/A — preuve :
P0-04 Cycle du service : PASS / FAIL / N/A — preuve :
P0-05 Agent de session : PASS / FAIL / N/A — preuve :
P0-06 IPC : PASS / FAIL / N/A — preuve :
P0-07 Désinstallation : PASS / FAIL / N/A — preuve :
P0-08 Mise à niveau : PASS / FAIL / N/A — preuve :

P1 exécutés :
Incidents :
Journaux joints (anonymisés) :
Décision : GO / NO-GO
```

---

**Règle de publication :** ne pas lancer le workflow de release, ne pas créer le tag `v1.17.0` et ne pas publier la release avant validation explicite des scénarios bloquants.


### Cas supplémentaires — récupération d'un service arrêté (P0-07)

- Arrêter manuellement `CentrumModService`, puis lancer une désinstallation Velopack depuis le compte propriétaire : le callback doit vérifier le marqueur/SID, démarrer le service dans la limite de quatre secondes, envoyer `service.uninstall`, puis confirmer la disparition SCM.
- Refaire le test depuis un autre compte Windows : aucun démarrage ni retrait ne doit être autorisé.
- Retirer temporairement le fichier `.centrum-install-owner` ou invalider le marqueur dans un environnement de test : le callback doit refuser le démarrage et conserver le service/payload.
- Tester un service désactivé, en `StopPending`, ou qui échoue au démarrage : le callback doit abandonner proprement et inscrire `UNINSTALL_INCOMPLETE`.
- Vérifier avec `sc.exe sdshow CentrumModService` que le SID propriétaire possède uniquement l'ACE `RP` ajoutée par CENTRUM pour le démarrage, et que le SID virtuel `NT SERVICE\\CentrumModService` possède l'ACE `SD` d'auto-suppression. Confirmer l'absence de droits `WP` (STOP), `DC` (CHANGE_CONFIG) et d'écriture NTFS pour le propriétaire.
- Mesurer la durée totale du callback sur une machine lente : elle doit rester strictement inférieure à 30 secondes, avec marge. La CI ne valide pas ce critère temporel réel.


- Après récupération d'un service arrêté, vérifier le cas où SCM annonce `RUNNING` avant que le listener du pipe soit prêt : le client doit réessayer dans sa fenêtre bornée, valider le chemin du processus serveur, puis envoyer une seule commande de désinstallation.
