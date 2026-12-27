namespace Centrum.Mods;

/// <summary>
/// Catalogue initial embarqué. Les métadonnées sont statiques pour éviter de dépendre
/// d'un service réseau au démarrage de CENTRUM.
/// </summary>
public static class ModCatalog
{
    public static ModManifest DragDropNormalizer { get; } = new(
        Id: "krlvm.drag-drop-normalizer",
        Name: "DragDropNormalizer",
        Summary: "Personnalise l'overlay de glisser-déposer de Windows 11.",
        Description: "Petit utilitaire Windows qui remplace la bitmap utilisée par le thème DragDrop. Le programme applique la modification à la ressource graphique chargée en mémoire, puis se termine. L'effet reste en place jusqu'au redémarrage de Windows.",
        Publisher: "krlvm",
        Version: "1.0",
        RepositoryUrl: "https://github.com/krlvm/DragDropNormalizer",
        ReleaseUrl: "https://github.com/krlvm/DragDropNormalizer/releases/tag/v1.0",
        License: "GNU General Public License v3.0 (GPL-3.0)",
        LicenseUrl: "https://github.com/krlvm/DragDropNormalizer/blob/master/LICENSE",
        ExecutionModel: "StartupTask — exécution ponctuelle",
        SupportedSystems: "Windows 11 indiqué par le projet source. Les autres versions de Windows ne sont pas confirmées par CENTRUM.",
        RuntimeBehavior: "Ouvre le thème DragDrop de la fenêtre de premier plan, remplace la bitmap de l'overlay en mémoire, libère les ressources et quitte. Ce n'est pas un processus résident.",
        PermissionSummary: "L'exécutable principal est annoncé sans élévation. Le script Install.cmd d'origine demande des droits administrateur pour configurer le démarrage automatique.",
        DistributionSummary: "Archive ZIP publiée par le dépôt upstream. Aucun exécutable tiers n'est embarqué dans CENTRUM dans cette fondation.",
        VerificationSummary: "Dépôt, README, code source et métadonnées de release consultés. Le binaire upstream n'a pas fait l'objet d'un audit de sécurité indépendant par CENTRUM.",
        LastUpstreamRelease: "2022-06-08",
        Capabilities: new[]
        {
            "Personnalisation de l'overlay de glisser-déposer",
            "Application ponctuelle au démarrage",
            "Aucun processus résident nécessaire"
        },
        TechnicalNotes: new[]
        {
            "Le code source utilise OpenThemeData avec la classe de thème DragDrop.",
            "La bitmap de thème est récupérée puis modifiée en mémoire avec les API UxTheme.",
            "La modification n'est pas persistée dans les fichiers système et peut disparaître au redémarrage.",
            "CENTRUM devra conserver l'attribution, la licence GPL-3.0 et les notices requises si le code ou un binaire est redistribué."
        });

    /// <summary>Source de vérité unique des extensions connues par CENTRUM.</summary>
    public static IReadOnlyList<ModManifest> All { get; } = Array.AsReadOnly(new[] { DragDropNormalizer });

    public static ModManifest? FindById(string id) =>
        All.FirstOrDefault(mod => string.Equals(mod.Id, id, StringComparison.OrdinalIgnoreCase));
}
