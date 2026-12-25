# CENTRUM Mod Agent

Agent de session utilisateur pour CENTRUM Mods.

L'agent se connecte au service Windows CentrumModService via le canal nommé CENTRUM.ModService.v1 et envoie un heartbeat périodique. Il est compilé séparément de l'application principale pour permettre à terme de gérer les extensions interactives sans les exécuter dans Session 0.
