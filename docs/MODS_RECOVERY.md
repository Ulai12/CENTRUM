# Récupération manuelle du service CENTRUM Mods

Ce guide concerne uniquement les anciennes installations MSI de CENTRUM qui ont installé le service Mods avant la désactivation temporaire du format MSI.

Les versions actuelles distribuées via Velopack Setup exécutent déjà leur nettoyage avant désinstallation. **Ne lance pas ce script si le service fonctionne encore normalement ou si tu n'as pas identifié une ancienne installation MSI à nettoyer.**

## Procédure

1. Télécharge [Remove-CentrumModService.ps1](../scripts/Remove-CentrumModService.ps1) depuis le dépôt officiel.
2. Ouvre PowerShell en tant qu'administrateur.
3. Exécute le script depuis son dossier :

   ```powershell
   Set-ExecutionPolicy -Scope Process Bypass
   .\Remove-CentrumModService.ps1
   ```

4. Le script vérifie le nom du service, son chemin exécutable, son nom d'affichage, son compte LocalService et, s'il existe, son marqueur de propriété.
5. Il refuse de supprimer un service homonyme qui ne correspond pas à CENTRUM. Il arrête et supprime le service vérifié, attend sa disparition du gestionnaire de services Windows, puis retire uniquement le dossier CENTRUM Mods dans ProgramData.

Si une vérification échoue, le script s'arrête sans supprimer les fichiers. Ne force pas la suppression manuelle d'un service dont le chemin ou l'identité ne correspondent pas.

## Limites

- Le script ne supprime pas les préférences utilisateur dans `%APPDATA%\Centrum`.
- Il ne touche pas aux autres applications, services ou dossiers de ProgramData.
- Les nouvelles versions MSI ne sont pas produites tant que le workflow Windows Installer ne possède pas une action de désinstallation dédiée et testée.
