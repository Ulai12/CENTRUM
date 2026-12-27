$ErrorActionPreference = 'Stop'

$projectPaths = @(
    'Centrum.csproj',
    'ModService/Centrum.ModService.csproj',
    'ModAgent/Centrum.ModAgent.csproj',
    'ModContracts/Centrum.ModContracts.csproj'
)

$versions = [System.Collections.Generic.List[string]]::new()

foreach ($path in $projectPaths) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Project file not found: $path"
    }

    [xml]$project = Get-Content -LiteralPath $path -Raw
    $groups = @($project.Project.PropertyGroup)
    $version = @($groups | ForEach-Object { $_.Version } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1)
    $assemblyVersion = @($groups | ForEach-Object { $_.AssemblyVersion } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1)
    $fileVersion = @($groups | ForEach-Object { $_.FileVersion } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1)

    if ($version.Count -ne 1 -or $version[0] -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)) {
        throw "Invalid or missing stable package SemVer in $path."
    }
    if ($assemblyVersion.Count -ne 1 -or $assemblyVersion[0] -ne '$(Version).0') {
        throw "AssemblyVersion must derive from Version in $path."
    }
    if ($fileVersion.Count -ne 1 -or $fileVersion[0] -ne '$(Version).0') {
        throw "FileVersion must derive from Version in $path."
    }

    $versions.Add($version[0])
    Write-Host "$path : package $($version[0]); assembly/file versions derive from Version."
}

$distinctVersions = @($versions | Select-Object -Unique)
if ($distinctVersions.Count -ne 1) {
    throw "CENTRUM components have inconsistent package versions: $($distinctVersions -join ', ')."
}

Write-Host "Version metadata validation passed: $($distinctVersions[0])."
) {
        throw "Invalid or missing stable package SemVer in $path."
    }
    if ($assemblyVersion.Count -ne 1 -or $assemblyVersion[0] -ne '$(Version).0') {
        throw "AssemblyVersion must derive from Version in $path."
    }
    if ($fileVersion.Count -ne 1 -or $fileVersion[0] -ne '$(Version).0') {
        throw "FileVersion must derive from Version in $path."
    }

    $versions.Add($version[0])
    Write-Host "$path : package $($version[0]); assembly/file versions derive from Version."
}

$distinctVersions = @($versions | Select-Object -Unique)
if ($distinctVersions.Count -ne 1) {
    throw "CENTRUM components have inconsistent package versions: $($distinctVersions -join ', ')."
}

Write-Host "Version metadata validation passed: $($distinctVersions[0])."
