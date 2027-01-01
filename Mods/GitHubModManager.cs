using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Centrum.Mods;

public sealed record GitHubRepoId(string Owner, string Repo)
{
    public string FullName => $"{Owner}/{Repo}";
    public string DefaultId => $"{Owner}.{Repo}".ToLowerInvariant();
}

public sealed record GitHubReleaseAsset(
    string Name,
    string DownloadUrl,
    long SizeBytes);

public sealed record GitHubReleaseInfo(
    string Owner,
    string Repo,
    string TagName,
    string ReleaseUrl,
    string RepositoryUrl,
    string Description,
    string License,
    IReadOnlyList<GitHubReleaseAsset> Assets);

public sealed class GitHubModDescriptor
{
    public int SchemaVersion { get; set; } = 1;
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Publisher { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string RepositoryUrl { get; set; } = string.Empty;
    public string ReleaseUrl { get; set; } = string.Empty;
    public string License { get; set; } = "Non spécifiée";
    public string AssetName { get; set; } = string.Empty;
    public string AssetSha256 { get; set; } = string.Empty;
    public string ExecutableRelativePath { get; set; } = string.Empty;
    public List<string> AvailableExecutables { get; set; } = [];
    public string Arguments { get; set; } = string.Empty;
    public bool RunAtStartup { get; set; }
    public bool RunAsAdmin { get; set; }
    public DateTimeOffset InstalledAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed record GitHubModLaunchResult(bool Success, int? ProcessId, int? ExitCode, string Message);

public sealed record GitHubInstallOutcome(
    GitHubModDescriptor? ExecutableMod,
    NativeModDescriptor? NativeMod);

public static class GitHubModManager
{
    public const string DescriptorFileName = "centrum-mod.json";
    private const long MaxAssetBytes = 250L * 1024 * 1024;
    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CENTRUM", "0.20.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static string GetInstallRoot() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CENTRUM", "Mods");

    public static bool TryParseRepo(string input, out GitHubRepoId? repoId)
    {
        repoId = null;
        if (string.IsNullOrWhiteSpace(input)) return false;

        string trimmed = input.Trim();
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri))
        {
            if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Host, "www.github.com", StringComparison.OrdinalIgnoreCase))
                return false;

