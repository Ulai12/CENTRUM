[CmdletBinding()]
param(
    [string]$OutputPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/sample-mod/CENTRUM-Diagnostic-Sample.zip')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$sampleRoot = Join-Path $repositoryRoot 'samples/Mods/CENTRUM.DiagnosticSample'
$payloadSource = Join-Path $sampleRoot 'payload/diagnostic.json'
if (-not (Test-Path -LiteralPath $payloadSource -PathType Leaf)) {
    throw "Payload de démonstration introuvable : $payloadSource"
}

$fullOutputPath = [System.IO.Path]::GetFullPath($OutputPath)
$outputDirectory = Split-Path -Parent $fullOutputPath
New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null

$staging = Join-Path ([System.IO.Path]::GetTempPath()) ("centrum-sample-mod-" + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $staging
try {
    $payloadDirectory = Join-Path $staging 'payload'
    New-Item -ItemType Directory -Path $payloadDirectory | Out-Null
    Copy-Item -LiteralPath $payloadSource -Destination (Join-Path $payloadDirectory 'diagnostic.json')

    $payloadHash = (Get-FileHash -LiteralPath (Join-Path $payloadDirectory 'diagnostic.json') -Algorithm SHA256).Hash.ToLowerInvariant()
    $manifest = [ordered]@{
        schemaVersion = 1
        id = 'centrum.sample.diagnostic'
        name = 'CENTRUM Diagnostic Sample'
        publisher = 'CENTRUM'
        version = '1.0.0'
        description = 'Mod Tool declaratif de diagnostic pour valider le moteur Mods de CENTRUM.'
        executionModel = 'tool'
        entryPoint = 'payload/diagnostic.json'
        architectures = @('x64')
        permissions = @()
        processTargets = @()
        files = @(
            [ordered]@{
                path = 'payload/diagnostic.json'
                sha256 = $payloadHash
            }
        )
    }
    $manifestJson = $manifest | ConvertTo-Json -Depth 8
    [System.IO.File]::WriteAllText(
        (Join-Path $staging 'manifest.json'),
        $manifestJson,
        [System.Text.UTF8Encoding]::new($false)
    )

    if (Test-Path -LiteralPath $fullOutputPath) {
        Remove-Item -LiteralPath $fullOutputPath -Force
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $staging,
        $fullOutputPath,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $false
    )

    $archive = [System.IO.Compression.ZipFile]::OpenRead($fullOutputPath)
    try {
        $manifestEntry = $archive.GetEntry('manifest.json')
        $payloadEntry = $archive.GetEntry('payload/diagnostic.json')
        if ($null -eq $manifestEntry -or $null -eq $payloadEntry) {
            throw 'Le package ZIP généré ne contient pas les deux entrées attendues.'
        }
        $reader = [System.IO.StreamReader]::new($manifestEntry.Open())
        try {
            $verifiedManifest = $reader.ReadToEnd() | ConvertFrom-Json
        }
        finally {
            $reader.Dispose()
        }
        if ($verifiedManifest.id -ne 'centrum.sample.diagnostic' -or
            $verifiedManifest.executionModel -ne 'tool' -or
            $verifiedManifest.entryPoint -ne 'payload/diagnostic.json' -or
            $verifiedManifest.files[0].sha256 -ne $payloadHash) {
            throw 'Le manifeste du package généré ne correspond pas au contrat Tool attendu.'
        }

        $payloadStream = $payloadEntry.Open()
        $sha256 = [System.Security.Cryptography.SHA256]::Create()
        try {
            $archivePayloadHash = [Convert]::ToHexString($sha256.ComputeHash($payloadStream)).ToLowerInvariant()
        }
        finally {
            $payloadStream.Dispose()
            $sha256.Dispose()
        }
        if ($archivePayloadHash -ne $payloadHash) {
            throw 'Le payload relu depuis le ZIP ne correspond pas à l’empreinte SHA-256 du manifeste.'
        }
    }
    finally {
        $archive.Dispose()
    }

    Write-Host "Package de démonstration créé et contrôlé : $fullOutputPath"
}
finally {
    if (Test-Path -LiteralPath $staging) {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
}
