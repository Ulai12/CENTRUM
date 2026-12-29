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
