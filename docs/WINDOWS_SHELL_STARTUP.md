# CENTRUM — identité Windows, zone de notification et démarrage

> Branche de travail : `FRONTEND-iA` uniquement.  
> État : correctifs de code intégrés, validation CI et mesure sur Windows utilisateur encore requises.

## Symptômes suivis

1. Plusieurs entrées CENTRUM dans la page de personnalisation des icônes de la zone de notification.
2. Entrée CENTRUM en casse `Centrum` dans Gestionnaire des tâches > Applications de démarrage.
3. Impact de démarrage Windows signalé comme élevé.

## Modifications intégrées

### Identité de l'application

- L'application définit désormais un AppUserModelID stable : `Ulai12.CENTRUM`.
- Cette identité ne change pas avec les versions et permet à Windows de regrouper plus proprement les éléments associés à l'application.
- Elle ne nettoie pas rétroactivement les anciennes entrées que Windows a déjà conservées dans son cache de notification.

### Icône de notification

- Le tooltip est désormais constant : `CENTRUM`, au lieu de changer entre « actif » et « en pause ».
- L'inscription est protégée par un état local afin de ne pas ajouter plusieurs fois l'icône pour la même instance.
- L'identité HWND/ID de l'instance est supprimée avant une nouvelle inscription, puis l'ajout est vérifié avec un fallback de modification.
- La suppression à la fermeture est exécutée uniquement si l'inscription a réussi.

**Limite importante :** Windows conserve parfois des entrées historiques d'applications et d'anciens chemins dans sa liste de personnalisation. L'application ne doit pas effacer globalement `IconStreams` ou `PastIconsStream`, car cela supprimerait l'historique d'autres logiciels. Les anciennes lignes CENTRUM peuvent donc rester visibles jusqu'à ce que le cache de Windows soit actualisé selon la procédure officielle/du tutoriel fourni par l'utilisateur.

### Nom dans les applications de démarrage

- Le nom de valeur Run est désormais `CENTRUM`.
- Au lancement, l'application migre l'ancienne valeur `Centrum` en recréant la valeur avec la casse canonique.
- L'état binaire correspondant dans `StartupApproved\\Run` est conservé lors de cette migration.
- Le chemin de l'exécutable est conservé ; l'application ne modifie aucune autre entrée de démarrage.

### Impact au démarrage

- La recherche automatique de mises à jour est repoussée de 45 secondes après le lancement.
- Le but est de sortir l'activité réseau et le travail du vérificateur de la fenêtre de mesure initiale de Windows.
- Aucun code ne peut forcer Task Manager à afficher « faible » : l'impact est calculé par Windows selon les ressources mesurées sur la machine.
- Il faut mesurer plusieurs démarrages à froid avec la même version et les mêmes paramètres pour confirmer une amélioration. La valeur « impact élevé » ne peut pas être déclarée corrigée depuis la CI.

## Vérifications requises

1. Installer la build sur un profil Windows de test et vérifier que le Run value apparaît exactement comme `CENTRUM`.
2. Vérifier que l'état activé/désactivé de l'entrée de démarrage est conservé après migration.
3. Lancer/fermer CENTRUM plusieurs fois et vérifier qu'une seule icône active est inscrite.
4. Basculer le centrage automatique et vérifier que le tooltip reste `CENTRUM`.
5. Contrôler la liste « Autres icônes de la zone de notification » après actualisation du cache Windows ; les anciennes entrées historiques peuvent nécessiter un nettoyage manuel ciblé.
6. Comparer l'impact de démarrage dans le Gestionnaire des tâches après plusieurs redémarrages à froid ; consigner les mesures CPU, disque et durée avant/après.

## CI

Le script `scripts/Test-ModsArchitecture.ps1` vérifie maintenant les invariants d'identité Windows, de casse du Run value, de tooltip stable et de vérification de mise à jour différée.

## Release notes

Ces changements sont intégrés à la préparation 0.017. Ils ne constituent pas une release publiée. La CI doit réussir et les validations Windows réelles doivent être terminées avant de présenter le problème comme résolu.
