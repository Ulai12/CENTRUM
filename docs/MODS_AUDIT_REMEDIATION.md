# CENTRUM Mods — suivi de remédiation de l'audit

> Branche de travail exclusive : `FRONTEND-iA`.  
> Version de préparation : `0.017` (non publiée).  
> Statut global : **en cours — ne pas considérer la fondation Mods comme prête à distribuer**.

Ce suivi est désormais aligné sur le rapport source complet du 27/12/2026 (F1 à F20 et tests T1 à T10). Les états ci-dessous distinguent les changements de code, les prérequis externes et les validations Windows réellement exécutées.

## P1 — Sécurité

| Référence | Remédiation | État |
|---|---|---|
| F1 | Signature Authenticode des binaires et vérification d'une racine de confiance avant installation/exécution | **Ouvert** — certificat et chaîne de signature absents |
| F2 | Neutraliser l'injection de chemins/arguments dans les scripts élevés | **Atténué** — chemins encodés Base64 UTF-8, mais l'élévation PowerShell dynamique reste à remplacer par un helper signé |
| F3 | Supprimer le script PowerShell dynamique comme frontière de privilège ; opérations fixes dans un helper signé | **Ouvert** |
| F4 | Signer CENTRUM.exe, le service, l'agent et l'installeur Velopack ; vérifier les signatures | **Ouvert** — aucun certificat ni étape de signature configurés |
| F5 | Vérifier l'identité du serveur IPC au-delà du nom du canal | **Partiel** — PID et chemin d'image vérifiés ; l'authenticité cryptographique exige la signature |
| F6 | Définir la DACL du canal avant son exposition, empêcher les instances précréées et les clients distants | **Implémenté dans le code** — validation Windows runtime requise |
| F7 | Borner les attentes IPC et éviter les blocages indéfinis | **Implémenté dans le code** — délai client de 3 s, délai d'inactivité serveur de 15 s |

## P2 — Fiabilité du service

| Domaine | Remédiation | État |
|---|---|---|
| Authentification agent | PID/session et nom d'image du processus contrôlés ; heartbeat limité | **Partiel** — identité cryptographique encore ouverte |
| Quotas | 8 clients simultanés, 4096 caractères/message, 32 messages/connexion, idle timeout 15 s | **Implémenté dans le code** |
| Journalisation | Journal rotatif sous ProgramData, erreurs IPC/pipe et expirations tracées | **Implémenté dans le code** |
| Gestion des erreurs | Exceptions IPC capturées, erreurs de création/acceptation du canal tracées, démarrage SCM conditionné à la disponibilité du canal | **Implémenté dans le code** |
| Packaging | Le publish principal embarque maintenant le service et l'agent dans `Mods/Service` et `Mods/Agent`, avec vérification CI des exécutables | **Implémenté dans le code/CI** — validation du package final encore requise |
| Récupération | Installation transactionnelle, rollback, nettoyage du service et des fichiers | **À tester sur Windows** — aucune validation runtime ne doit être supposée |

## P3 — Architecture

| Domaine | Remédiation | État |
|---|---|---|
| Contrats IPC partagés | Projet `ModContracts` référencé par application, service et agent ; DTO uniques | **Implémenté** |
| Version du protocole | Version explicite et validation centralisée | **Implémenté** |
| Catalogue unique | Une source de vérité pour les fiches et rendu de l'interface | **Partiel** — `ModCatalog.All` alimente maintenant les cartes UI ; le catalogue reste statique et l'état installé n'est pas encore centralisé |
| Compatibilité | Définir les versions Windows, architectures et versions de protocole acceptées | **Partiel** — version IPC vérifiée, matrice de compatibilité mods à faire |
| Tests | Tests de sérialisation/version et invariants statiques dans la CI | **Débuté** — tests d'intégration Windows, multi-session et cycle de vie manquants |

## P4 — Fonctionnalités et cycle de vie des mods

