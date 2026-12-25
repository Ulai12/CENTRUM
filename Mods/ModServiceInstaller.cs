using System.ComponentModel;
using System.Diagnostics;

namespace Centrum.Mods;

public sealed record ModServiceInstallResult(bool Success, string Message);

public static class ModServiceInstaller
{
    public static async Task<ModServiceInstallResult> InstallAndStartAsync(CancellationToken cancellationToken = default)
    {
        string sourceDirectory = Path.Combine(AppContext.BaseDirectory, "Mods", "Service");
        string sourceExecutable = Path.Combine(sourceDirectory, ModServiceProtocol.ServiceExecutableName);
        if (!File.Exists(sourceExecutable))
            return new(false, "Service : exécutable absent du package. Réinstalle une version contenant CENTRUM Mods.");

        string sc = Path.Combine(Environment.SystemDirectory, "sc.exe");
        bool exists = await ServiceExistsAsync(sc, cancellationToken);
        string escapedSource = sourceDirectory.Replace("'", "''");
        string escapedSc = sc.Replace("'", "''");
        string serviceName = ModServiceProtocol.ServiceName;

        string script = $$"""
$ErrorActionPreference = 'Stop'
$source = '{{escapedSource}}'
$destination = Join-Path $env:ProgramData 'CENTRUM\Mods\Service'
New-Item -ItemType Directory -Path $destination -Force | Out-Null
Copy-Item -Path (Join-Path $source '*') -Destination $destination -Recurse -Force
& icacls.exe $destination /grant 'NT AUTHORITY\LOCAL SERVICE:(OI)(CI)RX' /T | Out-Null
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$binary = Join-Path $destination '{{ModServiceProtocol.ServiceExecutableName}}'
if ({{exists.ToString().ToLowerInvariant()}}) {
    & '{{escapedSc}}' config '{{serviceName}}' 'binPath=' ('"' + $binary + '"') 'start=' 'auto' 'obj=' 'NT AUTHORITY\LocalService'
} else {
    & '{{escapedSc}}' create '{{serviceName}}' 'binPath=' ('"' + $binary + '"') 'start=' 'auto' 'obj=' 'NT AUTHORITY\LocalService' 'DisplayName=' '"CENTRUM Mod Service"'
}
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& '{{escapedSc}}' description '{{serviceName}}' 'Supervision locale de CENTRUM Mods'
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& '{{escapedSc}}' start '{{serviceName}}'
if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 1056) { exit $LASTEXITCODE }
exit 0
""";

        try
        {
            int result = await RunElevatedScriptAsync(script, cancellationToken);
            if (result != 0)
                return new(false, $"Service : Windows a refusé l'installation ou le démarrage (code {result}).");

            for (int attempt = 0; attempt < 12; attempt++)
            {
                if (await ModServiceClient.IsAvailableAsync(cancellationToken))
                    return new(true, "Service : installé et opérationnel (compte LocalService).");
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

    private static async Task<int> RunElevatedScriptAsync(string script, CancellationToken cancellationToken)
    {
        string powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var startInfo = new ProcessStartInfo(powershell)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add(script);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Le processus d'installation du service n'a pas démarré.");
        await process.WaitForExitAsync(cancellationToken);
        return process.ExitCode;
    }
}
