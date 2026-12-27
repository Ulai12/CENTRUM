using System.Text.Json;

namespace Centrum.Mods;

/// <summary>
/// Persistance locale des préférences de cycle de vie des packages.
/// L'état activé/désactivé n'entraîne aucune exécution de code dans cette version.
/// </summary>
public static class ModLifecycleStore
{
    private const int StateSchemaVersion = 1;
    private const int MaximumStateBytes = 256 * 1024;
    private const int MaximumPackageEntries = 4096;
    private static readonly object Sync = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private sealed class StateDocument
    {
        public StateDocument() { }

        public int SchemaVersion { get; set; } = StateSchemaVersion;
        public List<ModLifecycleEntry> Mods { get; set; } = new();
    }

    public sealed class ModLifecycleEntry
    {
        public string Id { get; set; } = string.Empty;
        public bool Enabled { get; set; }
        public DateTimeOffset UpdatedAtUtc { get; set; }
    }

    public static bool IsEnabled(string id)
    {
        ValidateId(id);
        lock (Sync)
        {
            return LoadState().Mods.FirstOrDefault(
                entry => string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase))?.Enabled ?? false;
        }
    }

    public static void SetEnabled(string id, bool enabled)
    {
        ValidateId(id);
        lock (Sync)
        {
            StateDocument state = LoadState();
            ModLifecycleEntry? entry = state.Mods.FirstOrDefault(
                item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));

            if (entry is null)
            {
                entry = new ModLifecycleEntry { Id = id };
                state.Mods.Add(entry);
            }

            entry.Enabled = enabled;
            entry.UpdatedAtUtc = DateTimeOffset.UtcNow;
            SaveState(state);
        }
    }

    /// <summary>
    /// Retire un package du dossier actif en le déplaçant dans .removed.
    /// Le contenu n'est ni exécuté ni supprimé définitivement.
    /// </summary>
    public static string RemovePackage(string installRoot, string id)
    {
        ValidateId(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);

        lock (Sync)
        {
            string root = Path.GetFullPath(installRoot);
            Directory.CreateDirectory(root);
            EnsurePlainDirectory(root);

            string packagePath = Path.GetFullPath(Path.Combine(root, id));
            if (!string.Equals(Path.GetDirectoryName(packagePath), root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Le chemin du package sort du répertoire géré.");

            if (!Directory.Exists(packagePath))
                throw new DirectoryNotFoundException("Le package n'existe plus dans le répertoire actif.");

            EnsurePackageTreeHasNoReparsePoints(packagePath);

            string removedRoot = Path.Combine(root, ".removed");
            Directory.CreateDirectory(removedRoot);
            EnsurePlainDirectory(removedRoot);

            string destination = Path.Combine(
                removedRoot,
                id + "-" + DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff") + "-" +
                Guid.NewGuid().ToString("N"));

            StateDocument state = LoadState();
            Directory.Move(packagePath, destination);

            state.Mods.RemoveAll(
                entry => string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase));
            SaveState(state);

            return destination;
        }
    }

    private static StateDocument LoadState()
    {
        string path = GetStatePath();
        if (!File.Exists(path))
            return new StateDocument();

        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Le fichier d'état des mods ne peut pas être un lien ou point de réanalyse.");

        var info = new FileInfo(path);
        if (info.Length <= 0 || info.Length > MaximumStateBytes)
            throw new InvalidDataException("Le fichier d'état des mods dépasse la taille autorisée.");

        string json = File.ReadAllText(path);
        StateDocument state = JsonSerializer.Deserialize<StateDocument>(json)
            ?? throw new InvalidDataException("Le fichier d'état des mods est vide ou invalide.");

        if (state.SchemaVersion != StateSchemaVersion || state.Mods is null)
            throw new InvalidDataException("Version du fichier d'état des mods non prise en charge.");

        if (state.Mods.Count > MaximumPackageEntries)
            throw new InvalidDataException("Le fichier d'état contient trop d'entrées.");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ModLifecycleEntry entry in state.Mods)
        {
            ValidateId(entry.Id);
            if (!seen.Add(entry.Id))
                throw new InvalidDataException("Le fichier d'état contient des identifiants dupliqués.");
        }

        return state;
    }

    private static void SaveState(StateDocument state)
    {
        string directory = Path.GetDirectoryName(GetStatePath())!;
        Directory.CreateDirectory(directory);
        EnsurePlainDirectory(directory);

        string path = GetStatePath();
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Le fichier d'état des mods ne peut pas être un lien ou point de réanalyse.");

        string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(state, JsonOptions);
        if (bytes.Length > MaximumStateBytes)
            throw new InvalidDataException("L'état des mods dépasse la taille autorisée.");

        try
        {
            using (var stream = new FileStream(
                temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }

            File.Move(temporaryPath, path, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static string GetStatePath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CENTRUM", "ModState", "installed.json");

    private static void EnsurePackageTreeHasNoReparsePoints(string packagePath)
    {
        EnsurePlainDirectory(packagePath);
        var pending = new Stack<string>();
        pending.Push(packagePath);
        int visited = 0;

        while (pending.Count > 0)
        {
            string current = pending.Pop();
            foreach (string entry in Directory.EnumerateFileSystemEntries(current))
            {
                if (++visited > MaximumPackageEntries)
                    throw new InvalidDataException("Le package contient trop d'éléments pour un retrait sûr.");

                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Le package contient un lien ou point de réanalyse ; retrait refusé.");

                if ((attributes & FileAttributes.Directory) != 0)
                    pending.Push(entry);
            }
        }
    }

    private static void EnsurePlainDirectory(string path)
    {
        FileAttributes attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.Directory) == 0 ||
            (attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Le chemin cible n'est pas un dossier ordinaire géré par CENTRUM.");
        }
    }

    private static void ValidateId(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (id.Length is < 3 or > 96 ||
            id.Split('.').Length < 2 ||
            id.Split('.').Any(segment =>
                segment.Length == 0 ||
                !segment.All(character =>
                    character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-') ||
                !char.IsAsciiLetterOrDigit(segment[0]) ||
                !char.IsAsciiLetterOrDigit(segment[^1])))
        {
            throw new ArgumentException("Identifiant de mod invalide.", nameof(id));
        }
    }
}
