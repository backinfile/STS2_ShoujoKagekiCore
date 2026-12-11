param(
    [string]$StableGameDir = $env:SHOUJO_STABLE_GAME,
    [string]$BetaGameDir = $env:SHOUJO_BETA_GAME,
    [string]$Godot = $env:GODOT_BIN,
    [string]$TelemetryEndpointPath = $env:SHOUJO_TELEMETRY_ENDPOINT_PATH,
    [string]$OutputDirectory = '',
    [string]$Version = '2.1.0',
    [string]$MainGameDir = $env:SHOUJO_MAIN_GAME,
    [string]$BaseLibPath,
    [switch]$ManifestLoading
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not $TelemetryEndpointPath) {
    $localEndpoint = Join-Path $root 'artifacts/private/CoreTelemetryEndpoint.json'
    if (Test-Path -LiteralPath $localEndpoint -PathType Leaf) { $TelemetryEndpointPath = $localEndpoint }
}
if ($TelemetryEndpointPath -and -not (Test-Path -LiteralPath $TelemetryEndpointPath -PathType Leaf)) { throw 'TelemetryEndpointPath must identify an existing endpoint configuration.' }
if (-not $BetaGameDir -or -not $Godot -or (-not $ManifestLoading -and (-not $StableGameDir -or -not $MainGameDir))) {
    throw 'Provide BetaGameDir and Godot, plus StableGameDir and MainGameDir for the compatibility package.'
}
if ($BaseLibPath) { $BaseLibPath = (Resolve-Path -LiteralPath $BaseLibPath).Path }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root 'dist/ShoujoKagekiCore' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Output directory already exists. Select a fresh OutputDirectory.' }
$publishedSdk = $output + '-sdk'
if ($ManifestLoading -and (Test-Path -LiteralPath $publishedSdk)) { throw 'SDK directory already exists. Select a fresh OutputDirectory.' }
$betaBaseline = '0.113.0'
if ($ManifestLoading) {
    $release = Get-Content -LiteralPath (Join-Path $BetaGameDir 'release_info.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $betaBaseline = $release.version.TrimStart('v')
    if ([Version]$betaBaseline -lt [Version]'0.115.0') { throw 'Manifest loading requires game v0.115.0 or newer.' }
}
$staging = Join-Path $root ('artifacts/package-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $staging | Out-Null
New-Item -ItemType File -Force -Path (Join-Path $root 'artifacts/.gdignore') | Out-Null
function Build-Core([string]$project, [string]$game, [string]$api) {
    $arguments = @('build', (Join-Path $root $project), '-c', 'ExportRelease', '--nologo', '-v:q', "-p:GameDir=$game", "-p:Sts2Api=$api", "-p:CoreVersion=$Version", "-p:GodotProjectDir=$root/")
    if ($TelemetryEndpointPath) { $arguments += "-p:TelemetryEndpointPath=$TelemetryEndpointPath" }
    if ($BaseLibPath) { $arguments += "-p:BaseLibPath=$BaseLibPath" }
    if ($ManifestLoading) { $arguments += '-p:CoreManifestLoading=true' }
    & dotnet @arguments
    if ($LASTEXITCODE) { throw "Core $api build failed." }
}
$apiAssembly = "lib/$Version/api/ShoujoKagekiCore.Api.V1.dll"
$resourcePack = "resources/$Version/Core.Resources.pck"
$games = [ordered]@{ stable = $StableGameDir; main = $MainGameDir; beta = $BetaGameDir }
if ($ManifestLoading) {
    $apiAssembly = 'ShoujoKagekiCore.Api.V1.dll'
    $resourcePack = 'Core.Resources.pck'
    $games = [ordered]@{ beta = $BetaGameDir }
}
$targets = [ordered]@{}
$bounds = @{
    stable = '0.107.1', '0.107.1'
    main = '0.111.0', '0.111.1'
    beta = $betaBaseline, $betaBaseline
}
foreach ($api in $games.Keys) {
    Build-Core 'src/Runtime/ShoujoKagekiCore.Runtime.csproj' $games[$api] $api
    $name = (Get-Culture).TextInfo.ToTitleCase($api)
    $assemblyName = "ShoujoKagekiCore.Runtime.$name.dll"
    $assembly = if ($ManifestLoading) { $assemblyName } else { "lib/$Version/$api/$assemblyName" }
    $destination = Join-Path $staging $assembly
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
    Copy-Item -LiteralPath (Join-Path $root ".godot/mono/temp/bin/ExportRelease/$assemblyName") -Destination $destination
    $targets[$api] = [ordered]@{ minimumGameVersion=$bounds[$api][0]; maximumGameVersion=$bounds[$api][1]; assembly=$assembly }
}
$apiDestination = Join-Path $staging $apiAssembly
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $apiDestination) | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'src/Api.V1/bin/ExportRelease/net9.0/ShoujoKagekiCore.Api.V1.dll') -Destination $apiDestination
if ($ManifestLoading) {
    Build-Core 'src/Bootstrap/ShoujoKagekiCore.Bootstrap.csproj' $BetaGameDir 'beta'
} else {
    Build-Core 'src/Bootstrap/ShoujoKagekiCore.Bootstrap.csproj' $StableGameDir 'stable'
}
Copy-Item -LiteralPath (Join-Path $root 'src/Bootstrap/bin/ExportRelease/net9.0/ShoujoKagekiCore.dll') -Destination $staging
$manifest = Get-Content -LiteralPath (Join-Path $root 'ShoujoKagekiCore.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$manifest.version = $Version
$sdk = Join-Path $staging 'sdk'
if ($ManifestLoading) {
    $manifest | Add-Member -NotePropertyName min_game_version -NotePropertyValue $betaBaseline
    $manifest | Add-Member -NotePropertyName extra_dlls -NotePropertyValue @($apiAssembly, $targets.beta.assembly)
    $manifest | Add-Member -NotePropertyName extra_pcks -NotePropertyValue @($resourcePack)
    $sdk = "$staging-sdk"
}
$manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $staging 'ShoujoKagekiCore.json') -Encoding UTF8
New-Item -ItemType Directory -Force -Path $sdk | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'sdk/pack-character.ps1'), (Join-Path $root 'sdk/validate-package.ps1'), (Join-Path $root 'sdk/CharacterLoader.cs') -Destination $sdk
Copy-Item -LiteralPath (Join-Path $root 'src/Bootstrap/Bundle.cs') -Destination (Join-Path $sdk 'BundleValidation.cs')
if ($ManifestLoading) { Copy-Item -LiteralPath $apiDestination -Destination $sdk }
$import = Start-Process -FilePath $Godot -ArgumentList '--headless','--editor','--path',('"'+$root+'"'),'--import','--quit' -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput (Join-Path $root 'artifacts/import.log') -RedirectStandardError (Join-Path $root 'artifacts/import-errors.log')
if ($import.ExitCode) { throw 'Godot resource import failed. See artifacts/import-errors.log.' }
$pack = Join-Path $staging $resourcePack
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $pack) | Out-Null
& $Godot --headless --path $root --script tools/pack.gd -- $pack
if ($LASTEXITCODE -or -not (Test-Path -LiteralPath $pack)) { throw 'Core resource packing failed.' }
$files = [ordered]@{}
Get-ChildItem -LiteralPath $staging -Recurse -File | Sort-Object FullName | ForEach-Object {
    $relative = [IO.Path]::GetRelativePath($staging, $_.FullName).Replace('\','/')
    $files[$relative] = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
}
$bundle = [ordered]@{
    format=1; bootstrapProtocol=1; releaseVersion=$Version; apiMajor=1; apiVersion='1.9.0'; apiAssembly=$apiAssembly
    baseLibMinimumVersion='3.4.8'; resourceVersion=$Version; resourcePack=$resourcePack; saveProtocol=2; networkProtocol=2
    features=@('player-state-events@1','card-clone-events@1','model-method-scopes@1','shine-reward-pools@1','shine-rewards@1','card-staging@1','card-payloads@1','player-choices@1','card-picking@1','card-upgrades@1','music-overrides@1','shine@1','shine-archive-consumption@1','diagnostics@1','music@1','configuration@1','card-play-routing@1','card-effects@1','card-execution@1','card-options@1','effect-registration@1','movement-pipeline@1','model-execution@1','card-copies@1','card-snapshots@1','card-selection@1','presentation@1','temporary-music@1') + @(if (Test-Path (Join-Path $root 'src/Modules/Telemetry')) { 'telemetry@1' }) + @(if (Test-Path (Join-Path $root 'src/Modules/Exports')) { 'card-export@1' })
    targets=$targets
    files=$files
}
if ($ManifestLoading) { $bundle.manifestLoading = $true }
$bundle | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $staging 'core.bundle') -Encoding UTF8
$null = & (Join-Path $root 'sdk/validate-package.ps1') -CorePackage $staging -Strict
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $output) | Out-Null
Move-Item -LiteralPath $staging -Destination $output
if ($ManifestLoading) {
    Move-Item -LiteralPath $sdk -Destination $publishedSdk
    Write-Host "Core SDK $publishedSdk"
}
Write-Host "Core package $output"
