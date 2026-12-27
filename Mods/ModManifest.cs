namespace Centrum.Mods;

/// <summary>Modèles d'exécution autorisés par le catalogue CENTRUM.</summary>
public enum ModExecutionModel
{
    Tool,
    StartupTask,
    ResidentProcess,
    WindowExtension,
    NativeProcessMod
}

/// <summary>Libellés français des modèles d'exécution.</summary>
public static class ModExecutionModelDisplay
{
    public static string ToDisplayText(this ModExecutionModel model) => model switch
    {
        ModExecutionModel.Tool => "Outil — processus autonome",
        ModExecutionModel.StartupTask => "StartupTask — exécution ponctuelle",
        ModExecutionModel.ResidentProcess => "ResidentProcess — processus résident",
        ModExecutionModel.WindowExtension => "WindowExtension — liée à une fenêtre",
        ModExecutionModel.NativeProcessMod => "NativeProcessMod — module natif ciblé",
        _ => throw new ArgumentOutOfRangeException(nameof(model), model, "Modèle d'exécution inconnu.")
    };
}

/// <summary>
/// Métadonnées normalisées d'une extension. Les champs de provenance sont affichés séparément
/// des informations de confiance vérifiées par CENTRUM.
/// </summary>
public sealed record ModManifest(
    string Id, string Name, string Summary, string Description, string Publisher, string Version,
    string RepositoryUrl, string ReleaseUrl, string License, string LicenseUrl, ModExecutionModel ExecutionModel,
    string SupportedSystems, string RuntimeBehavior, string PermissionSummary, string DistributionSummary,
    string VerificationSummary, string LastUpstreamRelease, IReadOnlyList<string> Capabilities,
    IReadOnlyList<string> TechnicalNotes);
