#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Prepare')]
param(
    [Parameter(Mandatory)][string]$CorePackage,
    [Parameter(Mandatory)][ValidateSet('ShoujoKagekiAijoKaren', 'ShoujoKagekiJunna')][string]$ModId,
    [Parameter(Mandatory)][ValidateSet('public', 'public-beta')][string]$WorkshopBranch,
    [Parameter(Mandatory, ParameterSetName='Prepare')][string]$RoleDirectory,
    [Parameter(Mandatory, ParameterSetName='Prepare')][string]$OutputDirectory,
    [Parameter(Mandatory, ParameterSetName='Prepare')][string]$PreviewImage,
    [Parameter(Mandatory, ParameterSetName='Prepare')][System.Collections.IDictionary]$WorkshopConfig,
    [Parameter(ParameterSetName='Prepare')][ValidatePattern('^[1-9][0-9]*$')][string]$WorkshopId,
    [Parameter(Mandatory, ParameterSetName='Validate')][string]$Workspace
)
$ErrorActionPreference = 'Stop'
$core = & (Join-Path $PSScriptRoot 'validate-package.ps1') -CorePackage $CorePackage -Strict
if ($core.Bundle.workshopBranch -cne $WorkshopBranch) {
    throw 'The Core package does not match the requested Workshop branch.'
}
$embedCore = $ModId -eq 'ShoujoKagekiAijoKaren'
$target = if ($WorkshopBranch -eq 'public') { $core.Bundle.targets.main } else { $core.Bundle.targets.beta }

function Read-Json([string]$Path) {
    Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable
}

function Assert-RolePackage([string]$Root) {
    $expected = @("$ModId.dll", "$ModId.pck", "$ModId.json", 'core.requirements', 'core.package.lock')
    $entries = @(Get-ChildItem -LiteralPath $Root -Force)
    if (($entries | Where-Object { $_.PSIsContainer -or $_.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) }) -or
        $entries.Count -ne $expected.Count -or (Compare-Object $expected $entries.Name -CaseSensitive)) {
        throw "Workshop character content must contain only the direct-load files for $ModId."
    }
    $manifest = Read-Json (Join-Path $Root "$ModId.json")
    $lock = Read-Json (Join-Path $Root 'core.package.lock')
    $requirements = Read-Json (Join-Path $Root 'core.requirements')
    $coreDependency = @($manifest.dependencies | Where-Object id -CEQ 'ShoujoKagekiCore')
    if ($manifest.id -cne $ModId -or -not $manifest.has_dll -or -not $manifest.has_pck -or
        $manifest.Contains('extra_dlls') -or $manifest.Contains('extra_pcks') -or
        $requirements.modId -cne $ModId -or $coreDependency.Count -ne 1 -or
        $coreDependency[0].min_version -cne $core.Bundle.releaseVersion -or
        $manifest.dependencies.id -cnotcontains 'BaseLib' -or
        $manifest.min_game_version -cne $target.minimumGameVersion -or
        -not $lock.manifestLoading -or $lock.workshopBranch -cne $WorkshopBranch -or
        $lock.minimumGameVersion -cne $target.minimumGameVersion -or $lock.releaseVersion -cne $core.Bundle.releaseVersion) {
        throw 'Character manifest, branch, game baseline or Core dependency does not match the Core package.'
    }
    $roleFiles = @($expected | Where-Object { $_ -ne 'core.package.lock' })
    if ($lock.characterFiles.Count -ne $roleFiles.Count -or
        $lock.files.Count -ne (@($core.Bundle.files.PSObject.Properties).Count + 1)) {
        throw 'Character package lock has an incomplete file list.'
    }
    foreach ($name in $roleFiles) {
        if ($lock.characterFiles[$name] -ine (Get-FileHash -LiteralPath (Join-Path $Root $name)).Hash) {
            throw "Role package checksum failed: $name."
        }
    }
    foreach ($entry in $core.Bundle.files.PSObject.Properties) {
        if ($lock.files[$entry.Name] -ine $entry.Value) { throw "Core package lock differs on $($entry.Name)." }
    }
    $bundleHash = (Get-FileHash -LiteralPath (Join-Path $core.Root 'core.bundle')).Hash
    if ($lock.files['core.bundle'] -ine $bundleHash) { throw 'Character package lock points to a different Core bundle.' }

    $version = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $Root "$ModId.dll"))
    if ($version.OriginalFilename -ne "$ModId.dll") { throw "Expected direct character assembly $ModId.dll." }
}

function Assert-Preview([string]$Path) {
    $preview = Get-Item -LiteralPath $Path
    if ($preview.PSIsContainer -or $preview.Length -ge 1MB -or $preview.Length -lt 8) {
        throw 'Workshop preview must be a PNG smaller than 1 MB.'
    }
    $signature = [IO.File]::ReadAllBytes($preview.FullName)
    if ([Convert]::ToHexString($signature[0..7]) -ne '89504E470D0A1A0A') {
        throw 'Workshop preview must be a PNG.'
    }
}

