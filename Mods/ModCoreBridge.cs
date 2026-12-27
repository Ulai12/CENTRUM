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
    private static string? _unavailableReason;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate uint GetAbiVersionDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ValidateManifestDelegate(IntPtr data, nuint length);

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
                var getVersion = Marshal.GetDelegateForFunctionPointer<GetAbiVersionDelegate>(versionExport);
                uint actualVersion = getVersion();
                if (actualVersion != ExpectedAbiVersion)
                {
                    throw new InvalidOperationException(
                        $"Version ABI ModCore incompatible : {actualVersion}, attendue : {ExpectedAbiVersion}.");
                }

                _validateManifest = Marshal.GetDelegateForFunctionPointer<ValidateManifestDelegate>(validateExport);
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
            _unavailableReason = $"ModCore indisponible : {exception.Message}";
        }
    }

    public static bool IsAvailable => _validateManifest is not null;
    public static string? UnavailableReason => _unavailableReason;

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
