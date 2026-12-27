# CENTRUM Mod Agent

Agent de session utilisateur de CENTRUM Mods, compilé séparément de l'application principale pour éviter d'exécuter les interactions de bureau dans Session 0.

- Exécutable : `CENTRUM.ModAgent.exe`
- Canal : `CENTRUM.ModService.v1`
- Contrats : projet partagé `ModContracts`
- Heartbeat : une connexion périodique, avec délai de réponse maximal de trois secondes.
- Le client vérifie le PID et le chemin du service avant d'accepter ses réponses.
- La réponse doit porter une version de protocole prise en charge et un statut `ok`.

Le service contrôle le PID, la session et le nom du binaire agent, et applique un quota de fréquence aux heartbeats. Cette vérification reste une défense locale partielle tant que les binaires ne sont pas signés et vérifiés par Authenticode.

L'agent ne télécharge, n'installe ni n'exécute encore de mod. Le cycle de vie complet est une étape distincte à implémenter avec provenance, validation de manifeste, permissions explicites, stockage isolé et rollback.
