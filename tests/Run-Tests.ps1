$ErrorActionPreference = 'Stop'

if ($PSVersionTable.PSVersion.Major -lt 7) {
    throw 'Run this script with PowerShell 7 or later (pwsh).'
}

$projectRoot = Split-Path -Parent $PSScriptRoot
$sourceFiles = @(
    (Join-Path $projectRoot 'src/SortingDomain.cs'),
    (Join-Path $projectRoot 'src/FarmHarvestRules.cs'),
    (Join-Path $PSScriptRoot 'FarmHarvestRulesTests.cs'),
    (Join-Path $projectRoot 'src/ChestRulePersistence.cs'),
    (Join-Path $projectRoot 'src/ChestNameRules.cs'),
    (Join-Path $projectRoot 'src/SettlerPathRules.cs'),
    (Join-Path $PSScriptRoot 'SettlerPathRulesTests.cs'),
    (Join-Path $PSScriptRoot 'ChestNameRulesTests.cs'),
    (Join-Path $PSScriptRoot 'ChestRulePersistenceTests.cs'),
    (Join-Path $projectRoot 'src/SourceRules.cs'),
    (Join-Path $projectRoot 'src/BlockedCargoRules.cs'),
    (Join-Path $projectRoot 'src/SettlerMapRules.cs'),
    (Join-Path $projectRoot 'src/SettlementRules.cs'),
    (Join-Path $PSScriptRoot 'SettlementRulesTests.cs'),
    (Join-Path $PSScriptRoot 'SettlerMapRulesTests.cs'),
    (Join-Path $PSScriptRoot 'BlockedCargoRulesTests.cs'),
    (Join-Path $projectRoot 'src/ScanMemo.cs'),
    (Join-Path $projectRoot 'src/RouteRetryGate.cs'),
    (Join-Path $projectRoot 'src/SettlerDoorRules.cs'),
    (Join-Path $PSScriptRoot 'SettlerDoorRulesTests.cs'),
    (Join-Path $PSScriptRoot 'RouteRetryGateTests.cs'),
    (Join-Path $projectRoot 'src/ChestReachRules.cs'),
    (Join-Path $projectRoot 'src/SettlerFunRules.cs'),
    (Join-Path $projectRoot 'src/SettlerAnimationRules.cs'),
    (Join-Path $projectRoot 'src/SettlerLifecycleRules.cs'),
    (Join-Path $PSScriptRoot 'SettlerLifecycleRulesTests.cs'),
    (Join-Path $PSScriptRoot 'SettlerFunRulesTests.cs'),
    (Join-Path $PSScriptRoot 'ChestReachRulesTests.cs'),
    (Join-Path $PSScriptRoot 'ScanMemoTests.cs'),
    (Join-Path $PSScriptRoot 'SourceRulesTests.cs'),
    (Join-Path $projectRoot 'src/TransferRecovery.cs'),
    (Join-Path $projectRoot 'src/TransferProtocolRules.cs'),
    (Join-Path $PSScriptRoot 'TransferProtocolRulesTests.cs'),
    (Join-Path $projectRoot 'src/GuardBoundaryRules.cs'),
    (Join-Path $PSScriptRoot 'GuardBoundaryRulesTests.cs'),
    (Join-Path $projectRoot 'src/DefenseDomain.cs'),
    (Join-Path $projectRoot 'src/SeatDomain.cs'),
    (Join-Path $projectRoot 'src/StorageLayoutRules.cs'),
    (Join-Path $projectRoot 'src/AppearancePresets.cs'),
    (Join-Path $projectRoot 'src/EquipmentRules.cs'),
    (Join-Path $projectRoot 'src/NpcCareRules.cs'),
    (Join-Path $PSScriptRoot 'NpcCareRulesTests.cs'),
    (Join-Path $projectRoot 'src/RecruitmentRules.cs'),
    (Join-Path $projectRoot 'src/RecruitmentProbe.cs'),
    (Join-Path $PSScriptRoot 'RecruitmentProbeTests.cs'),
    (Join-Path $projectRoot 'src/NpcCommandRules.cs'),
    (Join-Path $projectRoot 'src/NpcDialogueRules.cs'),
    (Join-Path $projectRoot 'src/MultiplayerRules.cs'),
    (Join-Path $projectRoot 'src/StableLinkRules.cs'),
    (Join-Path $projectRoot 'src/AlarmRules.cs'),
    (Join-Path $PSScriptRoot 'NpcDialogueRulesTests.cs'),
    (Join-Path $PSScriptRoot 'MultiplayerRulesTests.cs'),
    (Join-Path $PSScriptRoot 'StableLinkRulesTests.cs'),
    (Join-Path $PSScriptRoot 'AlarmRulesTests.cs'),
    (Join-Path $PSScriptRoot 'NpcCommandRulesTests.cs'),
    (Join-Path $PSScriptRoot 'RecruitmentRulesTests.cs'),
    (Join-Path $PSScriptRoot 'EquipmentRulesTests.cs'),
    (Join-Path $PSScriptRoot 'AppearancePresetsTests.cs'),
    (Join-Path $PSScriptRoot 'StorageLayoutTests.cs'),
    (Join-Path $PSScriptRoot 'SortingRulesTests.cs'),
    (Join-Path $PSScriptRoot 'TransferRecoveryTests.cs'),
    (Join-Path $PSScriptRoot 'DefenseDomainTests.cs'),
    (Join-Path $PSScriptRoot 'SeatDomainTests.cs')
)
foreach ($file in $sourceFiles) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
        throw "Required test source is missing: $file"
    }
}

