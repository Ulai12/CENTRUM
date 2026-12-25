using System.ComponentModel;
using System.Diagnostics;

namespace Centrum.Mods;

public sealed record ModServiceInstallResult(bool Success, string Message);

public static class ModServiceInstaller
{
    public static async Task<ModServiceInstallResult> InstallAndStartAsync(CancellationToken cancellationToken = default)
    {
        string executable = Path.Combine(AppContext.BaseDirectory, "Mods", "Service", ModServiceProtocol.ServiceExecutableName);
        if (!File.Exists(executable))
            return new(false, "Service : exécutable absent du package. Réinstalle une version contenant CENTRUM Mods.");

        string sc = Path.Combine(Environment.SystemDirectory, "sc.exe");
        bool exists = await ServiceExistsAsync(sc, cancellationToken);
        string quotedPath = $"\"{executable}\"";
        string operation = exists
            ? $"config {ModServiceProtocol.ServiceName} binPath= {quotedPath} start= auto"
            : $"create {ModServiceProtocol.ServiceName} binPath= {quotedPath} start= auto DisplayName= \"CENTRUM Mod Service\"";

        try
        {
            int result = await RunElevatedAsync(sc, operation, cancellationToken);
            if (result != 0)
                return new(false, $"Service : Windows a refusé l'opération de configuration (code {result}).");

            _ = await RunElevatedAsync(sc, $"description {ModServiceProtocol.ServiceName} \"Supervision locale de CENTRUM Mods\"", cancellationToken);
            int startResult = await RunElevatedAsync(sc, $"start {ModServiceProtocol.ServiceName}", cancellationToken);
            if (startResult != 0 && startResult != 1056)
                return new(false, $"Service installé, mais son démarrage a échoué (code {startResult}).");

            for (int attempt = 0; attempt < 10; attempt++)
            {
                if (await IsServiceRespondingAsync(cancellationToken))
                    return new(true, "Service : installé et opérationnel.");
                await Task.Delay(500, cancellationToken);
            }

            return new(false, "Service installé, mais le canal local ne répond pas encore. Vérifie l'état du service Windows.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new(false, "Installation annulée : l'autorisation administrateur n'a pas été accordée.");
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or OperationCanceledException)
        {
            return new(false, $"Service : installation impossible ({ex.Message}).");
        }
    }

    private static async Task<bool> ServiceExistsAsync(string sc, CancellationToken cancellationToken)
    {
        using var process = Process.Start(new ProcessStartInfo(sc, $"query {ModServiceProtocol.ServiceName}")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        });
        if (process is null) return false;
        await process.WaitForExitAsync(cancellationToken);
        return process.ExitCode == 0;
    }

    private static async Task<int> RunElevatedAsync(string executable, string arguments, CancellationToken cancellationToken)
    {
        using var process = Process.Start(new ProcessStartInfo(executable, arguments)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        }) ?? throw new InvalidOperationException("Le processus de configuration du service n'a pas démarré.");

        await process.WaitForExitAsync(cancellationToken);
        return process.ExitCode;
    }

    private static async Task<bool> IsServiceRespondingAsync(CancellationToken cancellationToken)
    {
        return await ModServiceClient.IsAvailableAsync(cancellationToken);
    }
}
