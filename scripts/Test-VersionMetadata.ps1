$ErrorActionPreference = 'Stop'

$versionSourcePath = 'Directory.Build.props'
if (-not (Test-Path -LiteralPath $versionSourcePath -PathType Leaf)) {
    throw "Central version source not found: $versionSourcePath"
}

[xml]$versionSource = Get-Content -LiteralPath $versionSourcePath -Raw
$centralVersions = @(
    $versionSource.Project.PropertyGroup |
        ForEach-Object { $_.Version } |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
)
$semVerPattern = '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$'
if ($centralVersions.Count -ne 1 -or $centralVersions[0] -notmatch $semVerPattern) {
    throw "Directory.Build.props must define exactly one valid package SemVer."
}
$centralVersion = $centralVersions[0]

$projectPaths = @(
    'Centrum.csproj',
    'ModService/Centrum.ModService.csproj',
    'ModAgent/Centrum.ModAgent.csproj',
    'ModContracts/Centrum.ModContracts.csproj'
)

foreach ($path in $projectPaths) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Project file not found: $path"
    }

    [xml]$project = Get-Content -LiteralPath $path -Raw
    $groups = @($project.Project.PropertyGroup)
    $localVersions = @(
        $groups | ForEach-Object { $_.Version } |
            Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
    )
    if ($localVersions.Count -gt 0) {
        throw "$path overrides the central version. Keep Directory.Build.props as the only version source."
    }

    $assemblyVersion = @($groups | ForEach-Object { $_.AssemblyVersion } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1)
    $fileVersion = @($groups | ForEach-Object { $_.FileVersion } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1)
    $informationalVersion = @($groups | ForEach-Object { $_.InformationalVersion } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1)

    if ($assemblyVersion.Count -ne 1 -or $assemblyVersion[0] -ne '$(Version).0') {
        throw "AssemblyVersion must derive from central Version in $path."
    }
    if ($fileVersion.Count -ne 1 -or $fileVersion[0] -ne '$(Version).0') {
        throw "FileVersion must derive from central Version in $path."
    }
    if ($informationalVersion.Count -ne 1 -or $informationalVersion[0] -ne '$(Version)+build.$(BuildNumber).sha.$(BuildCommit)') {
        throw "InformationalVersion must include central Version, BuildNumber and BuildCommit in $path."
    }

    Write-Host "$path : central package $centralVersion; assembly/file/informational metadata validated."
}

Write-Host "Version metadata validation passed: $centralVersion (single source: $versionSourcePath)."
