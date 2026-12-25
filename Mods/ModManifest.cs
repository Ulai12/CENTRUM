namespace Centrum.Mods;

/// <summary>
/// Métadonnées normalisées d'une extension. Les champs de provenance sont affichés séparément
/// des informations de confiance vérifiées par CENTRUM.
/// </summary>
public sealed record ModManifest(
    string Id, string Name, string Summary, string Description, string Publisher, string Version,
    string RepositoryUrl, string ReleaseUrl, string License, string LicenseUrl, string ExecutionModel,
    string SupportedSystems, string RuntimeBehavior, string PermissionSummary, string DistributionSummary,
    string VerificationSummary, string LastUpstreamRelease, IReadOnlyList<string> Capabilities,
    IReadOnlyList<string> TechnicalNotes);