- Installation d'un mod avec source vérifiée, validation du manifeste et de la licence.
- Mise à jour avec comparaison de version, intégrité cryptographique et rollback.
- Activation/désactivation persistante et état reflété dans l'interface.
- Désinstallation propre, sans supprimer de composants externes ou non possédés par CENTRUM.
- Séparation des modèles d'exécution : tâche ponctuelle, processus résident et intégration de fenêtre.
- Permissions explicites, provenance, journal d'opérations et gestion des erreurs.
- Aucun payload arbitraire ne doit être exécuté simplement parce qu'il est référencé dans le catalogue.

**État : ouvert.** Le dépôt présente actuellement un catalogue d'exemple statique et une fiche de détails ; il ne fournit pas encore un gestionnaire complet d'installation/mise à jour/activation/désactivation/suppression.

## Tests d'acceptation Windows requis

1. Première installation, mise à jour, échec et rollback d'un service existant.
2. Refus UAC, arrêt forcé, redémarrage et désinstallation Velopack.
3. Vérifier qu'aucun service ou processus orphelin ne subsiste.
4. Service homonyme non-CENTRUM : il doit rester intact.
5. Canal précréé, faux serveur, client distant et client local non autorisé.
6. Agent légitime, agent renommé/falsifié, PID réutilisé et session utilisateur distincte.
7. Délais, messages surdimensionnés, connexions concurrentes et saturation.
8. Deux sessions Windows simultanées.
9. Installation, mise à jour, activation, désactivation et suppression d'un mod de test avec rollback.
10. Vérification de signature Authenticode et rejet d'un binaire non signé ou altéré.

## Règles de branche

- Tous les commits et modifications de ce chantier restent sur `FRONTEND-iA`.
- Ne pas pousser de modifications sur `main` ni créer une branche de travail parallèle.
- La PR peut rester en brouillon vers `main`, mais aucun merge, tag ou release sans instruction explicite.
- Un build CI vert ne vaut pas validation du comportement SCM ou des opérations réelles sur Windows.

## Registre exhaustif des constats F1 à F20

| ID | Constat de l'audit | État de remédiation |
|---|---|---|
| F1 | Service élevé copié depuis un dossier utilisateur, sans empreinte de référence ni signature vérifiée | **Ouvert** — le hash source/copie n'est pas une racine de confiance ; empreinte attendue et vérification Authenticode manquantes |
| F2 | Échappement insuffisant des chemins dans PowerShell élevé | **Atténué** — Base64 UTF-8 utilisé ; le mécanisme PowerShell dynamique reste à supprimer et T1 reste à exécuter |
| F3 | Élévation via Windows PowerShell générique | **Ouvert** — helper privilégié signé à opérations fixes absent |
| F4 | Aucun binaire signé (app, service, agent, installeur) | **Ouvert** — signature Authenticode et vérification dans le pipeline non configurées |
| F5 | Client ne vérifiant pas l'identité du serveur de pipe | **Partiel** — PID et chemin du serveur contrôlés ; signature du serveur manquante ; T3 runtime à exécuter |
| F6 | Fenêtre entre création du pipe et application de l'ACL | **Implémenté dans le code** — CreateNamedPipe avec DACL, première instance exclusive ; T3/T6 à valider sur Windows |
| F7 | Lecture de réponse IPC sans délai | **Implémenté dans le code** — timeout de 3 s ; T4 à exécuter |
| F8 | Présence de l'agent non authentifiée | **Partiel** — PID/session/nom de processus contrôlés ; signature ou jeton d'installation absent |
| F9 | Déni de service local par saturation des huit connexions | **Partiel** — plafond global présent, mais quotas par SID/session non établis ; T5 à exécuter |
| F10 | Échecs silencieux et absence de journal côté service | **Implémenté dans le code** — journal rotatif et démarrage conditionné au pipe ; test d'échec ACL requis |
| F11 | Détection d'agent par nom de processus, sans mutex | **Implémenté dans le code — validation Windows requise** — mutex nommé Local\\CENTRUM.ModAgent.<sessionId> et suppression de l'énumération par nom de processus |
| F12 | Pas de message agent.bye ni gestion dédiée de fermeture de session | **Implémenté dans le code — validation Windows requise** — notification agent.bye avec délai de connexion d'une seconde ; expiration heartbeat conservée en secours |
| F13 | Versions et protocole non négociés | **Partiel** — version du protocole centralisée et contrôlée ; handshake hello avec version du service et avertissement UI à confirmer |
| F14 | Contrats IPC dupliqués | **Implémenté** — projet partagé ModContracts utilisé par les trois composants |
| F15 | Deux sources de vérité pour le catalogue JSON et C# | **Implémenté dans le code — validation Windows requise** — JSON chargé depuis Mods/Catalog, contrôles de schéma/champs/URLs/tailles/identifiants, copie C# statique supprimée |
| F16 | ExecutionModel est une chaîne libre | **Implémenté dans le code — validation Windows requise** — enum ModExecutionModel, parsing strict et libellés localisés |
| F17 | Aucun test automatisé | **Partiel** — tests de contrat et assertions statiques ajoutés ; tests unitaires ciblés et intégration Windows manquants |
| F18 | Pipeline de release non durci | **Implémenté dans le code — validation Windows requise** — target_commitish basé sur github.sha, SHA256SUMS.txt et actions épinglées par SHA ; publication à confirmer en CI |
| F19 | Licence du dépôt absente ; code tiers à clarifier | **Ouvert / décision requise** — choix et ajout d'une licence de dépôt, revue des notices tierces |
| F20 | Contraintes GPL-3.0 de DragDropNormalizer si redistribution | **À respecter** — ne pas embarquer/re-distribuer de binaire ou code upstream sans satisfaire les obligations GPL-3.0 |