            string[] segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 2) return false;
            return TryCreateRepoId(segments[0], segments[1], out repoId);
        }

        string[] parts = trimmed.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2)
            return TryCreateRepoId(parts[0], parts[1], out repoId);

        return false;
    }

    private static bool TryCreateRepoId(string owner, string repo, out GitHubRepoId? repoId)
    {
        repoId = null;
        if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            repo = repo[..^4];

        if (!Regex.IsMatch(owner, "^[A-Za-z0-9_.-]{1,64}$") ||
            !Regex.IsMatch(repo, "^[A-Za-z0-9_.-]{1,100}$"))
            return false;

        repoId = new GitHubRepoId(owner, repo);
        return true;
    }

    public static async Task<GitHubReleaseInfo> FetchLatestReleaseAsync(GitHubRepoId repoId, CancellationToken cancellationToken = default)
    {
        string repoApi = $"https://api.github.com/repos/{Uri.EscapeDataString(repoId.Owner)}/{Uri.EscapeDataString(repoId.Repo)}";
        string description = $"Projet GitHub {repoId.FullName}";
        string license = "Non spécifiée";
        string repoUrl = $"https://github.com/{repoId.FullName}";

        try
        {
            using HttpResponseMessage repoResp = await Http.GetAsync(repoApi, cancellationToken);
            if (repoResp.IsSuccessStatusCode)
            {
                using JsonDocument repoDoc = JsonDocument.Parse(await repoResp.Content.ReadAsStringAsync(cancellationToken));
                JsonElement root = repoDoc.RootElement;
                if (root.TryGetProperty("description", out var descEl) && descEl.ValueKind == JsonValueKind.String)
                {
                    string? d = descEl.GetString();
                    if (!string.IsNullOrWhiteSpace(d)) description = d;
                }
                if (root.TryGetProperty("html_url", out var urlEl) && urlEl.ValueKind == JsonValueKind.String)
                    repoUrl = urlEl.GetString() ?? repoUrl;
                if (root.TryGetProperty("license", out var licEl) && licEl.ValueKind == JsonValueKind.Object &&
                    licEl.TryGetProperty("spdx_id", out var spdxEl) && spdxEl.ValueKind == JsonValueKind.String)
                {
                    string? s = spdxEl.GetString();
                    if (!string.IsNullOrWhiteSpace(s) && s != "NOASSERTION") license = s;
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Les métadonnées du dépôt sont optionnelles si l'API releases répond.
        }

        JsonDocument? releaseDoc = null;
        string latestApi = $"{repoApi}/releases/latest";
        using (HttpResponseMessage resp = await Http.GetAsync(latestApi, cancellationToken))
        {
            if (resp.IsSuccessStatusCode)
            {
                releaseDoc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(cancellationToken));
            }
            else if ((int)resp.StatusCode == 404)
            {
                using HttpResponseMessage listResp = await Http.GetAsync($"{repoApi}/releases?per_page=1", cancellationToken);
                if (!listResp.IsSuccessStatusCode)
                    throw new InvalidOperationException($"Aucune release trouvée sur GitHub pour {repoId.FullName} (HTTP {(int)listResp.StatusCode}).");

                using var arrDoc = JsonDocument.Parse(await listResp.Content.ReadAsStringAsync(cancellationToken));
                if (arrDoc.RootElement.ValueKind != JsonValueKind.Array || arrDoc.RootElement.GetArrayLength() == 0)
                    throw new InvalidOperationException($"Le dépôt {repoId.FullName} ne publie aucune release exécutable.");

                releaseDoc = JsonDocument.Parse(arrDoc.RootElement[0].GetRawText());
            }
            else
            {
                throw new InvalidOperationException($"Erreur GitHub API (HTTP {(int)resp.StatusCode}) pour {repoId.FullName}.");
            }
        }

        using (releaseDoc)
        {
            JsonElement rel = releaseDoc.RootElement;
            string tag = rel.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "latest") : "latest";
            string htmlUrl = rel.TryGetProperty("html_url", out var htmlEl) ? (htmlEl.GetString() ?? $"{repoUrl}/releases") : $"{repoUrl}/releases";

            var assets = new List<GitHubReleaseAsset>();
            if (rel.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement a in assetsEl.EnumerateArray())
                {
                    string name = a.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? string.Empty) : string.Empty;
                    string url = a.TryGetProperty("browser_download_url", out var uEl) ? (uEl.GetString() ?? string.Empty) : string.Empty;
                    long size = a.TryGetProperty("size", out var sEl) && sEl.TryGetInt64(out long s) ? s : 0;

                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url)) continue;
                    string ext = Path.GetExtension(name).ToLowerInvariant();
                    if (ext is ".zip" or ".exe" or ".dll")
                        assets.Add(new GitHubReleaseAsset(name, url, size));
                }
            }

            if (assets.Count == 0)
                throw new InvalidOperationException($"La release {tag} de {repoId.FullName} ne contient aucun fichier .exe ou .zip.");

            assets = assets
                .OrderByDescending(a => ScoreAsset(a.Name))
                .ToList();

            return new GitHubReleaseInfo(repoId.Owner, repoId.Repo, tag, htmlUrl, repoUrl, description, license, assets);
        }
    }

    private static int ScoreAsset(string name)
    {
        string lower = name.ToLowerInvariant();
        int score = 0;
        if (lower.EndsWith(".zip", StringComparison.Ordinal)) score += 20;
        if (lower.EndsWith(".exe", StringComparison.Ordinal)) score += 15;
        if (lower.EndsWith(".dll", StringComparison.Ordinal)) score += 12;
        if (lower.Contains("x64") || lower.Contains("win64") || lower.Contains("amd64")) score += 10;
        if (lower.Contains("win") || lower.Contains("windows")) score += 5;
        if (lower.Contains("arm64") || lower.Contains("linux") || lower.Contains("mac") || lower.Contains("darwin")) score -= 30;
        if (lower.Contains("source") || lower.Contains("pdb") || lower.Contains("symbols")) score -= 20;
        return score;
    }

    public static async Task<GitHubInstallOutcome> InstallReleaseAssetAsync(
        GitHubReleaseInfo release,
        GitHubReleaseAsset asset,
        ModManifest? catalogManifest = null,
        IReadOnlyList<string>? targetProcesses = null,
        CancellationToken cancellationToken = default)
    {
        if (asset.SizeBytes > MaxAssetBytes)
            throw new InvalidOperationException("L'archive dépasse la taille maximale autorisée (250 Mio).");

        string modId = SanitizeModId(catalogManifest?.Id ?? $"{release.Owner}.{release.Repo}");
        string installRoot = GetInstallRoot();
        Directory.CreateDirectory(installRoot);

        string tempFile = Path.Combine(Path.GetTempPath(), $"centrum-gh-{Guid.NewGuid():N}{Path.GetExtension(asset.Name)}");
        string stagingDir = Path.Combine(installRoot, $".staging-{modId}-{Guid.NewGuid():N}");
        string targetDir = Path.Combine(installRoot, modId);

        try
        {
            using (HttpResponseMessage resp = await Http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                resp.EnsureSuccessStatusCode();
                await using Stream remote = await resp.Content.ReadAsStreamAsync(cancellationToken);
                await using var local = File.Create(tempFile);
                await remote.CopyToAsync(local, cancellationToken);
            }

            string sha256;
            await using (FileStream fs = File.OpenRead(tempFile))
                sha256 = Convert.ToHexString(await SHA256.HashDataAsync(fs, cancellationToken));

            Directory.CreateDirectory(stagingDir);
            string ext = Path.GetExtension(asset.Name).ToLowerInvariant();
            if (ext == ".zip")
            {
                ExtractZipSafely(tempFile, stagingDir);
            }
            else if (ext is ".exe" or ".dll")
            {
                string destFile = Path.Combine(stagingDir, Path.GetFileName(asset.Name));
                File.Copy(tempFile, destFile, overwrite: true);
            }
            else
            {
                throw new InvalidOperationException("Seuls les fichiers .zip, .exe et .dll sont pris en charge.");
            }

            List<string> exes = Directory
                .EnumerateFiles(stagingDir, "*.exe", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(stagingDir, path).Replace('\\', '/'))
                .OrderByDescending(rel => ScoreExecutable(rel, release.Repo))
                .ToList();

            List<string> dlls = Directory
                .EnumerateFiles(stagingDir, "*.dll", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(stagingDir, path).Replace('\\', '/'))
                .ToList();

            if (exes.Count > 0 && ext != ".dll")
            {
                var descriptor = new GitHubModDescriptor
                {
                    Id = modId,
                    Name = catalogManifest?.Name ?? release.Repo,
                    Version = release.TagName.TrimStart('v', 'V'),
                    Publisher = catalogManifest?.Publisher ?? release.Owner,
                    Summary = catalogManifest?.Summary ?? release.Description,
                    RepositoryUrl = catalogManifest?.RepositoryUrl ?? release.RepositoryUrl,
                    ReleaseUrl = release.ReleaseUrl,
                    License = catalogManifest?.License ?? release.License,
                    AssetName = asset.Name,
                    AssetSha256 = sha256,
                    ExecutableRelativePath = exes[0],
                    AvailableExecutables = exes,
                    InstalledAtUtc = DateTimeOffset.UtcNow
                };

                string descriptorPath = Path.Combine(stagingDir, DescriptorFileName);
                await File.WriteAllTextAsync(descriptorPath, JsonSerializer.Serialize(descriptor, JsonOptions), cancellationToken);

                if (Directory.Exists(targetDir))
                    ModLifecycleStore.RemovePackage(installRoot, modId);

                Directory.Move(stagingDir, targetDir);
                ModLifecycleStore.SetEnabled(modId, true);
                return new GitHubInstallOutcome(descriptor, null);
            }

            string? x64Dll = dlls.FirstOrDefault(rel => ModDllInjector.Is64BitDll(Path.Combine(stagingDir, rel.Replace('/', Path.DirectorySeparatorChar))));
            if (x64Dll is not null)
            {
                var nativeDescriptor = new NativeModDescriptor
                {
                    Id = modId,
                    Name = catalogManifest?.Name ?? release.Repo,
                    Version = release.TagName.TrimStart('v', 'V'),
                    Publisher = catalogManifest?.Publisher ?? release.Owner,
                    Summary = catalogManifest?.Summary ?? release.Description,
                    DllRelativePath = x64Dll,
                    Sha256 = sha256,
                    TargetProcesses = NativeModManager.NormalizeTargets(targetProcesses ?? new[] { "explorer.exe" }),
                    RepositoryUrl = catalogManifest?.RepositoryUrl ?? release.RepositoryUrl,
                    ReleaseUrl = release.ReleaseUrl,
                    InstalledAtUtc = DateTimeOffset.UtcNow
                };

                string nativePath = Path.Combine(stagingDir, NativeModManager.DescriptorFileName);
                await File.WriteAllTextAsync(nativePath, JsonSerializer.Serialize(nativeDescriptor, JsonOptions), cancellationToken);

                if (Directory.Exists(targetDir))
                    ModLifecycleStore.RemovePackage(installRoot, modId);

                Directory.Move(stagingDir, targetDir);
                ModLifecycleStore.SetEnabled(modId, true);
                return new GitHubInstallOutcome(null, nativeDescriptor);
            }

            throw new InvalidOperationException("Aucun exécutable (.exe) ou bibliothèque x64 (.dll) trouvé dans le package téléchargé.");
        }
        finally
        {
            try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, recursive: true); } catch { }
        }
    }

    private static int ScoreExecutable(string relativePath, string repoName)
    {
        string fileName = Path.GetFileNameWithoutExtension(relativePath).ToLowerInvariant();
        string lowerRepo = repoName.ToLowerInvariant();
        int score = 0;
        if (fileName == lowerRepo) score += 30;
        if (fileName.Contains(lowerRepo)) score += 15;
        if (!relativePath.Contains('/')) score += 10;
        if (fileName.Contains("unins") || fileName.Contains("setup") || fileName.Contains("crash")) score -= 25;
        return score;
    }

    private static void ExtractZipSafely(string zipPath, string destinationDir)
    {
        string fullDest = Path.GetFullPath(destinationDir);
        if (!fullDest.EndsWith(Path.DirectorySeparatorChar))
            fullDest += Path.DirectorySeparatorChar;

        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            string targetPath = Path.GetFullPath(Path.Combine(fullDest, entry.FullName));
            if (!targetPath.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Chemin non sûr détecté dans l'archive : {entry.FullName}");

            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            entry.ExtractToFile(targetPath, overwrite: true);
        }
    }

    private static string SanitizeModId(string raw)
    {
        string clean = Regex.Replace(raw.Trim().ToLowerInvariant(), @"[^a-z0-9._-]", "-");
        return clean.Length >= 3 ? clean[..Math.Min(clean.Length, 120)] : $"mod-{Guid.NewGuid():N}"[..12];
    }

    public static IReadOnlyList<GitHubModDescriptor> LoadInstalledMods(string installRoot)
    {
        var list = new List<GitHubModDescriptor>();
        if (!Directory.Exists(installRoot)) return list;

        foreach (string dir in Directory.EnumerateDirectories(installRoot))
        {
            try
            {
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                    continue;

                string descriptorPath = Path.Combine(dir, DescriptorFileName);
                if (!File.Exists(descriptorPath)) continue;

                var descriptor = JsonSerializer.Deserialize<GitHubModDescriptor>(
                    File.ReadAllText(descriptorPath), JsonOptions);
                if (descriptor is null || string.IsNullOrWhiteSpace(descriptor.Id)) continue;

                list.Add(descriptor);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // Ignorer les fiches corrompues
            }
        }

        return list.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static bool IsInstalled(string id)
    {
        string dir = Path.Combine(GetInstallRoot(), id);
        return File.Exists(Path.Combine(dir, DescriptorFileName));
    }

    public static void SaveDescriptor(string installRoot, GitHubModDescriptor descriptor)
    {
        string dir = Path.Combine(installRoot, descriptor.Id);
        if (!Directory.Exists(dir))
            throw new DirectoryNotFoundException($"Dossier du mod introuvable : {descriptor.Id}");

        string path = Path.Combine(dir, DescriptorFileName);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(descriptor, JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }

    public static GitHubModLaunchResult LaunchMod(string installRoot, GitHubModDescriptor descriptor)
    {
        if (!ModLifecycleStore.IsEnabled(descriptor.Id))
            return new(false, null, null, $"Le mod {descriptor.Name} est en pause. Activez-le avant de le lancer.");

        string modDir = Path.GetFullPath(Path.Combine(installRoot, descriptor.Id));
        string modPrefix = modDir.EndsWith(Path.DirectorySeparatorChar) ? modDir : modDir + Path.DirectorySeparatorChar;
        string exePath = Path.GetFullPath(Path.Combine(modDir, descriptor.ExecutableRelativePath.Replace('/', Path.DirectorySeparatorChar)));

        if (!exePath.StartsWith(modPrefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(exePath))
            return new(false, null, null, $"Exécutable introuvable : {descriptor.ExecutableRelativePath}");

        try
        {
            var startInfo = new ProcessStartInfo(exePath)
            {
                Arguments = descriptor.Arguments ?? string.Empty,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? modDir,
                UseShellExecute = descriptor.RunAsAdmin,
                Verb = descriptor.RunAsAdmin ? "runas" : string.Empty
            };

            using var process = Process.Start(startInfo);
            if (process is null)
                return new(false, null, null, "Le processus n'a pas pu être démarré.");

            return new(true, process.Id, null, $"{descriptor.Name} lancé (PID {process.Id}).");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new(false, null, null, "Lancement annulé : élévation administrateur refusée.");
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException)
        {
            return new(false, null, null, $"Erreur au lancement : {ex.Message}");
        }
    }
}
