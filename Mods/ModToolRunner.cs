using System.Text.Json;
using System.Security.Cryptography;

namespace Centrum.Mods;

/// <summary>
/// Exécuteur déclaratif très limité pour le modèle Tool.
/// Il interprète uniquement des actions allowlistées ; aucun script, binaire ou code natif du package n'est chargé.
/// </summary>
public static class ModToolRunner
{
    private const int MaximumActionFileBytes = 64 * 1024;
    private const int MaximumActions = 3;

    public sealed record ModToolAction(string Title, string Message);

    public static IReadOnlyList<ModToolAction> LoadActions(string installRoot, string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        ValidateId(id);

        string root = Path.GetFullPath(installRoot);
        EnsurePlainDirectory(root);
        string packageDirectory = Path.GetFullPath(Path.Combine(root, id));
        if (!string.Equals(Path.GetDirectoryName(packageDirectory), root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Le chemin du package sort du répertoire géré.");

        EnsurePlainDirectory(packageDirectory);

        string manifestPath = Path.Combine(packageDirectory, "manifest.json");
        EnsurePlainFile(manifestPath, 1024 * 1024);
        string manifestJson = File.ReadAllText(manifestPath);
        ModCoreValidationResult validation = ModCoreBridge.ValidateManifestJson(manifestJson);
        if (!validation.IsAvailable || !validation.IsValid)
            throw new InvalidDataException($"Le manifeste du package n'est plus valide : {validation.Message}");

        using JsonDocument manifestDocument = JsonDocument.Parse(manifestJson);
        JsonElement manifest = manifestDocument.RootElement;
        if (!string.Equals(manifest.GetProperty("id").GetString(), id, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("L'identifiant du manifeste ne correspond pas au dossier.");
        if (!string.Equals(manifest.GetProperty("executionModel").GetString(), "tool", StringComparison.Ordinal))
            throw new InvalidOperationException("Seuls les packages du modèle Tool sont pris en charge par cet exécuteur.");
        if (manifest.TryGetProperty("permissions", out JsonElement permissions) &&
            permissions.ValueKind == JsonValueKind.Array && permissions.GetArrayLength() != 0)
            throw new InvalidDataException("Le modèle Tool déclaratif ne prend pas en charge les permissions.");

        string entryPoint = manifest.GetProperty("entryPoint").GetString()
            ?? throw new InvalidDataException("Le point d'entrée est absent.");
        ValidateRelativePath(entryPoint);

        string actionPath = Path.GetFullPath(Path.Combine(packageDirectory, entryPoint.Replace('/', Path.DirectorySeparatorChar)));
        string packagePrefix = packageDirectory.EndsWith(Path.DirectorySeparatorChar)
            ? packageDirectory
            : packageDirectory + Path.DirectorySeparatorChar;
        if (!actionPath.StartsWith(packagePrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Le point d'entrée sort du dossier du package.");

        string expectedHash = string.Empty;
        if (!manifest.TryGetProperty("files", out JsonElement files) || files.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("La liste des fichiers du package est absente.");
        foreach (JsonElement file in files.EnumerateArray())
        {
            if (file.ValueKind == JsonValueKind.Object &&
                file.TryGetProperty("path", out JsonElement pathElement) &&
                string.Equals(pathElement.GetString(), entryPoint, StringComparison.OrdinalIgnoreCase))
            {
                expectedHash = file.TryGetProperty("sha256", out JsonElement hashElement)
                    ? hashElement.GetString() ?? string.Empty
                    : string.Empty;
                break;
            }
        }
        if (expectedHash.Length != 64 || !expectedHash.All(Uri.IsHexDigit))
            throw new InvalidDataException("Empreinte SHA-256 du point d'entrée absente ou invalide.");

        EnsureEntryPointPathHasNoReparsePoints(packageDirectory, entryPoint);
        EnsurePlainFile(actionPath, MaximumActionFileBytes);
        byte[] actionBytes = File.ReadAllBytes(actionPath);
        string actualHash = Convert.ToHexString(SHA256.HashData(actionBytes));
        if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Le point d'entrée a changé depuis l'installation : SHA-256 différent.");

        using JsonDocument actionDocument = JsonDocument.Parse(
            actionBytes,
            new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });

        JsonElement document = actionDocument.RootElement;
        RequireOnlyProperties(document, "schemaVersion", "actions");
        if (!document.TryGetProperty("schemaVersion", out JsonElement schema) ||
            schema.ValueKind != JsonValueKind.Number || schema.GetInt32() != 1)
            throw new InvalidDataException("Version du schéma d'actions Tool non prise en charge.");
        if (!document.TryGetProperty("actions", out JsonElement actions) ||
            actions.ValueKind != JsonValueKind.Array ||
            actions.GetArrayLength() is < 1 or > MaximumActions)
            throw new InvalidDataException("Le package doit déclarer entre une et trois actions.");

        var result = new List<ModToolAction>(actions.GetArrayLength());
        foreach (JsonElement action in actions.EnumerateArray())
        {
            RequireOnlyProperties(action, "type", "title", "message");
            string type = RequiredString(action, "type", 32);
            if (!string.Equals(type, "show_message", StringComparison.Ordinal))
                throw new InvalidDataException($"Action Tool non autorisée : {type}");

            string title = RequiredString(action, "title", 80);
            string message = RequiredString(action, "message", 1500);
            result.Add(new ModToolAction(title, message));
        }

        return result;
    }

    private static string RequiredString(JsonElement element, string propertyName, int maximumLength)
    {
        if (!element.TryGetProperty(propertyName, out JsonElement value) ||
            value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"Champ texte requis absent : {propertyName}");

        string text = value.GetString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text) || text.Length > maximumLength)
            throw new InvalidDataException($"Longueur invalide pour le champ : {propertyName}");
        return text;
    }

    private static void RequireOnlyProperties(JsonElement element, params string[] allowed)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Un objet JSON était attendu.");

        var allowedSet = new HashSet<string>(allowed, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!allowedSet.Contains(property.Name) || !seen.Add(property.Name))
                throw new InvalidDataException($"Propriété absente du contrat ou dupliquée : {property.Name}");
        }
    }

    private static void ValidateRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) ||
            path.Contains('\\') || path.Contains(':') ||
            path.Split('/').Any(segment =>
                segment.Length == 0 || segment is "." or ".." ||
                segment.EndsWith('.') || segment.EndsWith(' ') ||
                segment.Any(character => char.IsControl(character) ||
                    character is '<' or '>' or '"' or '|' or '?' or '*')))
            throw new InvalidDataException("Le point d'entrée contient un chemin non sûr.");
    }

    private static void EnsureEntryPointPathHasNoReparsePoints(string packageDirectory, string relativePath)
    {
        string current = packageDirectory;
        string[] segments = relativePath.Split('/');
        for (int index = 0; index < segments.Length; index++)
        {
            current = Path.Combine(current, segments[index]);
            FileAttributes attributes = File.GetAttributes(current);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Les liens et points de réanalyse sont refusés dans le chemin du point d'entrée.");

            bool isLast = index == segments.Length - 1;
            bool isDirectory = (attributes & FileAttributes.Directory) != 0;
            if (isLast == isDirectory)
                throw new InvalidDataException("La structure du chemin du point d'entrée est invalide.");
        }
    }

    private static void EnsurePlainDirectory(string path)
    {
        if (!Directory.Exists(path))
            throw new DirectoryNotFoundException("Dossier du package introuvable.");
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Les liens et points de réanalyse sont refusés.");
    }

    private static void EnsurePlainFile(string path, int maximumBytes)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("Fichier du package introuvable.", path);
        FileAttributes attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) != 0 ||
            (attributes & FileAttributes.Directory) != 0)
            throw new InvalidDataException("Le fichier du package n'est pas un fichier ordinaire.");
        var info = new FileInfo(path);
        if (info.Length <= 0 || info.Length > maximumBytes)
            throw new InvalidDataException("Taille du fichier du package hors limites.");
    }

    private static void ValidateId(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (id.Length is < 3 or > 96 || id.Split('.').Length < 2 ||
            id.Split('.').Any(segment =>
                segment.Length == 0 ||
                !segment.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-') ||
                !char.IsAsciiLetterOrDigit(segment[0]) ||
                !char.IsAsciiLetterOrDigit(segment[^1])))
            throw new ArgumentException("Identifiant de mod invalide.", nameof(id));
    }
}
