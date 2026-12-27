# CENTRUM Mods — suivi de remédiation de l'audit

> Branche de travail exclusive : `FRONTEND-iA`.  
> Version de préparation : `0.017` (non publiée).  
> Statut global : **en cours — ne pas considérer la fondation Mods comme prête à distribuer**.

Ce suivi consolide les constats récupérables de l'audit partagé et les travaux vérifiables dans le dépôt. Il ne remplace pas le rapport source : le libellé détaillé du constat F4 et certains critères précis ne sont pas présents dans l'historique de travail disponible. Ils doivent être recopiés depuis le rapport original avant de clôturer l'audit.

## P1 — Sécurité

| Référence | Remédiation | État |
|---|---|---|
| F1 | Signature Authenticode des binaires et vérification d'une racine de confiance avant installation/exécution | **Ouvert** — certificat et chaîne de signature absents |
| F2 | Neutraliser l'injection de chemins/arguments dans les scripts élevés | **Atténué** — chemins encodés Base64 UTF-8, mais l'élévation PowerShell dynamique reste à remplacer par un helper signé |
| F3 | Supprimer le script PowerShell dynamique comme frontière de privilège ; opérations fixes dans un helper signé | **Ouvert** |
| F4 | Reporter le libellé et les critères exacts depuis l'audit source | **À confirmer** — ne pas inventer le constat |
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
