# CENTRUM Mod Service

Service Windows de fondation pour la supervision locale et le canal IPC de CENTRUM Mods.

- Nom SCM : `CentrumModService`
- Exécutable : `CENTRUM.ModService.exe`
- Canal : `CENTRUM.ModService.v1`
- Compte : `NT AUTHORITY\\LocalService`
- Framework : .NET 11 / Windows x64
- Contrats partagés : `ModContracts/Centrum.ModContracts.csproj`

## Responsabilités

- Publier un canal nommé local avec DACL définie à sa création, première instance exclusive et rejet des clients distants.
- Ne signaler l'état SCM `Running` qu'après la création effective du canal IPC.
- Valider la version du protocole, le PID et la session du client.
- Vérifier le nom de l'exécutable agent et sa session avant d'accepter un heartbeat.
- Borner les connexions simultanées, la taille des messages, le nombre de messages par connexion et le délai d'inactivité.
- Expirer les agents silencieux et limiter la fréquence des heartbeats.
- Suivre les tâches de chaque client IPC et attendre leur fermeture pendant l'arrêt du service (drain borné à cinq secondes).
- Écrire un journal local rotatif dans `%ProgramData%\\CENTRUM\\Logs\\Mods\\ModService.log`.

Le service ne manipule aucune fenêtre interactive et n'exécute pas de commandes arbitraires ou de payloads de mods. Les handlers IPC sont suivis individuellement : l'arrêt annule les lectures en cours, attend leur terminaison dans une fenêtre bornée, puis signale l'état SCM `Stopped`. Les interactions de bureau appartiennent à l'agent de session.

## Limites connues

La vérification du nom de l'agent et de son PID/session ne remplace pas une authentification cryptographique. La signature Authenticode et la chaîne de confiance de distribution restent à mettre en place. Le service ne fournit pas encore un cycle de vie complet des mods (installation, mise à jour, activation, désactivation et suppression).


## Désinstallation autonome (Velopack)

Le callback Velopack ne tente jamais d'ouvrir UAC. À l'installation élevée, le script configure un SID de service dédié (SERVICE_SID_TYPE_UNRESTRICTED) et ajoute à la DACL SCM une ACE limitée au droit DELETE pour ce SID. Le propriétaire de l'installation est enregistré par SID Windows dans le dossier ProgramData ; il reçoit seulement les droits NTFS de lecture et de suppression, sans droit d'écriture sur le binaire du service.

Lors de la désinstallation, l'application envoie service.uninstall sur le canal local. Le service vérifie l'identité réelle du client par impersonation du named pipe et compare son SID au SID propriétaire enregistré. Il marque ensuite sa propre entrée SCM pour suppression avec son SID dédié, puis s'arrête. Le callback attend la sortie du processus, vérifie que l'entrée SCM n'existe plus, valide le marqueur et l'absence de reparse points, puis supprime le payload avec les droits NTFS limités du propriétaire.

Les installations antérieures à cette migration ne possèdent pas nécessairement le SID propriétaire, la DACL de suppression ou le droit SCM du SID de service. Elles doivent d'abord être mises à niveau par le mécanisme d'installation Mods ; si ces prérequis ne sont pas présents, le callback échoue de façon sûre et journalise UNINSTALL_INCOMPLETE plutôt que de tenter une élévation ou une suppression non vérifiée.

La validation CI ne prouve pas le comportement des DACL SCM/NTFS, de l'impersonation du named pipe ni du cycle réel d'arrêt/suppression. Ces points exigent les scénarios P0-07/P1-01 sur Windows.


### Récupération bornée d'un service arrêté

Le callback vérifie d'abord le marqueur CENTRUM, le SID propriétaire, la présence du binaire et l'absence de points de réanalyse. Si ces contrôles passent, il peut démarrer un service arrêté grâce à une ACE SCM limitée au droit START (RP) accordée au seul SID propriétaire. Le SID virtuel du service conserve exclusivement son droit DELETE ; le propriétaire ne reçoit ni STOP, ni CHANGE_CONFIG, ni droit d'écriture sur le binaire.

Le démarrage est conditionnel : un service déjà en démarrage est seulement attendu, un service en arrêt ou dans un état incohérent est refusé. La vérification SCM est bornée à quatre secondes, l'échange IPC à six secondes et l'attente de disparition à huit secondes. Si le service n'est pas prêt dans ces fenêtres, le callback journalise UNINSTALL_INCOMPLETE et laisse le payload intact. Les anciennes installations sans SID/ACL migrés ne sont jamais démarrées automatiquement.


Après un démarrage SCM réussi, le client IPC réessaie brièvement l'ouverture du canal nommé pendant au plus 5,5 secondes. Cela couvre le décalage entre l'état SCM `RUNNING` et la disponibilité effective du listener IPC. Chaque tentative utilise un nouveau handle ; une fois connecté, l'identité du processus serveur est vérifiée avant d'envoyer la commande. Le budget reste inclus dans le timeout global IPC de six secondes.
