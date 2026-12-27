# CENTRUM Diagnostic Sample Mod

Package de démonstration inoffensif destiné à tester la chaîne d'import CENTRUM.

- Identifiant : `centrum.sample.diagnostic`
- Modèle : `tool`
- Architecture déclarée : `x64`
- Permissions : aucune
- Contenu : un fichier JSON de diagnostic inerte.
- Exécution : **aucune**. La version actuelle de CENTRUM importe, valide et installe le package, mais n'exécute pas encore les mods.

Le manifeste final et son SHA-256 sont générés par `scripts/New-SampleModPackage.ps1`. Le ZIP généré peut être importé depuis la page Mods pour vérifier la validation du manifeste, l'intégrité, l'installation transactionnelle et l'affichage du package installé.

Le SHA-256 confirme que le contenu correspond au manifeste ; il ne prouve pas l'identité de l'éditeur ni l'authenticité du package.
