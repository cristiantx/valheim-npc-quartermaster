#Requires -Version 7.2
[CmdletBinding()]
param(
    [string]$ValheimPath = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim',
    [string]$ProfilePath = "$env:APPDATA\Thunderstore Mod Manager\DataFolder\Valheim\profiles\Default"
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Build.ps1') -ValheimPath $ValheimPath -ProfilePath $ProfilePath
foreach ($required in @("$ValheimPath/valheim.exe", "$ValheimPath/winhttp.dll", "$ProfilePath/BepInEx/core/BepInEx.Preloader.dll")) {
    if (!(Test-Path -LiteralPath $required)) { throw "Missing $required. This launcher requires the existing Windows Doorstop loader." }
}
$testRoot = Join-Path $PSScriptRoot 'test-profile/BepInEx'
foreach ($directory in @('core', 'config', 'plugins/Jotunn', 'plugins/NpcCompanions')) {
    New-Item -ItemType Directory -Path (Join-Path $testRoot $directory) -Force | Out-Null
}
Get-ChildItem -LiteralPath (Join-Path $ProfilePath 'BepInEx/core') -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $testRoot 'core') -Force
}
Copy-Item -LiteralPath (Join-Path $ProfilePath 'BepInEx/plugins/ValheimModding-Jotunn/Jotunn.dll') -Destination (Join-Path $testRoot 'plugins/Jotunn/Jotunn.dll') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'dist/ValheimNpcCompanions.dll') -Destination (Join-Path $testRoot 'plugins/NpcCompanions/ValheimNpcCompanions.dll') -Force
$configPath = Join-Path $testRoot 'config/BepInEx.cfg'
if (!(Test-Path -LiteralPath $configPath)) {
    @'
[Logging.Console]
Enabled = false

[Logging.Disk]
Enabled = true
LogLevels = Fatal, Error, Warning, Message, Info

[Preloader.Entrypoint]
Assembly = UnityEngine.CoreModule.dll
Type = GameObject
Method = .cctor
'@ | Set-Content -LiteralPath $configPath -Encoding utf8
}
# The launcher only changes arguments for this process; it never edits the game's Doorstop configuration.
$launcher = @'
@echo off
setlocal
set "VALHEIM=__VALHEIM__"
if not exist "%VALHEIM%\valheim.exe" (
  echo Valheim was not found. Re-run Setup-TestProfile.ps1 with -ValheimPath.
  pause
  exit /b 1
)
if not exist "%~dp0test-profile\BepInEx\core\BepInEx.Preloader.dll" (
  echo Test profile is missing. Run Setup-TestProfile.ps1 first.
  pause
  exit /b 1
)
echo Starting NPC test profile. Create a NEW LOCAL character and world for testing.
start "" /D "%VALHEIM%" "%VALHEIM%\valheim.exe" -console -savedir "%~dp0test-saves" --doorstop-enabled true --doorstop-target-assembly "%~dp0test-profile\BepInEx\core\BepInEx.Preloader.dll"
'@
$launcher.Replace('__VALHEIM__', $ValheimPath) | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'Start-Test.cmd') -Encoding ascii
Write-Host 'Test profile prepared with BepInEx, Jotunn, and NPC Companions only.'
Write-Host "Double-click $(Join-Path $PSScriptRoot 'Start-Test.cmd') when ready. Steam must be running."
