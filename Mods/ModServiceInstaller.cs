using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Centrum.Mods;

public sealed record ModServiceInstallResult(bool Success, string Message);

public static class ModServiceInstaller
{
    private const string ServiceOwnerToken = "CENTRUM.ModService.v1";
    private const string ServiceDirectoryName = "CENTRUM\\Mods\\Service";

    public static async Task<ModServiceInstallResult> InstallAndStartAsync(CancellationToken cancellationToken = default)
    {
        string sourceDirectory = Path.Combine(AppContext.BaseDirectory, "Mods", "Service");
        string sourceExecutable = Path.Combine(sourceDirectory, ModServiceProtocol.ServiceExecutableName);
        if (!File.Exists(sourceExecutable))
            return new(false, "Service : exécutable absent du package. Réinstalle une version contenant CENTRUM Mods.");

        string sc = Path.Combine(Environment.SystemDirectory, "sc.exe");
        string encodedSource = Convert.ToBase64String(Encoding.UTF8.GetBytes(sourceDirectory));
        string encodedSc = Convert.ToBase64String(Encoding.UTF8.GetBytes(sc));
        string installLogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CENTRUM", "Logs", "ModService-install.log");
        string encodedLogPath = Convert.ToBase64String(Encoding.UTF8.GetBytes(installLogPath));
        string serviceLogDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CENTRUM", "Logs", "Mods");
        string encodedServiceLogDirectory = Convert.ToBase64String(Encoding.UTF8.GetBytes(serviceLogDirectory));
        string serviceName = ModServiceProtocol.ServiceName;

        string script = $$"""
$ErrorActionPreference = 'Stop'
$logPath = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encodedLogPath}}'))
$logDirectory = Split-Path -Parent $logPath
$serviceLogDirectory = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encodedServiceLogDirectory}}'))
New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
New-Item -ItemType Directory -Path $serviceLogDirectory -Force | Out-Null
$logAclOutput = @(& icacls.exe $serviceLogDirectory /grant '*S-1-5-19:(OI)(CI)M' /T /C 2>&1)
$logAclExitCode = $LASTEXITCODE
if ($logAclExitCode -ne 0) { throw "ACL du journal du service impossible (code $logAclExitCode) : $($logAclOutput -join ' | ')" }
function Write-InstallLog([string]$Message) {
    Add-Content -LiteralPath $logPath -Value ("{0:o} {1}" -f (Get-Date), $Message) -Encoding UTF8
}
$stage = 'Initialize'
Write-InstallLog 'BEGIN service installation transaction'
$source = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encodedSource}}'))
$destination = Join-Path $env:ProgramData '{{ServiceDirectoryName}}'
$binary = Join-Path $destination '{{ModServiceProtocol.ServiceExecutableName}}'
$markerToken = '{{ServiceOwnerToken}}'
$serviceName = '{{serviceName}}'
$sc = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encodedSc}}'))
$parent = Split-Path -Parent $destination
$transactionId = [Guid]::NewGuid().ToString('N')
$staging = Join-Path $parent ('.Service.staging-' + $transactionId)
$backup = Join-Path $parent ('.Service.backup-' + $transactionId)
$service = $null
$hadService = $false
$initialServiceState = 'Absent'
$serviceCreated = $false
$backupMoved = $false
$swapStarted = $false
$newVersionInstalled = $false

function Invoke-Sc([string[]]$Arguments) {
    $output = @(& $sc @Arguments 2>&1)
    $exitCode = $LASTEXITCODE
    $details = ($output | ForEach-Object { [string]$_ }) -join ' | '
    Write-InstallLog "sc.exe $($Arguments -join ' ') exit=$exitCode output=$details"
    if ($exitCode -ne 0) {
        throw "sc.exe $($Arguments -join ' ') a échoué avec le code $exitCode. $details"
    }
}

try {
    $stage = 'InspectExistingService'
    $service = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction Stop
    $hadService = [bool]$service
    $initialServiceState = if ($service) { [string]$service.State } else { 'Absent' }
    Write-InstallLog "Source=$source; Destination=$destination; ExistingService=$hadService; InitialState=$initialServiceState"
    if ($service) {
        $match = [regex]::Match([string]$service.PathName, '^\s*"([^"]+)"')
        $existingBinary = if ($match.Success) { $match.Groups[1].Value } else { ([string]$service.PathName -split '\s+', 2)[0] }
        if ([IO.Path]::GetFullPath($existingBinary) -ine [IO.Path]::GetFullPath($binary)) {
            throw 'Le nom du service est déjà utilisé par un autre binaire.'
        }
        if ($service.DisplayName -ne 'CENTRUM Mod Service' -or $service.StartName -notmatch 'Local\s*Service|SERVICE\s*LOCAL') {
            throw 'Le service existant ne correspond pas à l''identité CENTRUM attendue.'
        }
    }

    if ((Test-Path -LiteralPath $destination) -and -not $service) {
        $existingMarker = Join-Path $destination '.centrum-owner'
        if (-not (Test-Path -LiteralPath $existingMarker)) {
            throw 'Le dossier ProgramData existe sans marqueur de propriété ; remplacement refusé.'
        }
        if ((Get-Content -LiteralPath $existingMarker -Raw).Trim() -ne $markerToken) {
            throw 'Le marqueur de propriété du dossier ProgramData est invalide.'
        }
    }

    $stage = 'PrepareStaging'
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
    New-Item -ItemType Directory -Path $staging -Force | Out-Null
    Write-InstallLog "Staging prepared: $staging"
    $sourceFiles = @(Get-ChildItem -LiteralPath $source -File -Recurse -Force)
    if ($sourceFiles.Count -eq 0) { throw 'Le package du service est vide.' }

    $stage = 'CopyAndVerifyPayload'
    Write-InstallLog "Payload files: $($sourceFiles.Count)"
    foreach ($file in $sourceFiles) {
        $relative = [IO.Path]::GetRelativePath($source, $file.FullName)
        $target = Join-Path $staging $relative
        $targetDirectory = Split-Path -Parent $target
        New-Item -ItemType Directory -Path $targetDirectory -Force | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target -Force
        $sourceHash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        $targetHash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
        if ($sourceHash -ne $targetHash) { throw "Échec SHA-256 pour $relative." }
    }

    $stage = 'ApplyServicePermissions'
    # Le SID LocalService (S-1-5-19) est indépendant de la langue de Windows.
    $aclOutput = @(& icacls.exe $staging /grant '*S-1-5-19:(OI)(CI)RX' /T 2>&1)
    $aclExitCode = $LASTEXITCODE
    Write-InstallLog "icacls LocalService ACL exit=$aclExitCode output=$(($aclOutput | ForEach-Object { [string]$_ }) -join ' | ')"
    if ($aclExitCode -ne 0) { throw "Attribution des ACL LocalService impossible (code $aclExitCode)." }
    Write-InstallLog 'LocalService ACL applied using SID S-1-5-19'
    Set-Content -LiteralPath (Join-Path $staging '.centrum-owner') -Value $markerToken -NoNewline

    # Tous les fichiers sont prêts et vérifiés : seulement maintenant arrêter le service.
    if ($service) {
        if ($service.State -ne 'Stopped') {
            Invoke-Sc @('stop', $serviceName)
            $stopped = $false
            for ($i = 0; $i -lt 40; $i++) {
                Start-Sleep -Milliseconds 250
                $service = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
                if (-not $service) { throw 'Le service a disparu pendant son arrêt.' }
                if ($service.State -eq 'Stopped') { $stopped = $true; break }
            }
            if (-not $stopped) { throw 'Le service existant ne s''est pas arrêté dans le délai prévu.' }
        }
    }

    $stage = 'SwapPayload'
    $swapStarted = $true
    if (Test-Path -LiteralPath $destination) {
        Move-Item -LiteralPath $destination -Destination $backup -ErrorAction Stop
        $backupMoved = $true
    }
    Move-Item -LiteralPath $staging -Destination $destination -ErrorAction Stop
    $newVersionInstalled = $true

    $stage = 'RegisterService'
    $binary = Join-Path $destination '{{ModServiceProtocol.ServiceExecutableName}}'
    if ($hadService) {
        Invoke-Sc @('config', $serviceName, 'binPath=', ('"' + $binary + '"'), 'start=', 'auto', 'obj=', 'NT AUTHORITY\LocalService')
    } else {
        Invoke-Sc @('create', $serviceName, 'binPath=', ('"' + $binary + '"'), 'start=', 'auto', 'obj=', 'NT AUTHORITY\LocalService', 'DisplayName=', 'CENTRUM Mod Service')
        $serviceCreated = $true
    }
    Invoke-Sc @('description', $serviceName, 'Supervision locale de CENTRUM Mods')
    $stage = 'StartAndVerifyService'
    Invoke-Sc @('start', $serviceName)

    $started = $false
    for ($i = 0; $i -lt 40; $i++) {
        Start-Sleep -Milliseconds 250
        $service = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
        if ($service -and $service.State -eq 'Running') { $started = $true; break }
    }
    if (-not $started) { throw 'Le nouveau service n''a pas atteint l''état Running.' }

    if ($backupMoved -and (Test-Path -LiteralPath $backup)) {
        try { Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction Stop }
        catch { Write-Warning "Ancienne sauvegarde conservée pour nettoyage manuel : $backup"; Write-InstallLog "Backup retained: $backup; cleanup error: $($_.Exception.Message)" }
    }
    Write-InstallLog 'SUCCESS service is Running and transaction is complete'
    exit 0
}
catch {
    $failure = $_.Exception.ToString()
    Write-InstallLog "FAIL stage=$stage`n$failure"
    Write-Output "Échec de transaction à l'étape '$stage' : $($_.Exception.Message)"

    $stage = 'Rollback'
    if ($serviceCreated) {
        & $sc stop $serviceName 2>$null
        Write-InstallLog "Rollback stop newly-created service: exit=$LASTEXITCODE"
        & $sc delete $serviceName 2>$null
        Write-InstallLog "Rollback delete newly-created service: exit=$LASTEXITCODE"
        for ($i = 0; $i -lt 20; $i++) {
            Start-Sleep -Milliseconds 250
            $service = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
            if (-not $service) { break }
        }
    } elseif ($hadService -and $swapStarted) {
        $current = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
        if ($current -and $current.State -ne 'Stopped') {
            & $sc stop $serviceName 2>$null
            for ($i = 0; $i -lt 32; $i++) {
                Start-Sleep -Milliseconds 250
                $current = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
                if (-not $current -or $current.State -eq 'Stopped') { break }
            }
        }
    }

    if ($newVersionInstalled -and (Test-Path -LiteralPath $destination)) {
        try {
            Remove-Item -LiteralPath $destination -Recurse -Force -ErrorAction Stop
            Write-InstallLog 'Rollback removed the failed payload'
        }
        catch {
            Write-Output "Impossible de retirer le nouveau dossier : $($_.Exception.Message)"
            Write-InstallLog "Rollback could not remove failed payload: $($_.Exception.ToString())"
        }
    }
    if ($backupMoved -and (Test-Path -LiteralPath $backup)) {
        try {
            Move-Item -LiteralPath $backup -Destination $destination -ErrorAction Stop
            $backupMoved = $false
            Write-InstallLog "Rollback restored backup: $destination"
        }
        catch {
            Write-Output "ATTENTION : sauvegarde conservée à $backup ; restauration impossible : $($_.Exception.Message)"
            Write-InstallLog "Rollback restore failed; backup preserved at $backup : $($_.Exception.ToString())"
        }
    }

    if ($hadService -and -not $serviceCreated -and $initialServiceState -eq 'Running') {
        & $sc start $serviceName 2>$null
    } elseif ($hadService -and -not $serviceCreated -and $initialServiceState -eq 'Paused') {
        & $sc start $serviceName 2>$null
        for ($i = 0; $i -lt 20; $i++) {
            Start-Sleep -Milliseconds 250
            $restoredService = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
            if ($restoredService -and $restoredService.State -eq 'Running') { break }
        }
        if ($restoredService -and $restoredService.State -eq 'Running') { & $sc pause $serviceName 2>$null }
    }
    if (Test-Path -LiteralPath $staging) {
        Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-InstallLog 'ROLLBACK phase finished; inspect preceding entries for incomplete recovery steps. Process exit code 90.'
    exit 90
}
""";

        try
        {
            int result = await RunElevatedScriptAsync(script, cancellationToken);
            if (result != 0)
                return new(false, $"Service : échec de transaction (code {result}). Journal détaillé : {installLogPath}");

            for (int attempt = 0; attempt < 12; attempt++)
            {
                if (await ModServiceClient.IsAvailableAsync(cancellationToken))
                    return new(true, "Service : installé, vérifié et opérationnel (compte LocalService).");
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

    /// <summary>
    /// Nettoie les composants CENTRUM Mods avant la suppression de l'application par Velopack.
    /// Ne supprime le service que si son chemin, son nom et son compte correspondent à CENTRUM.
    /// </summary>
    public static void UninstallBeforeApplicationRemoval()
    {
        string serviceDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            ServiceDirectoryName);
        string sc = Path.Combine(Environment.SystemDirectory, "sc.exe");

        try
        {
            StopCurrentInstallAgent();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            WriteUninstallLog($"Arrêt de l'agent non confirmé : {ex.Message}");
        }

        if (!File.Exists(Path.Combine(serviceDirectory, ".centrum-owner")) && !ServiceExists(sc))
        {
            WriteUninstallLog("Aucun service CENTRUM Mods enregistré ; aucun nettoyage système supplémentaire requis.");
            return;
        }

        try
        {
            string encodedSc = Convert.ToBase64String(Encoding.UTF8.GetBytes(sc));
            string encodedServiceDirectory = Convert.ToBase64String(Encoding.UTF8.GetBytes(serviceDirectory));
            string expectedBinary = Path.Combine(serviceDirectory, ModServiceProtocol.ServiceExecutableName);
            string expectedAgent = Path.Combine(AppContext.BaseDirectory, "Mods", "Agent", ModServiceProtocol.AgentExecutableName);
            string encodedExpectedBinary = Convert.ToBase64String(Encoding.UTF8.GetBytes(expectedBinary));
            string encodedExpectedAgent = Convert.ToBase64String(Encoding.UTF8.GetBytes(expectedAgent));
            string serviceName = ModServiceProtocol.ServiceName;

            string script = $$"""
$ErrorActionPreference = 'Stop'
$destination = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encodedServiceDirectory}}'))
$expectedBinary = [IO.Path]::GetFullPath([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encodedExpectedBinary}}')))
$expectedAgent = [IO.Path]::GetFullPath([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encodedExpectedAgent}}')))
$service = Get-CimInstance Win32_Service -Filter "Name='{{serviceName}}'" -ErrorAction SilentlyContinue
$marker = Join-Path $destination '.centrum-owner'
$markerValid = (Test-Path -LiteralPath $marker) -and ((Get-Content -LiteralPath $marker -Raw).Trim() -eq '{{ServiceOwnerToken}}')
$ownedService = $false
if ((Test-Path -LiteralPath $marker) -and -not $markerValid) { exit 55 }

if ($service) {
    $match = [regex]::Match([string]$service.PathName, '^\s*"([^"]+)"')
    $actualBinary = if ($match.Success) { $match.Groups[1].Value } else { ([string]$service.PathName -split '\s+', 2)[0] }
    if ([IO.Path]::GetFullPath($actualBinary) -ine $expectedBinary) { exit 51 }
    if ($service.DisplayName -ne 'CENTRUM Mod Service' -or $service.StartName -notmatch 'LocalService') { exit 52 }
    $ownedService = $true
}

if (-not $ownedService -and -not $markerValid) { exit 0 }

Get-CimInstance Win32_Process -Filter "Name='{{ModServiceProtocol.AgentExecutableName}}'" -ErrorAction SilentlyContinue | ForEach-Object {
    if ($_.ExecutablePath -and [IO.Path]::GetFullPath($_.ExecutablePath) -ieq $expectedAgent) {
        Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue
        Wait-Process -Id $_.ProcessId -Timeout 3 -ErrorAction SilentlyContinue
    }
}

if ($service) {
    if ($service.State -ne 'Stopped') {
        & ([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encodedSc}}'))) stop '{{serviceName}}'
        if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 1062) { exit $LASTEXITCODE }
        $stopped = $false
        for ($i = 0; $i -lt 32; $i++) {
            Start-Sleep -Milliseconds 250
            $service = Get-CimInstance Win32_Service -Filter "Name='{{serviceName}}'" -ErrorAction SilentlyContinue
            if (-not $service -or $service.State -eq 'Stopped') { $stopped = $true; break }
        }
        if (-not $stopped) { exit 53 }
    }

    & ([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encodedSc}}'))) delete '{{serviceName}}'
    if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 1072) { exit $LASTEXITCODE }
    $deleted = $false
    for ($i = 0; $i -lt 24; $i++) {
        Start-Sleep -Milliseconds 250
        $service = Get-CimInstance Win32_Service -Filter "Name='{{serviceName}}'" -ErrorAction SilentlyContinue
        if (-not $service) { $deleted = $true; break }
    }
    if (-not $deleted) { exit 54 }
}

if (Test-Path -LiteralPath $destination) {
    Remove-Item -LiteralPath $destination -Recurse -Force -ErrorAction Stop
}
$modsParent = Split-Path -Parent $destination
if ((Test-Path -LiteralPath $modsParent) -and -not (Get-ChildItem -LiteralPath $modsParent -Force)) {
    Remove-Item -LiteralPath $modsParent -Force
}
$centrumParent = Split-Path -Parent $modsParent
if ((Test-Path -LiteralPath $centrumParent) -and -not (Get-ChildItem -LiteralPath $centrumParent -Force)) {
    Remove-Item -LiteralPath $centrumParent -Force
}
exit 0
""";

            int result = RunElevatedScript(script, TimeSpan.FromSeconds(24));
            WriteUninstallLog(result == 0
                ? "Nettoyage Velopack terminé : agent arrêté, service supprimé et dossier ProgramData nettoyé."
                : $"Nettoyage Velopack incomplet (code {result}). Le service ou ses fichiers peuvent nécessiter une intervention administrateur.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            WriteUninstallLog("Élévation refusée pendant la désinstallation : le service n'a pas été supprimé.");
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException or TimeoutException)
        {
            WriteUninstallLog($"Échec du nettoyage avant désinstallation : {ex}");
        }
    }

    public static bool IsServicePackagePresent()
    {
        string sourceExecutable = Path.Combine(AppContext.BaseDirectory, "Mods", "Service", ModServiceProtocol.ServiceExecutableName);
        return File.Exists(sourceExecutable);
    }

    public static bool IsServiceRegistered()
    {
        string sc = Path.Combine(Environment.SystemDirectory, "sc.exe");
        return ServiceExists(sc);
    }

    private static bool ServiceExists(string sc)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(sc, $"query {ModServiceProtocol.ServiceName}")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            });
            if (process is null || !process.WaitForExit(3000))
            {
                try { process?.Kill(entireProcessTree: true); }
                catch { }
                return false;
            }
            return process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return false;
        }
    }

    private static void StopCurrentInstallAgent()
    {
        string expectedPath = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "Mods", "Agent", ModServiceProtocol.AgentExecutableName));

        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ModServiceProtocol.AgentExecutableName)))
        {
            try
            {
                string? actualPath = process.MainModule?.FileName;
                if (string.IsNullOrWhiteSpace(actualPath)
                    || !string.Equals(Path.GetFullPath(actualPath), expectedPath, StringComparison.OrdinalIgnoreCase))
                    continue;

                process.Kill(entireProcessTree: true);
                process.WaitForExit(3000);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException or ArgumentException)
            {
                // Le processus peut disparaître ou être inaccessible pendant la désinstallation.
            }
            finally
            {
                process.Dispose();
            }
        }
    }

    private static async Task<int> RunElevatedScriptAsync(string script, CancellationToken cancellationToken)
    {
        string powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        string tempScript = Path.Combine(Path.GetTempPath(), $"centrum-svc-{Guid.NewGuid():N}.ps1");
        await File.WriteAllTextAsync(tempScript, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), cancellationToken);
        try
        {
            var startInfo = new ProcessStartInfo(powershell)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-File");
            startInfo.ArgumentList.Add(tempScript);

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Le processus d'installation du service n'a pas démarré.");
            await process.WaitForExitAsync(cancellationToken);
            return process.ExitCode;
        }
        finally
        {
            try { if (File.Exists(tempScript)) File.Delete(tempScript); } catch { }
        }
    }

    private static int RunElevatedScript(string script, TimeSpan timeout)
    {
        string powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        string tempScript = Path.Combine(Path.GetTempPath(), $"centrum-svc-{Guid.NewGuid():N}.ps1");
        File.WriteAllText(tempScript, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        try
        {
            var startInfo = new ProcessStartInfo(powershell)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-File");
            startInfo.ArgumentList.Add(tempScript);

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Le processus de nettoyage du service n'a pas démarré.");
            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
            {
                try { process.Kill(entireProcessTree: true); }
                catch { }
                throw new TimeoutException("Le nettoyage du service a dépassé le délai autorisé par Velopack.");
            }
            return process.ExitCode;
        }
        finally
        {
            try { if (File.Exists(tempScript)) File.Delete(tempScript); } catch { }
        }
    }

    private static void WriteUninstallLog(string message)
    {
        try
        {
            string path = Path.Combine(Path.GetTempPath(), "CENTRUM-Mods-Uninstall.log");
            File.AppendAllText(path, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
        }
        catch
        {
            // Le journal de nettoyage ne doit jamais interrompre la désinstallation.
        }
    }
}
