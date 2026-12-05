#Requires -Version 7.2
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$gameRoot = Join-Path $env:APPDATA 'Thunderstore Mod Manager/DataFolder/Valheim'
$targetProfile = Join-Path $gameRoot 'profiles/NPC Mod Test'
$sourceManifest = Join-Path $gameRoot 'profiles/Default/mods.yml'
$packRoot = Join-Path $gameRoot 'cache/denikson-BepInExPack_Valheim/5.4.2351/BepInExPack_Valheim'
$jotunnPath = Join-Path $gameRoot 'cache/ValheimModding-Jotunn/2.30.2/plugins/Jotunn.dll'
$modPath = Join-Path $PSScriptRoot 'dist/ValheimNpcCompanions.dll'
if (!(Test-Path -LiteralPath (Join-Path $targetProfile 'mods.yml'))) {
    throw 'Create the NPC Mod Test profile in Thunderstore first.'
}
$existing = Get-Content -Raw -LiteralPath (Join-Path $targetProfile 'mods.yml')
if ($existing.Trim() -ne '[]' -and $existing -notmatch 'Crist-NPC_Companions_Prototype') {
    throw 'Target profile is not empty or an existing NPC prototype profile. Deployment stopped.'
}
foreach ($required in @($sourceManifest, $packRoot, $jotunnPath, $modPath)) {
    if (!(Test-Path -LiteralPath $required)) { throw "Missing $required" }
}
# Preserve the manager's installed-package schema for the two known local dependencies.
$entries = [regex]::Split((Get-Content -Raw -LiteralPath $sourceManifest), '(?m)(?=^- manifestVersion:)')
$dependencyEntries = @($entries | Where-Object {
    $_ -match '(?m)^  name: (denikson-BepInExPack_Valheim|ValheimModding-Jotunn)\s*$'
})
if ($dependencyEntries.Count -ne 2) { throw 'Expected exactly the BepInEx and Jotunn manifest entries.' }
Get-ChildItem -LiteralPath $packRoot -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $targetProfile -Recurse -Force
}
$jotunnDestination = Join-Path $targetProfile 'BepInEx/plugins/ValheimModding-Jotunn'
$modDestination = Join-Path $targetProfile 'BepInEx/plugins/Crist-NPC_Companions_Prototype'
New-Item -ItemType Directory -Path $jotunnDestination,$modDestination -Force | Out-Null
Copy-Item -LiteralPath $jotunnPath -Destination (Join-Path $jotunnDestination 'Jotunn.dll') -Force
Copy-Item -LiteralPath $modPath -Destination (Join-Path $modDestination 'ValheimNpcCompanions.dll') -Force
$localManifest = @'
- manifestVersion: 1
  name: Crist-NPC_Companions_Prototype
  authorName: Crist
  websiteUrl: ''
  displayName: NPC_Quartermaster
  description: Base quartermaster with category/item sorting, carried resources, and nearby alerts.
  gameVersion: '0'
  networkMode: both
  packageType: other
  installMode: managed
  installedAtTime: __TIMESTAMP__
  loaders: []
  dependencies:
    - denikson-BepInExPack_Valheim-5.4.2351
    - ValheimModding-Jotunn-2.30.2
  incompatibilities: []
  optionalDependencies: []
  versionNumber:
    major: 0
    minor: 4
    patch: 48
  enabled: true
  onlineSource: false
  trustedPackage: false
'@
$localManifest = $localManifest.Replace('__TIMESTAMP__', [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds().ToString())
($dependencyEntries[0].TrimEnd() + "`n" + $dependencyEntries[1].TrimEnd() + "`n" + $localManifest) |
    Set-Content -LiteralPath (Join-Path $targetProfile 'mods.yml') -Encoding utf8
Write-Host "Deployed three mods to $targetProfile"
Write-Host 'Switch away from and back to the profile in Thunderstore to refresh the installed list.'