## Plan de vérification T1 à T10

| Test | État |
|---|---|
| T1 — profil Windows contenant U+2019 pendant installation | **À exécuter sur Windows réel** |
| T2 — remplacement du binaire service dans le package utilisateur | **Bloqué par F1/F4** — pas de racine de confiance à vérifier |
| T3 — faux serveur IPC lorsque le service est arrêté | **À exécuter sur Windows réel** |
| T4 — serveur qui accepte sans répondre | **À exécuter sur Windows réel** |
| T5 — saturation par huit connexions depuis un autre utilisateur | **À exécuter ; quotas par SID/session à compléter** |
| T6 — message de 4097 caractères puis message valide | **À exécuter sur Windows réel** |
| T7 — deux sessions utilisateur simultanées | **À exécuter sur Windows réel** |
| T8 — mise à jour du service échouant à mi-parcours | **À exécuter sur Windows réel** |
| T9 — désinstallation Velopack avec refus UAC | **À exécuter sur Windows réel** |
| T10 — agent lancé alors que le service est arrêté | **À exécuter sur Windows réel** |

## Décisions et prérequis externes

- **Signature F1/F3/F4 :** aucun certificat de signature de code n'est configuré dans le dépôt. La clôture nécessite un certificat ou service de signature et des secrets/configurations de signature fournis par le propriétaire. Aucun secret ni certificat ne doit être inventé ou commité.
- **F19 :** le rapport identifie l'absence de licence de dépôt mais ne choisit pas à la place du propriétaire la licence souhaitée. La décision de licence doit être explicite.
- **F20 :** conserver la séparation actuelle et les mentions de licence ; toute redistribution future du mod GPL-3.0 doit être revue avant publication.
- **Validation runtime :** la CI Windows compile et exécute des tests logiciels, mais elle ne remplace pas les scénarios interactifs UAC, multi-session, Velopack et Service Control Manager sur une machine Windows de test.

## Portage des correctifs F11/F12/F15/F16/F18 — 27/12/2026

- Les changements ont été portés depuis le patch Claude sur le HEAD courant de FRONTEND-iA, sans réinitialiser la branche.
- F11/F12/F15/F16 : implémentation code présente ; scénarios de validation Windows encore requis.
- F18 : workflow release ramené à un seul job non dupliqué ; les sommes SHA-256 sont générées après le manifeste afin de couvrir aussi ce manifeste.
- Le fichier SHA256SUMS.txt fournit une empreinte d'intégrité, pas une preuve d'identité éditeur. F4 (signature éditeur) reste ouvert.
- Le schéma JSON actuel ne réintroduit pas les anciens champs verification (objet) et requiresElevationToRun ; leur réintégration devra faire partie de la phase A du schéma catalogue, avec migration et tests dédiés.
- Aucun test Windows interactif n'a été exécuté dans cet environnement.