function Assert-WorkshopConfig($Config, [string]$ItemId) {
    if ((-not $ItemId -and (-not $Config.title -or -not $Config.description)) -or
        $Config.visibility -notin @('public', 'unlisted', 'friends_only', 'private') -or
        $Config.minBranch -cne $WorkshopBranch -or $Config.maxBranch -cne $WorkshopBranch) {
        throw 'Role Workshop config or branch bounds are invalid.'
    }
    $deps = @($Config.dependencies)
    $baseLibId = [ulong]3737335127
    $expectedCount = if ($embedCore) { 1 } else { 2 }
    if ($deps.Count -ne $expectedCount -or $deps -notcontains $baseLibId -or
        ($deps | Where-Object { $_ -notmatch '^[1-9][0-9]*$' }) -or
        ($ItemId -and $deps -contains [ulong]$ItemId) -or ($expectedCount -eq 2 -and $deps[0] -eq $deps[1])) {
        throw 'Workshop dependencies must identify BaseLib and, for Junna, the independent Core item.'
    }
}

function Assert-EmbeddedCore([string]$Path) {
    $embedded = & (Join-Path $PSScriptRoot 'validate-package.ps1') -CorePackage $Path -Strict
    if ((Get-FileHash -LiteralPath (Join-Path $embedded.Root 'core.bundle')).Hash -ne
        (Get-FileHash -LiteralPath (Join-Path $core.Root 'core.bundle')).Hash) {
        throw 'Embedded Core must match the independent branch package.'
    }
}

if ($PSCmdlet.ParameterSetName -eq 'Prepare') {
    $source = (Resolve-Path -LiteralPath $RoleDirectory).Path
    $output = [IO.Path]::GetFullPath($OutputDirectory)
    if (Test-Path -LiteralPath $output) { throw 'Workshop output already exists. Select a fresh directory.' }
    if ($output.StartsWith($source + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
        $output.StartsWith($core.Root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Workshop output must be outside the source packages.'
    }
    Assert-RolePackage $source
    Assert-Preview $PreviewImage
    $WorkshopConfig['minBranch'] = $WorkshopBranch
    $WorkshopConfig['maxBranch'] = $WorkshopBranch
    Assert-WorkshopConfig $WorkshopConfig $WorkshopId
    $content = Join-Path $output 'content'
    $sourceCore = Join-Path (Split-Path -Parent $source) 'ShoujoKagekiCore'
    if ($embedCore) { Assert-EmbeddedCore $sourceCore }
    New-Item -ItemType Directory -Path $content -Force | Out-Null
    Copy-Item -LiteralPath $source -Destination (Join-Path $content $ModId) -Recurse
    if ($embedCore) { Copy-Item -LiteralPath $sourceCore -Destination $content -Recurse }
    Copy-Item -LiteralPath $PreviewImage -Destination (Join-Path $output 'image.png')
    $WorkshopConfig | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'workshop.json') -Encoding UTF8
    if ($WorkshopId) { Set-Content -LiteralPath (Join-Path $output 'mod_id.txt') -Value $WorkshopId -Encoding UTF8 }
    $Workspace = $output
}
$root = (Resolve-Path -LiteralPath $Workspace).Path
$content = Join-Path $root 'content'
$entries = @(Get-ChildItem -LiteralPath $content -Force)
$expected = if ($embedCore) { @($ModId, 'ShoujoKagekiCore') } else { @($ModId) }
if ($entries.Count -ne $expected.Count -or (Compare-Object $expected $entries.Name -CaseSensitive) -or
    ($entries | Where-Object { -not $_.PSIsContainer -or $_.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) })) {
    throw 'Unexpected directories in Workshop character content.'
}
Assert-RolePackage (Join-Path $content $ModId)
if ($embedCore) { Assert-EmbeddedCore (Join-Path $content 'ShoujoKagekiCore') }
Assert-Preview (Join-Path $root 'image.png')
$itemIdFile = Join-Path $root 'mod_id.txt'
$itemId = ''
if (Test-Path -LiteralPath $itemIdFile) {
    $itemId = (Get-Content -LiteralPath $itemIdFile -Raw).Trim()
    if ($itemId -notmatch '^[1-9][0-9]*$') { throw 'Invalid Workshop item ID.' }
    $null = [ulong]::Parse($itemId)
}
Assert-WorkshopConfig (Read-Json (Join-Path $root 'workshop.json')) $itemId
[pscustomobject]@{ Workspace=$root; ModId=$ModId; WorkshopBranch=$WorkshopBranch; WorkshopId=$itemId }
