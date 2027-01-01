using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Runtime.InteropServices;

namespace Centrum.Mods;

public sealed record ModServiceInstallResult(bool Success, string Message);

public static class ModServiceInstaller
{
    private const string ServiceOwnerToken = "CENTRUM.ModService.v1";
    private const string ServiceDirectoryName = "CENTRUM\\Mods\\Service";
    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceQueryStatus = 0x0004;
    private const uint ServiceStart = 0x0010;
    private const uint ServiceStopped = 0x00000001;
    private const uint ServiceStartPending = 0x00000002;
    private const uint ServiceStopPending = 0x00000003;
    private const uint ServiceRunning = 0x00000004;

    public static async Task<ModServiceInstallResult> InstallAndStartAsync(CancellationToken cancellationToken = default)
    {
        string sourceDirectory = Path.Combine(AppContext.BaseDirectory, "Mods", "Service");
        string sourceExecutable = Path.Combine(sourceDirectory, ModServiceProtocol.ServiceExecutableName);
        if (!File.Exists(sourceExecutable))
            return new(false, "Service : exécutable absent du package. Réinstalle une version contenant CENTRUM Mods.");

        string sc = Path.Combine(Environment.SystemDirectory, "sc.exe");
        string encodedSource = Convert.ToBase64String(Encoding.UTF8.GetBytes(sourceDirectory));
        string installOwnerSid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value
            ?? throw new InvalidOperationException("Impossible de déterminer le SID du compte qui a lancé l'installation.");
        string encodedOwnerSid = Convert.ToBase64String(Encoding.UTF8.GetBytes(installOwnerSid));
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
$installOwnerSid = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encodedOwnerSid}}'))
$existingOwnerSidPath = Join-Path $destination '.centrum-install-owner'
if (Test-Path -LiteralPath $existingOwnerSidPath -PathType Leaf) {
    $savedOwnerSid = (Get-Content -LiteralPath $existingOwnerSidPath -Raw).Trim()
    try { $null = New-Object Security.Principal.SecurityIdentifier($savedOwnerSid) }
    catch { throw 'Le SID propriétaire enregistré est invalide ; mise à jour refusée.' }
    if (-not [string]::Equals($savedOwnerSid, $installOwnerSid, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Le service CENTRUM appartient à un autre compte Windows ; mise à jour refusée.'
    }
    $installOwnerSid = $savedOwnerSid
}
try { $null = New-Object Security.Principal.SecurityIdentifier($installOwnerSid) }
catch { throw 'Impossible de déterminer un SID propriétaire Windows valide.' }
$sc = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{encodedSc}}'))
$parent = Split-Path -Parent $destination
$transactionId = [Guid]::NewGuid().ToString('N')
$staging = Join-Path $parent ('.Service.staging-' + $transactionId)
$backup = Join-Path $parent ('.Service.backup-' + $transactionId)
$service = $null
$hadService = $false
$initialServiceState = 'Absent'
$initialServicePath = ''
$initialServiceStartType = ''
$initialServiceStartName = ''
$initialServiceDisplayName = ''
$initialServiceDescription = ''
$initialDelayedAutoStart = 0
$rollbackIncomplete = $false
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
    if ($service) {
        $initialServicePath = [string]$service.PathName
        $initialServiceStartName = [string]$service.StartName
        $initialServiceDisplayName = [string]$service.DisplayName
        $initialServiceDescription = [string]$service.Description
        $initialServiceStartType = switch ([string]$service.StartMode) {
            'Auto' { 'auto' }
            'Manual' { 'demand' }
            'Disabled' { 'disabled' }
            'Boot' { 'boot' }
            'System' { 'system' }
            default { throw "Mode de démarrage SCM non reconnu : $($service.StartMode)" }
        }
        $serviceRegistryPath = "HKLM:\SYSTEM\CurrentControlSet\Services\$serviceName"
        $registryConfig = Get-ItemProperty -LiteralPath $serviceRegistryPath -Name DelayedAutoStart -ErrorAction SilentlyContinue
        if ($registryConfig) { $initialDelayedAutoStart = [int]$registryConfig.DelayedAutoStart }
    }
    Write-InstallLog "Source=$source; Destination=$destination; ExistingService=$hadService; InitialState=$initialServiceState; StartType=$initialServiceStartType; DelayedAutoStart=$initialDelayedAutoStart"
    if ($service) {
        $match = [regex]::Match([string]$service.PathName, '^\s*"([^"]+)"')
        $existingBinary = if ($match.Success) { $match.Groups[1].Value } else { ([string]$service.PathName -split '\s+', 2)[0] }
        if ([IO.Path]::GetFullPath($existingBinary) -ine [IO.Path]::GetFullPath($binary)) {
            throw 'Le nom du service est déjà utilisé par un autre binaire.'
        }
        if ($service.DisplayName -ne 'CENTRUM Mod Service' -or $service.StartName -notmatch 'LocalService') {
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

    # Windows PowerShell 5.1 runs on .NET Framework, which has no Path.GetRelativePath().
    # Build a canonical relative path using APIs available on both .NET Framework and modern .NET.
    function Get-SafeRelativePath([string]$Root, [string]$Candidate) {
        $rootFull = [IO.Path]::GetFullPath($Root)
        $rootPrefix = $rootFull.TrimEnd([char[]]@([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)) + [IO.Path]::DirectorySeparatorChar
        $candidateFull = [IO.Path]::GetFullPath($Candidate)
        if (-not $candidateFull.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Le fichier source sort du dossier du service : $Candidate"
        }
        $relativePath = $candidateFull.Substring($rootPrefix.Length)
        if ([string]::IsNullOrWhiteSpace($relativePath)) {
            throw "Chemin relatif vide pour le fichier source : $Candidate"
        }
        return $relativePath
    }

    $stage = 'CopyAndVerifyPayload'
    Write-InstallLog "Payload files: $($sourceFiles.Count)"
    foreach ($file in $sourceFiles) {
        $relative = Get-SafeRelativePath -Root $source -Candidate $file.FullName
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
    Set-Content -LiteralPath (Join-Path $staging '.centrum-install-owner') -Value $installOwnerSid -NoNewline

    # Le propriétaire peut lire et supprimer les fichiers, sans droit d'écriture sur le binaire.
    $ownerIdentity = New-Object System.Security.Principal.SecurityIdentifier($installOwnerSid)
    $ownerRights = [System.Security.AccessControl.FileSystemRights]::ReadAndExecute -bor [System.Security.AccessControl.FileSystemRights]::Delete -bor [System.Security.AccessControl.FileSystemRights]::DeleteSubdirectoriesAndFiles
    $ownerInheritance = [System.Security.AccessControl.InheritanceFlags]::ContainerInherit -bor [System.Security.AccessControl.InheritanceFlags]::ObjectInherit
    $ownerRule = New-Object System.Security.AccessControl.FileSystemAccessRule($ownerIdentity, $ownerRights, $ownerInheritance, [System.Security.AccessControl.PropagationFlags]::None, [System.Security.AccessControl.AccessControlType]::Allow)
    $ownerAcl = Get-Acl -LiteralPath $staging
    $ownerAcl.SetAccessRule($ownerRule)
    Set-Acl -LiteralPath $staging -AclObject $ownerAcl
    Write-InstallLog "Owner delete-only ACL applied to service payload for SID=$installOwnerSid"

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

    # Le SID virtuel propre au service reçoit uniquement DELETE sur son objet SCM.
    Invoke-Sc @('sidtype', $serviceName, 'unrestricted')
    $serviceSid = (New-Object System.Security.Principal.NTAccount("NT SERVICE\$serviceName")).Translate([System.Security.Principal.SecurityIdentifier]).Value
    $sddlOutput = @(& $sc sdshow $serviceName 2>&1)
    $sddlExitCode = $LASTEXITCODE
    if ($sddlExitCode -ne 0) { throw "Lecture de la DACL SCM impossible (code $sddlExitCode)." }
    $sddl = ($sddlOutput | ForEach-Object { [string]$_ } | Where-Object { $_.Trim() -match '^(?:O:|G:|D:|S:)' } | Select-Object -First 1)
    if ([string]::IsNullOrWhiteSpace($sddl)) { throw 'La DACL du service est absente ou illisible.' }
    $sddl = $sddl.Trim()
    $selfDeleteAce = "(A;;SD;;;$serviceSid)"
    # Le propriétaire peut uniquement démarrer le service arrêté afin de lui demander son auto-suppression.
    $ownerStartAce = "(A;;RP;;;$installOwnerSid)"
    $sddlChanged = $false
    foreach ($ace in @($selfDeleteAce, $ownerStartAce)) {
        if (-not $sddl.Contains($ace)) {
            $saclIndex = $sddl.IndexOf('S:')
            if ($saclIndex -ge 0) { $sddl = $sddl.Insert($saclIndex, $ace) }
            else { $sddl += $ace }
            $sddlChanged = $true
        }
    }
    if ($sddlChanged) { Invoke-Sc @('sdset', $serviceName, $sddl) }
    $verifySddl = @(& $sc sdshow $serviceName 2>&1) -join ' '
    if (-not $verifySddl.Contains($selfDeleteAce)) { throw 'Le droit DELETE limité au SID du service n''a pas été confirmé.' }
    if (-not $verifySddl.Contains($ownerStartAce)) { throw 'Le droit START limité au SID propriétaire n''a pas été confirmé.' }
    Write-InstallLog "Service SID self-delete permission verified: $serviceSid; owner start permission verified: $installOwnerSid"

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
        $remainingService = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
        if ($remainingService) {
            $rollbackIncomplete = $true
            Write-InstallLog "Rollback could not confirm deletion of newly-created service; state=$($remainingService.State)"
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
            $rollbackIncomplete = $true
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
            $rollbackIncomplete = $true
            Write-Output "ATTENTION : sauvegarde conservée à $backup ; restauration impossible : $($_.Exception.Message)"
            Write-InstallLog "Rollback restore failed; backup preserved at $backup : $($_.Exception.ToString())"
        }
    }

    if ($hadService -and -not $serviceCreated -and $swapStarted) {
        try {
            Invoke-Sc @('config', $serviceName, 'binPath=', $initialServicePath, 'start=', $initialServiceStartType, 'obj=', $initialServiceStartName, 'DisplayName=', $initialServiceDisplayName)
            Invoke-Sc @('description', $serviceName, $initialServiceDescription)
            if ($initialServiceStartType -eq 'auto') {
                New-ItemProperty -LiteralPath "HKLM:\SYSTEM\CurrentControlSet\Services\$serviceName" -Name DelayedAutoStart -Value $initialDelayedAutoStart -PropertyType DWord -Force -ErrorAction Stop
            }
            Write-InstallLog 'Rollback restored original SCM binary path, start mode, account, display name, description and delayed-start setting'
        }
        catch {
            $rollbackIncomplete = $true
            Write-Output "ATTENTION : configuration initiale du service non restaurée : $($_.Exception.Message)"
            Write-InstallLog "Rollback service configuration restore failed: $($_.Exception.ToString())"
        }
    }

    if ($hadService -and -not $serviceCreated -and $initialServiceState -eq 'Running') {
        try {
            $restoredService = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction Stop
            if ($restoredService.State -eq 'Paused') {
                Invoke-Sc @('continue', $serviceName)
            } elseif ($restoredService.State -ne 'Running') {
                Invoke-Sc @('start', $serviceName)
            }
            $running = $false
            for ($i = 0; $i -lt 20; $i++) {
                Start-Sleep -Milliseconds 250
                $restoredService = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
                if ($restoredService -and $restoredService.State -eq 'Running') { $running = $true; break }
            }
            if (-not $running) { throw "Le service restauré n’a pas retrouvé l’état Running." }
        }
        catch {
            $rollbackIncomplete = $true
            Write-InstallLog "Rollback could not restore Running state: $($_.Exception.ToString())"
        }
    } elseif ($hadService -and -not $serviceCreated -and $initialServiceState -eq 'Paused') {
        try {
            $restoredService = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction Stop
            if ($restoredService.State -ne 'Running' -and $restoredService.State -ne 'Paused') {
                Invoke-Sc @('start', $serviceName)
            }
            $ready = $false
            for ($i = 0; $i -lt 20; $i++) {
                Start-Sleep -Milliseconds 250
                $restoredService = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
                if ($restoredService -and $restoredService.State -in @('Running', 'Paused')) { $ready = $true; break }
            }
            if (-not $ready) { throw "Le service restauré n’a pas atteint un état stable avant pause." }
            if ($restoredService.State -ne 'Paused') { Invoke-Sc @('pause', $serviceName) }
            $paused = $false
            for ($i = 0; $i -lt 20; $i++) {
                Start-Sleep -Milliseconds 250
                $restoredService = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
                if ($restoredService -and $restoredService.State -eq 'Paused') { $paused = $true; break }
            }
            if (-not $paused) { throw "Le service restauré n’a pas retrouvé l’état Paused." }
        }
        catch {
            $rollbackIncomplete = $true
            Write-InstallLog "Rollback could not restore Paused state: $($_.Exception.ToString())"
        }
    }
    if (Test-Path -LiteralPath $staging) {
        Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
    }
    if ($rollbackIncomplete) {
        Write-InstallLog 'ROLLBACK INCOMPLETE; manual recovery may be required. Process exit code 91.'
        exit 91
    }
    Write-InstallLog 'ROLLBACK completed; previous payload and service configuration restored where applicable. Process exit code 90.'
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
            WriteUninstallLog($"UNINSTALL_BEGIN serviceDirectory={serviceDirectory}");
            StopCurrentInstallAgent(TimeSpan.FromSeconds(5));

            if (ServiceExists(sc))
            {
                if (!IsOwnedServicePayload(serviceDirectory, out string ownershipFailure))
                {
                    WriteUninstallLog($"UNINSTALL_INCOMPLETE : récupération du service arrêté refusée : {ownershipFailure}");
                    return;
                }

                if (!TryEnsureServiceRunning(TimeSpan.FromSeconds(4), out string startFailure))
                {
                    WriteUninstallLog($"UNINSTALL_INCOMPLETE : le service n'a pas pu être démarré de façon contrôlée : {startFailure}");
                    return;
                }

                bool accepted = ModServiceClient.RequestUninstallAsync().GetAwaiter().GetResult();
                if (!accepted)
                {
                    WriteUninstallLog("UNINSTALL_INCOMPLETE : le service démarré n'a pas accepté la demande d'auto-suppression. Vérifier la compatibilité du protocole et le compte propriétaire.");
                    return;
                }

                if (!WaitForServiceRemoval(sc, TimeSpan.FromSeconds(8)))
                {
                    WriteUninstallLog("UNINSTALL_INCOMPLETE : l'entrée SCM n'a pas disparu dans le délai réservé au callback Velopack.");
                    return;
                }

                if (ServiceExists(sc))
                {
                    WriteUninstallLog("UNINSTALL_INCOMPLETE : le processus est arrêté mais l'entrée SCM existe encore.");
                    return;
                }
            }

            if (!Directory.Exists(serviceDirectory))
            {
                WriteUninstallLog("UNINSTALL_SUCCESS : aucun service ni dossier ProgramData restant.");
                return;
            }

            string markerPath = Path.Combine(serviceDirectory, ".centrum-owner");
            string ownerPath = Path.Combine(serviceDirectory, ".centrum-install-owner");
            if (!File.Exists(markerPath)
                || !string.Equals(File.ReadAllText(markerPath).Trim(), ServiceOwnerToken, StringComparison.Ordinal))
            {
                WriteUninstallLog("UNINSTALL_INCOMPLETE : marqueur de propriété absent ou invalide ; suppression du dossier refusée.");
                return;
            }

            string ownerSid = File.Exists(ownerPath) ? File.ReadAllText(ownerPath).Trim() : string.Empty;
            string currentSid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? string.Empty;
            if (string.IsNullOrWhiteSpace(ownerSid)
                || !string.Equals(ownerSid, currentSid, StringComparison.OrdinalIgnoreCase))
            {
                WriteUninstallLog("UNINSTALL_INCOMPLETE : le compte courant n'est pas le propriétaire enregistré du payload.");
                return;
            }

            if (ContainsReparsePoint(serviceDirectory))
            {
                WriteUninstallLog("UNINSTALL_INCOMPLETE : point de réanalyse détecté ; suppression récursive refusée.");
                return;
            }

            Directory.Delete(serviceDirectory, recursive: true);
            WriteUninstallLog("UNINSTALL_SUCCESS : service supprimé par son SID SCM dédié et payload ProgramData nettoyé sans UAC.");
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException
            or UnauthorizedAccessException or System.Security.SecurityException or TimeoutException)
        {
            WriteUninstallLog($"UNINSTALL_INCOMPLETE : nettoyage auto-administré impossible : {ex}");
        }
    }

    private static bool IsOwnedServicePayload(string serviceDirectory, out string failure)
    {
        failure = string.Empty;
        try
        {
            if (!Directory.Exists(serviceDirectory))
            {
                failure = "dossier ProgramData absent";
                return false;
            }

            string markerPath = Path.Combine(serviceDirectory, ".centrum-owner");
            string ownerPath = Path.Combine(serviceDirectory, ".centrum-install-owner");
            if (!File.Exists(markerPath)
                || !string.Equals(File.ReadAllText(markerPath).Trim(), ServiceOwnerToken, StringComparison.Ordinal))
            {
                failure = "marqueur CENTRUM absent ou invalide";
                return false;
            }

            if (!File.Exists(ownerPath))
            {
                failure = "SID propriétaire absent (installation antérieure à la migration)";
                return false;
            }

            string ownerSid = File.ReadAllText(ownerPath).Trim();
            _ = new System.Security.Principal.SecurityIdentifier(ownerSid);
            string currentSid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? string.Empty;
            if (!string.Equals(ownerSid, currentSid, StringComparison.OrdinalIgnoreCase))
            {
                failure = "le compte courant n'est pas le propriétaire enregistré";
                return false;
            }

            if (!File.Exists(Path.Combine(serviceDirectory, ModServiceProtocol.ServiceExecutableName)))
            {
                failure = "exécutable du service absent";
                return false;
            }

            if (ContainsReparsePoint(serviceDirectory))
            {
                failure = "point de réanalyse détecté dans le payload";
                return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or ArgumentException or System.Security.SecurityException)
        {
            failure = ex.Message;
            return false;
        }
    }

    private static bool TryEnsureServiceRunning(TimeSpan timeout, out string failure)
    {
        failure = string.Empty;
        nint manager = OpenSCManager(null, null, ScManagerConnect);
        if (manager == 0)
        {
            failure = $"OpenSCManager a échoué (Win32 {Marshal.GetLastWin32Error()})";
            return false;
        }

        try
        {
            nint service = OpenService(manager, ModServiceProtocol.ServiceName, ServiceQueryStatus | ServiceStart);
            if (service == 0)
            {
                failure = $"OpenService a échoué (Win32 {Marshal.GetLastWin32Error()})";
                return false;
            }

            try
            {
                if (!QueryServiceStatusEx(service, 0, out ServiceStatusProcess status, (uint)Marshal.SizeOf<ServiceStatusProcess>(), out _))
                {
                    failure = $"QueryServiceStatusEx a échoué (Win32 {Marshal.GetLastWin32Error()})";
                    return false;
                }

                if (status.CurrentState == ServiceStopped)
                {
                    if (!StartService(service, 0, nint.Zero))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error != 1056)
                        {
                            failure = $"StartService a échoué (Win32 {error})";
                            return false;
                        }
                    }
                }
                else if (status.CurrentState is not (ServiceStartPending or ServiceRunning))
                {
                    failure = $"état SCM non récupérable ({status.CurrentState})";
                    return false;
                }

                var stopwatch = Stopwatch.StartNew();
                while (stopwatch.Elapsed < timeout)
                {
                    if (!QueryServiceStatusEx(service, 0, out status, (uint)Marshal.SizeOf<ServiceStatusProcess>(), out _))
                    {
                        failure = $"lecture de l'état SCM impossible (Win32 {Marshal.GetLastWin32Error()})";
                        return false;
                    }

                    if (status.CurrentState == ServiceRunning)
                        return true;

                    if (status.CurrentState is ServiceStopped or ServiceStopPending)
                    {
                        failure = $"le service est revenu à l'état {status.CurrentState} avant d'être prêt";
                        return false;
                    }

                    Thread.Sleep(200);
                }

                failure = "délai de démarrage de 4 secondes dépassé";
                return false;
            }
            finally
            {
                CloseServiceHandle(service);
            }
        }
        finally
        {
            CloseServiceHandle(manager);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatusProcess
    {
        public uint ServiceType;
        public uint CurrentState;
        public uint ControlsAccepted;
        public uint Win32ExitCode;
        public uint ServiceSpecificExitCode;
        public uint CheckPoint;
        public uint WaitHint;
        public uint ProcessId;
        public uint ServiceFlags;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenSCManager(string? machineName, string? databaseName, uint desiredAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenService(nint manager, string serviceName, uint desiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool StartService(nint service, uint argumentCount, nint arguments);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatusEx(nint service, int infoLevel, out ServiceStatusProcess status, uint bufferSize, out uint bytesNeeded);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(nint handle);

    private static bool WaitForServiceRemoval(string sc, TimeSpan timeout)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < timeout)
        {
            // ServiceExists retourne false uniquement pour l'erreur SCM 1060 (service absent).
            // Toute autre erreur reste un état incertain et bloque le nettoyage du payload.
            if (!ServiceExists(sc))
                return true;
            Thread.Sleep(200);
        }

        return false;
    }

    private static bool ContainsReparsePoint(string root)
    {
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            return true;

        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            string directory = pending.Pop();
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    return true;
                if ((attributes & FileAttributes.Directory) != 0)
                    pending.Push(entry);
            }
        }

        return false;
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
            if (process is null || !process.WaitForExit(1000))
            {
                try { process?.Kill(entireProcessTree: true); }
                catch { }
                return true; // Résultat incertain : ne jamais supprimer le payload.
            }

            // 1060 = ERROR_SERVICE_DOES_NOT_EXIST. Les autres codes sont traités comme "présent/inconnu".
            return process.ExitCode != 1060;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return true;
        }
    }

    private static void StopCurrentInstallAgent(TimeSpan timeout)
    {
        string expectedPath = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "Mods", "Agent", ModServiceProtocol.AgentExecutableName));
        var stopwatch = Stopwatch.StartNew();

        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ModServiceProtocol.AgentExecutableName)))
        {
            try
            {
                string? actualPath = process.MainModule?.FileName;
                if (string.IsNullOrWhiteSpace(actualPath)
                    || !string.Equals(Path.GetFullPath(actualPath), expectedPath, StringComparison.OrdinalIgnoreCase))
                    continue;

                process.Kill(entireProcessTree: true);
                TimeSpan remaining = timeout - stopwatch.Elapsed;
                if (remaining > TimeSpan.Zero)
                    process.WaitForExit((int)Math.Min(remaining.TotalMilliseconds, 1000));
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
