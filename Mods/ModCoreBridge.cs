using System.Runtime.InteropServices;
using System.Text;

namespace Centrum.Mods;

/// <summary>
/// Pont explicite entre l'application WinUI et la bibliothèque Rust ModCore.
/// La DLL est chargée uniquement depuis le sous-dossier native du package CENTRUM.
/// Ce composant ne doit pas être référencé par le service Windows privilégié.
/// </summary>
public static class ModCoreBridge
{
    private const uint ExpectedAbiVersion = 1;
    private const int MaximumManifestBytes = 1_048_576;
    private static IntPtr _libraryHandle;
    private static ValidateManifestDelegate? _validateManifest;
    private static InstallPackageDelegate? _installPackage;
    private static InspectPeX64Delegate? _inspectPeX64;
    private static CenterAxisDelegate? _centerAxis;
    private static EnumerateProcessesDelegate? _enumerateProcesses;
    private static string? _unavailableReason;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate uint GetAbiVersionDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CenterAxisDelegate(int start, int end, int contentSize);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ProcessEntryCallback(uint processId, IntPtr executableName, nuint characterCount, IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int EnumerateProcessesDelegate(ProcessEntryCallback callback, IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ValidateManifestDelegate(IntPtr data, nuint length);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int InstallPackageDelegate(IntPtr archivePath, nuint archivePathLength, IntPtr installRoot, nuint installRootLength);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int InspectPeX64Delegate(IntPtr filePath, nuint filePathLength, IntPtr outSha256Hex, nuint outSha256Capacity);

    static ModCoreBridge()
    {
        string libraryPath = Path.Combine(AppContext.BaseDirectory, "native", "centrum_mod_core.dll");
        if (!File.Exists(libraryPath))
        {
            _unavailableReason = $"Bibliothèque Rust absente : {libraryPath}";
            return;
        }

        try
        {
            IntPtr handle = NativeLibrary.Load(libraryPath);
            try
            {
                IntPtr versionExport = NativeLibrary.GetExport(handle, "centrum_mod_core_abi_version");
                IntPtr validateExport = NativeLibrary.GetExport(handle, "centrum_mod_validate_manifest_json");
                IntPtr installExport = NativeLibrary.GetExport(handle, "centrum_mod_install_package");
                IntPtr centerAxisExport = NativeLibrary.GetExport(handle, "centrum_mod_center_axis");
                bool hasProcessEnumeration = NativeLibrary.TryGetExport(handle, "centrum_mod_enumerate_processes", out IntPtr enumerateProcessesExport);
                var getVersion = Marshal.GetDelegateForFunctionPointer<GetAbiVersionDelegate>(versionExport);
                uint actualVersion = getVersion();
                if (actualVersion != ExpectedAbiVersion)
                {
                    throw new InvalidOperationException(
                        $"Version ABI ModCore incompatible : {actualVersion}, attendue : {ExpectedAbiVersion}.");
                }

                _validateManifest = Marshal.GetDelegateForFunctionPointer<ValidateManifestDelegate>(validateExport);
                _installPackage = Marshal.GetDelegateForFunctionPointer<InstallPackageDelegate>(installExport);
                if (NativeLibrary.TryGetExport(handle, "centrum_mod_inspect_pe_x64", out IntPtr inspectExport))
                    _inspectPeX64 = Marshal.GetDelegateForFunctionPointer<InspectPeX64Delegate>(inspectExport);
                _centerAxis = Marshal.GetDelegateForFunctionPointer<CenterAxisDelegate>(centerAxisExport);
                _enumerateProcesses = hasProcessEnumeration
                    ? Marshal.GetDelegateForFunctionPointer<EnumerateProcessesDelegate>(enumerateProcessesExport)
                    : null;
                _libraryHandle = handle;
            }
            catch
            {
                NativeLibrary.Free(handle);
                throw;
            }
        }
        catch (Exception exception)
        {
            _validateManifest = null;
            _installPackage = null;
            _inspectPeX64 = null;
            _centerAxis = null;
            _enumerateProcesses = null;
            _unavailableReason = $"ModCore indisponible : {exception.Message}";
        }
    }

    public static bool IsAvailable => _validateManifest is not null;
    public static string? UnavailableReason => _unavailableReason;

    /// <summary>Calcule une coordonnée centrée via le cœur natif Rust, avec repli local sûr.</summary>
    public static int CenterAxis(int start, int end, int contentSize)
    {
        CenterAxisDelegate? calculator = _centerAxis;
        if (calculator is not null)
            return calculator(start, end, contentSize);

        if (end <= start || contentSize <= 0)
            return start;
        long centered = (long)start + Math.Max(0L, (long)end - start - contentSize) / 2;
        return (int)Math.Clamp(centered, int.MinValue, int.MaxValue);
    }

    /// <summary>Énumère les processus via Rust. Le callback Win32 reste synchrone et ne conserve aucun pointeur natif.</summary>
    public static bool TryEnumerateProcesses(out IReadOnlyList<(uint ProcessId, string ProcessName)> processes)
    {
        var results = new List<(uint ProcessId, string ProcessName)>();
        EnumerateProcessesDelegate? enumerator = _enumerateProcesses;
        if (enumerator is null)
        {
            processes = results;
            return false;
        }

        ProcessEntryCallback callback = (processId, executableName, characterCount, _) =>
        {
            try
            {
                string? name = executableName == IntPtr.Zero || characterCount == 0
                    ? null
                    : Marshal.PtrToStringUni(executableName, checked((int)characterCount));
                if (!string.IsNullOrWhiteSpace(name))
                    results.Add((processId, name));
            }
            catch
            {
                // Une entrée invalide ne doit pas interrompre l'énumération native.
            }
        };

        try
        {
            int count = enumerator(callback, IntPtr.Zero);
            processes = results;
            return count >= 0;
        }
        catch
        {
            processes = Array.Empty<(uint ProcessId, string ProcessName)>();
            return false;
        }
    }

    /// <summary>Valide un manifeste avec le cœur Rust, sans exécuter ni installer le mod.</summary>
    public static ModCoreValidationResult ValidateManifestJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        ValidateManifestDelegate? validator = _validateManifest;
        if (validator is null)
        {
            return new ModCoreValidationResult(false, false, -1000,
                _unavailableReason ?? "Le cœur Rust ModCore n'est pas chargé.");
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(json);
        if (utf8.Length == 0 || utf8.Length > MaximumManifestBytes)
        {
            return new ModCoreValidationResult(true, false, -1001,
                "Le manifeste doit contenir entre 1 octet et 1 Mio.");
        }

        IntPtr buffer = IntPtr.Zero;
        try
        {
            buffer = Marshal.AllocHGlobal(utf8.Length);
            Marshal.Copy(utf8, 0, buffer, utf8.Length);
            int result = validator(buffer, (nuint)utf8.Length);
            return result == 0
                ? new ModCoreValidationResult(true, true, 0, "Manifeste valide.")
                : new ModCoreValidationResult(true, false, result, DescribeError(result));
        }
        catch (Exception exception)
        {
            return new ModCoreValidationResult(true, false, -1002,
                $"Échec de l'appel natif ModCore : {exception.Message}");
        }
        finally
        {
            if (buffer != IntPtr.Zero)
                Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// Installe un package ZIP dans le répertoire utilisateur géré par CENTRUM.
    /// La bibliothèque vérifie le manifeste, les chemins et les SHA-256 avant publication.
    /// Aucun code du package n'est exécuté.
    /// </summary>
    public static ModCoreInstallResult InstallPackage(string packagePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packagePath);

        InstallPackageDelegate? installer = _installPackage;
        if (installer is null)
        {
            return new ModCoreInstallResult(false, false, -1000,
                _unavailableReason ?? "Le cœur Rust ModCore n'est pas chargé.");
        }

        string fullPackagePath;
        try
        {
            fullPackagePath = Path.GetFullPath(packagePath);
            if (!File.Exists(fullPackagePath) ||
                !string.Equals(Path.GetExtension(fullPackagePath), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                return new ModCoreInstallResult(true, false, -1003,
                    "Sélectionne une archive ZIP existante.");
            }
        }
        catch (Exception exception)
        {
            return new ModCoreInstallResult(true, false, -1004,
                $"Chemin du package invalide : {exception.Message}");
        }

        string installRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CENTRUM",
            "Mods");

        IntPtr archiveBuffer = IntPtr.Zero;
        IntPtr rootBuffer = IntPtr.Zero;
        try
        {
            archiveBuffer = Marshal.StringToCoTaskMemUTF8(fullPackagePath);
            rootBuffer = Marshal.StringToCoTaskMemUTF8(installRoot);
            int result = installer(
                archiveBuffer,
                (nuint)Encoding.UTF8.GetByteCount(fullPackagePath),
                rootBuffer,
                (nuint)Encoding.UTF8.GetByteCount(installRoot));

            return result == 0
                ? new ModCoreInstallResult(true, true, 0, $"Package installé dans : {installRoot}")
                : new ModCoreInstallResult(true, false, result, DescribeInstallError(result));
        }
        catch (Exception exception)
        {
            return new ModCoreInstallResult(true, false, -1005,
                $"Échec de l'installation ModCore : {exception.Message}");
        }
        finally
        {
            if (archiveBuffer != IntPtr.Zero)
                Marshal.FreeCoTaskMem(archiveBuffer);
            if (rootBuffer != IntPtr.Zero)
                Marshal.FreeCoTaskMem(rootBuffer);
        }
    }

    public static (bool IsValidX64, string? Sha256, bool UsedRust) InspectPeX64(string filePath)
    {
        InspectPeX64Delegate? inspector = _inspectPeX64;
        if (inspector is not null)
        {
            IntPtr pathBuf = IntPtr.Zero;
            IntPtr hashBuf = IntPtr.Zero;
            try
            {
                byte[] utf8 = Encoding.UTF8.GetBytes(filePath);
                pathBuf = Marshal.AllocHGlobal(utf8.Length);
                Marshal.Copy(utf8, 0, pathBuf, utf8.Length);
                hashBuf = Marshal.AllocHGlobal(64);

                int code = inspector(pathBuf, (nuint)utf8.Length, hashBuf, 64);
                if (code == 0)
                {
                    string sha = Marshal.PtrToStringUTF8(hashBuf, 64) ?? string.Empty;
                    return (true, sha.ToUpperInvariant(), true);
                }
                return (false, null, true);
            }
            catch
            {
            }
            finally
            {
                if (pathBuf != IntPtr.Zero) Marshal.FreeHGlobal(pathBuf);
                if (hashBuf != IntPtr.Zero) Marshal.FreeHGlobal(hashBuf);
            }
        }

        if (!ModDllInjector.Is64BitDll(filePath))
            return (false, null, false);

        using var stream = File.OpenRead(filePath);
        string fallbackSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
        return (true, fallbackSha, false);
    }

    private static string DescribeInstallError(int code) => code switch
    {
        -30 => "Chemin d'archive ou dossier d'installation invalide.",
        -31 => "Un chemin contient un encodage UTF-8 invalide.",
        -32 => "L'empreinte SHA-256 d'un fichier ne correspond pas au manifeste.",
        -33 => "Le manifeste du package est invalide.",
        -34 => "L'archive contient un chemin ou un fichier interdit, manquant ou inattendu.",
        -35 => "Les limites de taille ou de nombre d'entrées sont dépassées.",
        -36 => "Le dossier cible n'est pas un dossier d'installation CENTRUM valide.",
        -37 => "La transaction a échoué ; consulte le dossier de sauvegarde avant toute nouvelle tentative.",
        -38 => "Erreur d'accès au fichier ou au dossier pendant l'installation.",
        -127 => "Le cœur Rust a intercepté une panique pendant l'installation.",
        _ => $"Erreur d'installation ModCore inconnue ({code})."
    };

    private static string DescribeError(int code) => code switch
    {
        -1 => "Paramètres du buffer invalides ou manifeste vide/trop volumineux.",
        -2 => "JSON invalide ou encodage UTF-8 incorrect.",
        -3 => "Version de schéma non prise en charge.",
        -4 => "Identifiant de mod invalide.",
        -5 => "Nom de mod invalide.",
        -6 => "Éditeur invalide.",
        -7 => "Version SemVer invalide.",
        -8 => "Description invalide.",
        -9 => "Point d'entrée invalide.",
        -10 => "Architecture non prise en charge.",
        -11 => "Permission inconnue ou interdite.",
        -12 => "Cible de processus invalide.",
        -13 => "Chemin de fichier non sûr.",
        -14 => "Empreinte SHA-256 mal formée.",
        -15 => "Chemin de fichier dupliqué.",
        -16 => "Point d'entrée absent de la liste des fichiers.",
        -17 => "Un mod natif doit déclarer explicitement ses processus cibles.",
        -127 => "Le cœur Rust a intercepté une panique pendant la validation.",
        _ => $"Erreur ModCore inconnue ({code})."
    };
}

public sealed record ModCoreValidationResult(bool IsAvailable, bool IsValid, int ErrorCode, string Message);

public sealed record ModCoreInstallResult(bool IsAvailable, bool Succeeded, int ErrorCode, string Message);
