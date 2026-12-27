using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Centrum.Mods;

/// <summary>
/// Catalogue des extensions connues. Les fichiers Mods/Catalog/*.json sont la source de vérité.
/// Chaque entrée est validée avant d'être exposée à l'interface.
/// </summary>
public static class ModCatalog
{
    private const int SupportedSchemaVersion = 1;
    private const int MaximumCatalogFiles = 128;
    private const int MaximumFileBytes = 64 * 1024;
    private static readonly string CatalogDirectory = Path.Combine(AppContext.BaseDirectory, "Mods", "Catalog");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Disallow
    };
    private static readonly CatalogLoadResult Loaded = Load(CatalogDirectory);

    public static IReadOnlyList<ModManifest> All => Loaded.Manifests;
    public static IReadOnlyList<string> LoadErrors => Loaded.Errors;

    public static ModManifest? FindById(string id) =>
        All.FirstOrDefault(mod => string.Equals(mod.Id, id, StringComparison.OrdinalIgnoreCase));

    public static CatalogLoadResult Load(string directory)
    {
        var manifests = new List<ModManifest>();
        var errors = new List<string>();

        try
        {
            if (!Directory.Exists(directory))
            {
                errors.Add("Dossier du catalogue introuvable.");
                return Result(manifests, errors);
            }

            string[] files = Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
                .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (files.Length > MaximumCatalogFiles)
                errors.Add($"Le catalogue dépasse la limite de {MaximumCatalogFiles} fichiers.");

            foreach (string file in files.Take(MaximumCatalogFiles))
            {
                try
                {
                    var info = new FileInfo(file);
                    if (info.Length <= 0 || info.Length > MaximumFileBytes)
                        throw new InvalidDataException($"taille JSON invalide (maximum {MaximumFileBytes} octets).");

                    var entry = JsonSerializer.Deserialize<CatalogEntry>(File.ReadAllText(file), JsonOptions)
                        ?? throw new InvalidDataException("fichier JSON vide ou nul.");
                    ModManifest manifest = ToManifest(entry);

                    if (manifests.Any(existing =>
                        string.Equals(existing.Id, manifest.Id, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException("identifiant en double : " + manifest.Id + ".");

                    manifests.Add(manifest);
                }
                catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
                {
                    errors.Add(Path.GetFileName(file) + " : " + ex.Message);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            errors.Add("Lecture du catalogue impossible : " + ex.Message);
        }

        return Result(manifests, errors);
    }

    private static CatalogLoadResult Result(List<ModManifest> manifests, List<string> errors) =>
        new(Array.AsReadOnly(manifests.ToArray()), Array.AsReadOnly(errors.ToArray()));

    private static ModManifest ToManifest(CatalogEntry entry)
    {
        if (entry.SchemaVersion != SupportedSchemaVersion)
            throw new InvalidDataException("schemaVersion non pris en charge (" + entry.SchemaVersion + ").");

        if (!Enum.TryParse(entry.ExecutionModel, ignoreCase: false, out ModExecutionModel model)
            || !Enum.IsDefined(model))
            throw new InvalidDataException("executionModel inconnu : " + entry.ExecutionModel + ".");

        string id = Required(entry.Id, nameof(entry.Id));
        if (!Regex.IsMatch(id, "^[a-z0-9][a-z0-9._-]{2,127}$", RegexOptions.CultureInvariant))
            throw new InvalidDataException("id doit respecter le format stable [a-z0-9._-].");

        return new ModManifest(
            Id: id,
            Name: Required(entry.Name, nameof(entry.Name)),
            Summary: Required(entry.Summary, nameof(entry.Summary)),
            Description: Required(entry.Description, nameof(entry.Description)),
            Publisher: Required(entry.Publisher, nameof(entry.Publisher)),
            Version: Required(entry.Version, nameof(entry.Version)),
            RepositoryUrl: RequiredHttps(entry.RepositoryUrl, nameof(entry.RepositoryUrl)),
            ReleaseUrl: RequiredHttps(entry.ReleaseUrl, nameof(entry.ReleaseUrl)),
            License: Required(entry.License, nameof(entry.License)),
            LicenseUrl: RequiredHttps(entry.LicenseUrl, nameof(entry.LicenseUrl)),
            ExecutionModel: model,
            SupportedSystems: Required(entry.SupportedSystems, nameof(entry.SupportedSystems)),
            RuntimeBehavior: Required(entry.RuntimeBehavior, nameof(entry.RuntimeBehavior)),
            PermissionSummary: Required(entry.PermissionSummary, nameof(entry.PermissionSummary)),
            DistributionSummary: Required(entry.DistributionSummary, nameof(entry.DistributionSummary)),
            VerificationSummary: Required(entry.VerificationSummary, nameof(entry.VerificationSummary)),
            LastUpstreamRelease: Required(entry.LastUpstreamRelease, nameof(entry.LastUpstreamRelease)),
            Capabilities: ValidateList(entry.Capabilities, nameof(entry.Capabilities)),
            TechnicalNotes: ValidateList(entry.TechnicalNotes, nameof(entry.TechnicalNotes)));
    }

    private static string Required(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidDataException("champ obligatoire manquant : " + field + ".");
        string normalized = value.Trim();
        if (normalized.Length > 4096)
            throw new InvalidDataException(field + " dépasse la longueur autorisée.");
        return normalized;
    }

    private static string RequiredHttps(string? value, string field)
    {
        string url = Required(value, field);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException(field + " doit être une URL https.");
        return url;
    }

    private static IReadOnlyList<string> ValidateList(string[]? values, string field)
    {
        if (values is null) return Array.Empty<string>();
        if (values.Length > 64)
            throw new InvalidDataException(field + " dépasse 64 éléments.");
        if (values.Any(value => string.IsNullOrWhiteSpace(value) || value.Length > 1024))
            throw new InvalidDataException(field + " contient une valeur vide ou trop longue.");
        return Array.AsReadOnly(values.Select(value => value.Trim()).ToArray());
    }

    public sealed record CatalogLoadResult(IReadOnlyList<ModManifest> Manifests, IReadOnlyList<string> Errors);

    internal sealed class CatalogEntry
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; }
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Summary { get; set; }
        public string? Description { get; set; }
        public string? Publisher { get; set; }
        public string? Version { get; set; }
        public string? RepositoryUrl { get; set; }
        public string? ReleaseUrl { get; set; }
        public string? License { get; set; }
        public string? LicenseUrl { get; set; }
        public string? ExecutionModel { get; set; }
        public string? SupportedSystems { get; set; }
        public string? RuntimeBehavior { get; set; }
        public string? PermissionSummary { get; set; }
        public string? DistributionSummary { get; set; }
        public string? VerificationSummary { get; set; }
        public string? LastUpstreamRelease { get; set; }
        public string[]? Capabilities { get; set; }
        public string[]? TechnicalNotes { get; set; }
    }
}
