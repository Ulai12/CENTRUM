# CENTRUM Diagnostic Sample Mod

Premier mod de démonstration fonctionnel pour le modèle **Tool déclaratif** de CENTRUM.

- Identifiant : `centrum.sample.diagnostic`
- Modèle : `tool`
- Architecture déclarée : `x64`
- Permissions : aucune
- Action autorisée : `show_message`
- Aucun script, exécutable, module natif, processus enfant ou accès réseau n'est chargé.

Depuis la page Mods :
1. Importer le ZIP généré par `scripts/New-SampleModPackage.ps1`.
2. Le package est validé et installé par ModCore.
3. Utiliser « Autoriser (état) » pour enregistrer la préférence locale.
4. Cliquer sur « Exécuter » pour demander à CENTRUM d'interpréter l'action déclarative et d'afficher le message de diagnostic.
5. Utiliser « Mettre en pause » pour bloquer cette action, ou « Retirer » pour déplacer le package dans `Mods/.removed`.

Le runner accepte uniquement un document JSON de schéma 1 contenant entre une et trois actions `show_message`. Il revalide le manifeste, vérifie que le point d'entrée reste dans le dossier du package, refuse les reparse points et recalcule SHA-256 avant d'interpréter le fichier.

Le SHA-256 confirme l'intégrité du contenu par rapport au manifeste ; il ne prouve pas l'identité de l'éditeur. Ce mod ne démontre pas encore l'exécution de scripts ou de modules natifs.
