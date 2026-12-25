#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'

$serviceName = 'CentrumModService'
$expectedDisplayName = 'CENTRUM Mod Service'
$expectedBinary = Join-Path $env:ProgramData 'CENTRUM\Mods\Service\CENTRUM.ModService.exe'
$serviceDirectory = Split-Path -Parent $expectedBinary
$marker = Join-Path $serviceDirectory '.centrum-owner'
$ownerToken = 'CENTRUM.ModService.v1'
$sc = Join-Path $env:SystemRoot 'System32\sc.exe'

$service = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
$ownedService = $false

if ($service) {
    $match = [regex]::Match([string]$service.PathName, '^\s*"([^"]+)"')
    $actualBinary = if ($match.Success) { $match.Groups[1].Value } else { ([string]$service.PathName -split '\s+', 2)[0] }

    if ([IO.Path]::GetFullPath($actualBinary) -ine [IO.Path]::GetFullPath($expectedBinary)) {
        throw "Le service $serviceName pointe vers un autre exécutable. Aucune suppression effectuée."
    }
    if ($service.DisplayName -ne $expectedDisplayName -or $service.StartName -notmatch 'LocalService') {
        throw "L'identité du service ne correspond pas à CENTRUM. Aucune suppression effectuée."
    }
    if ((Test-Path -LiteralPath $marker) -and ((Get-Content -LiteralPath $marker -Raw).Trim() -ne $ownerToken)) {
        throw 'Le marqueur de propriété est invalide. Aucune suppression effectuée.'
    }
    $ownedService = $true
}

$validMarker = (Test-Path -LiteralPath $marker) -and ((Get-Content -LiteralPath $marker -Raw).Trim() -eq $ownerToken)
if (-not $ownedService -and -not $validMarker) {
    Write-Host 'Aucun service CENTRUM Mods vérifiable : rien à supprimer.'
    exit 0
}

if ($service) {
    if ($service.State -ne 'Stopped') {
        & $sc stop $serviceName
        if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 1062) {
            throw "Arrêt du service impossible (code $LASTEXITCODE)."
        }

        $stopped = $false
        for ($i = 0; $i -lt 40; $i++) {
            Start-Sleep -Milliseconds 250
            $service = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
            if (-not $service) { throw 'Le service a disparu avant confirmation de son arrêt.' }
            if ($service.State -eq 'Stopped') { $stopped = $true; break }
        }
        if (-not $stopped) { throw 'Le service ne s''est pas arrêté dans le délai prévu.' }
    }

    & $sc delete $serviceName
    if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 1072) {
        throw "Suppression du service impossible (code $LASTEXITCODE)."
    }

    $deleted = $false
    for ($i = 0; $i -lt 40; $i++) {
        Start-Sleep -Milliseconds 250
        $service = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
        if (-not $service) { $deleted = $true; break }
    }
    if (-not $deleted) { throw 'Windows conserve encore l''enregistrement du service.' }
}

if (Test-Path -LiteralPath $serviceDirectory) {
    Remove-Item -LiteralPath $serviceDirectory -Recurse -Force
}

$modsDirectory = Split-Path -Parent $serviceDirectory
if ((Test-Path -LiteralPath $modsDirectory) -and -not (Get-ChildItem -LiteralPath $modsDirectory -Force)) {
    Remove-Item -LiteralPath $modsDirectory -Force
}
$centrumDirectory = Split-Path -Parent $modsDirectory
if ((Test-Path -LiteralPath $centrumDirectory) -and -not (Get-ChildItem -LiteralPath $centrumDirectory -Force)) {
    Remove-Item -LiteralPath $centrumDirectory -Force
}

Write-Host 'Le service CENTRUM Mods a été supprimé et son dossier ProgramData nettoyé.'
