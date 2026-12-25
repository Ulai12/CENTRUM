# CENTRUM Mod Service

Service Windows de fondation pour la supervision et le canal IPC de CENTRUM Mods.

- Nom SCM : CentrumModService
- Exécutable : Centrum.ModService.exe
- Canal : CENTRUM.ModService.v1
- Framework : .NET 11 / Windows x64

Le service ne manipule aucune fenêtre interactive et n'exécute pas de commandes arbitraires. Les interactions de bureau appartiennent à l'agent de session. L'installation et la désinstallation via le gestionnaire de services seront ajoutées avec une confirmation UAC explicite.
