# CENTRUM — Configuration distante et déploiement

## Ce qui peut être déployé sans mise à jour de l'application
Une configuration distante peut modifier les valeurs que le programme sait déjà interpréter : activation de fonctionnalités déjà présentes, paramètres visuels prédéfinis, valeurs par défaut, profils et règles compatibles, messages d'information et disponibilité d'options.

Elle ne peut pas ajouter de nouveaux écrans, classes C#, animations inédites, bibliothèques ou comportements qui n'existent pas dans le binaire installé.

## Architecture proposée
1. Un fichier JSON public versionné dans le dépôt, par exemple `remote-config/production.json`.
2. GitHub Actions valide le JSON et le publie sur un endpoint statique HTTPS après un push sur `main`.
3. CENTRUM récupère ce document au démarrage puis à intervalle raisonnable, avec cache local et délai d'expiration.
4. En cas d'absence de réseau, de JSON invalide ou de version incompatible, l'application utilise ses derniers paramètres valides puis ses valeurs locales sûres.
5. Chaque configuration contient un numéro de schéma, une version, une date d'expiration et des indicateurs de fonctionnalités.

## Sécurité et contrôle
- N'exécuter aucun code téléchargé et ne charger aucune DLL distante.
- N'accepter que des clés et types explicitement connus par la version installée.
- Utiliser HTTPS, limiter les tailles, valider strictement le schéma et prévoir un retour arrière.
- Les fonctions expérimentales restent désactivées par défaut.
- Les préférences personnelles de l'utilisateur priment sur les valeurs distantes, sauf choix explicite contraire.
- Les configurations peuvent être déployées progressivement et désactivées rapidement via un kill switch.

## Mises à jour du programme
Les modifications du code passent par GitHub Actions : compilation .NET 11/WinUI 3, vérification de `Centrum.pri`, création des artefacts et publication d'une release Velopack. L'application installée détecte ensuite la nouvelle version et suit le mécanisme de mise à jour existant.

## Limite importante
Ce système rapproche le déploiement de la configuration du modèle Vercel, mais une application Windows native n'est pas un site web : les changements de code exigent toujours un nouveau binaire. La configuration distante ne doit jamais être utilisée comme mécanisme de téléchargement et d'exécution de code.
