# CENTRUM Motion System

> Statut : spécification d'implémentation.
> Cible : WinUI 3, C# / .NET 11, XAML et C++/WinRT uniquement si une API native l'exige.

## Principes
CENTRUM adopte un motion design premium, précis et discret, avec une identité Windows propre. Le mouvement clarifie les états et les relations ; il ne retarde jamais les actions fréquentes.

## Architecture
- C# / .NET 11 : logique, préférences, accessibilité et orchestration.
- XAML / WinUI 3 : structure, états, ressources et transitions.
- Windows Composition : animations de rendu, ressorts naturels et effets performants.
- C++/WinRT : uniquement pour une API Windows native non accessible raisonnablement depuis C#.

## Motion
- Navigation : fondus et déplacements courts, continuité seulement si elle a du sens.
- Micro-interactions : états hover, pressed, focused et disabled cohérents.
- Surfaces : profondeur et transparence mesurées, jamais au détriment des performances.
- Données : changements de statut lisibles, sans pulsations décoratives permanentes.

Tokens de départ à valider sur l'application : Instant 100–140 ms, Quick 150–190 ms, Standard 200–260 ms, Spatial 280–360 ms, Emphasis 380–480 ms.

## Dynamic Glass — option facultative
- Le Dynamic Glass est une option esthétique distincte des matériaux Windows actuels (Mica, Mica Alt et Acrylic).
- Il est **désactivé par défaut**.
- Son activation et sa désactivation se font explicitement dans Paramètres > Apparence.
- Si désactivé, CENTRUM conserve le matériau Windows choisi par l'utilisateur et l'interface standard.
- Prévoir un mode de compatibilité automatique si les performances ou les capacités graphiques sont insuffisantes.
- Le verre dynamique ne doit pas être imposé, ni activer de flou ou de transparence coûteuse en arrière-plan.

## Accessibilité et performance
- Respecter les préférences système de réduction des animations et proposer un réglage dans CENTRUM.
- Dans ce mode, remplacer les mouvements spatiaux par des changements d'état instantanés ou des fondus très courts.
- Ne jamais communiquer un état uniquement par le mouvement.
- Préférer Composition aux animations déclenchant des recalculs de layout.
- Pas d'animation permanente sans utilité ; tester sur matériel modeste et plusieurs écrans.

## Déploiement
Les changements de code C#/XAML/native nécessitent une nouvelle compilation et une mise à jour de l'application. Les données et paramètres distants compatibles peuvent être publiés séparément et récupérés sans réinstaller CENTRUM. Voir [REMOTE_CONFIGURATION.md](REMOTE_CONFIGURATION.md).

## Validation
Chaque lot doit préserver le centrage, les raccourcis, la zone de notification, les préférences et le mécanisme de mise à jour. Vérifier compilation, démarrage, consommation mémoire, fluidité et mode mouvement réduit avant publication.

## Références
- Microsoft Composition : https://learn.microsoft.com/windows/apps/develop/composition/composition-animation
- XAML et Visual Layer : https://learn.microsoft.com/windows/apps/develop/composition/using-the-visual-layer-with-xaml
- Connected animations : https://learn.microsoft.com/windows/apps/develop/motion/connected-animation
- Apple Human Interface Guidelines — Motion : https://developer.apple.com/design/human-interface-guidelines/motion