# Add-Type compiles into the current PowerShell process, using its host framework.
# No project restore, SDK, game assemblies, or Unity runtime is needed.
Add-Type -Path $sourceFiles
[ValheimNpcCompanions.Tests.SortingRulesTests]::Run()
[ValheimNpcCompanions.Tests.FarmHarvestRulesTests]::Run()
[ValheimNpcCompanions.Tests.ChestRulePersistenceTests]::Run()
[ValheimNpcCompanions.Tests.ChestNameRulesTests]::Run()
[ValheimNpcCompanions.Tests.SettlerPathRulesTests]::Run()
[ValheimNpcCompanions.Tests.TransferRecoveryTests]::Run()
[ValheimNpcCompanions.Tests.TransferProtocolRulesTests]::Run()
[ValheimNpcCompanions.Tests.DefenseDomainTests]::Run()
[ValheimNpcCompanions.Tests.GuardBoundaryRulesTests]::Run()
[ValheimNpcCompanions.Tests.SeatDomainTests]::Run()
[ValheimNpcCompanions.Tests.StorageLayoutTests]::Run()
[ValheimNpcCompanions.Tests.AppearancePresetsTests]::Run()
[ValheimNpcCompanions.Tests.EquipmentRulesTests]::Run()
[ValheimNpcCompanions.Tests.NpcCareRulesTests]::Run()
[ValheimNpcCompanions.Tests.SourceRulesTests]::Run()
[ValheimNpcCompanions.Tests.BlockedCargoRulesTests]::Run()
[ValheimNpcCompanions.Tests.SettlerMapRulesTests]::Run()
[ValheimNpcCompanions.Tests.SettlementRulesTests]::Run()
[ValheimNpcCompanions.Tests.ScanMemoTests]::Run()
[ValheimNpcCompanions.Tests.RouteRetryGateTests]::Run()
[ValheimNpcCompanions.Tests.SettlerDoorRulesTests]::Run()
[ValheimNpcCompanions.Tests.ChestReachRulesTests]::Run()
[ValheimNpcCompanions.Tests.SettlerFunRulesTests]::Run()
[ValheimNpcCompanions.Tests.SettlerLifecycleRulesTests]::Run()
[ValheimNpcCompanions.Tests.RecruitmentRulesTests]::Run()
[ValheimNpcCompanions.Tests.RecruitmentProbeTests]::Run()
[ValheimNpcCompanions.Tests.NpcCommandRulesTests]::Run()
[ValheimNpcCompanions.Tests.NpcDialogueRulesTests]::Run()
[ValheimNpcCompanions.Tests.MultiplayerRulesTests]::Run()
[ValheimNpcCompanions.Tests.StableLinkRulesTests]::Run()
[ValheimNpcCompanions.Tests.AlarmRulesTests]::Run()
& (Join-Path $PSScriptRoot 'Run-InventoryTests.ps1')
# Isolate the Unity/Harmony harness stubs from native assemblies loaded above.
& (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File (Join-Path $PSScriptRoot 'Run-AnimatorCompatibilityTests.ps1')
if ($LASTEXITCODE -ne 0) { throw 'Animator compatibility tests failed.' }
& (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File (Join-Path $PSScriptRoot 'Run-PathCornerTests.ps1')
if ($LASTEXITCODE -ne 0) { throw 'Path corner tests failed.' }
Write-Output 'Passed: SettlementRulesTests, SettlerMapRulesTests, SortingRulesTests, TransferRecoveryTests, TransferProtocolRulesTests, DefenseDomainTests, SeatDomainTests, StorageLayoutTests, AppearancePresetsTests, EquipmentRulesTests, NpcCareRulesTests, SourceRulesTests, ScanMemoTests, ChestReachRulesTests, SettlerFunRulesTests, RecruitmentRulesTests, RecruitmentProbeTests, NpcCommandRulesTests, NpcDialogueRulesTests, MultiplayerRulesTests, StableLinkRulesTests and AlarmRulesTests.'



