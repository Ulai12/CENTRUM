$ErrorActionPreference = 'Stop'

$semVerPattern = '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$'

function Convert-PublicVersionToPackage([string]$PublicVersion) {
    if ($PublicVersion -notmatch $semVerPattern) {
        throw "Invalid public SemVer: $PublicVersion"
    }
    return ('{0}.{1}.{2}' -f ([int]$Matches[1] + 1), [int]$Matches[2], [int]$Matches[3])
}

function Convert-PackageTagToPublicVersion([string]$Tag) {
    if (-not $Tag.StartsWith('v')) { throw "Tag must start with v: $Tag" }
    $packageVersion = $Tag.Substring(1)
    if ($packageVersion -notmatch $semVerPattern) { throw "Invalid package SemVer tag: $Tag" }

    $major = [int]$Matches[1]
    $minor = [int]$Matches[2]
    $patch = [int]$Matches[3]

    if ($major -eq 1 -and $minor -eq 0 -and $patch -gt 0) {
        return "0.$patch.0"
    }
    if ($major -lt 1) { throw "Package major must be at least 1: $Tag" }
    return "$($major - 1).$minor.$patch"
}

$cases = @(
    @{ Public = '0.17.0'; Package = '1.17.0'; Tag = 'v1.17.0'; Display = '0.17.0' },
    @{ Public = '0.17.1'; Package = '1.17.1'; Tag = 'v1.17.1'; Display = '0.17.1' },
    @{ Public = '0.18.0'; Package = '1.18.0'; Tag = 'v1.18.0'; Display = '0.18.0' },
    @{ Public = '0.20.0'; Package = '1.20.0'; Tag = 'v1.20.0'; Display = '0.20.0' },
    @{ Public = '1.0.0'; Package = '2.0.0'; Tag = 'v2.0.0'; Display = '1.0.0' },
    @{ Public = '0.16.0'; Package = '1.16.0'; Tag = 'v1.16.0'; Display = '0.16.0' }
)

foreach ($case in $cases) {
    $actualPackage = Convert-PublicVersionToPackage $case.Public
    if ($actualPackage -ne $case.Package) { throw "Public mapping failed for $($case.Public): $actualPackage" }
    $actualDisplay = Convert-PackageTagToPublicVersion $case.Tag
    if ($actualDisplay -ne $case.Display) { throw "Tag mapping failed for $($case.Tag): $actualDisplay" }
}

$legacyDisplay = Convert-PackageTagToPublicVersion 'v1.0.17'
if ($legacyDisplay -ne '0.17.0') { throw "Legacy tag mapping failed: $legacyDisplay" }

foreach ($invalid in @('00.17.0', '0.017.0', '0.17.00', '0.17', '0.17.0-beta.1', 'v0.17.0')) {
    $thrown = $false
    try { [void](Convert-PublicVersionToPackage $invalid) } catch { $thrown = $true }
    if (-not $thrown) { throw "Invalid version unexpectedly accepted: $invalid" }
}

$legacyPackage = [version]'1.0.17'
$newPackage = [version](Convert-PublicVersionToPackage '0.20.0')
if ($newPackage -le $legacyPackage) { throw "New package version must sort above legacy 1.0.17." }

Write-Host 'Release version mapping tests passed.'
