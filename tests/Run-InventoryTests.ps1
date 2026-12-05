param(
    [string]$ValheimManagedPath = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim\valheim_Data\Managed',
    [string]$ModAssemblyPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist/ValheimNpcCompanions.dll'),
    [string]$ProfilePath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'test-profile')
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Run this script with PowerShell 7 or later (pwsh).' }
if (-not (Test-Path -LiteralPath $ValheimManagedPath -PathType Container)) { throw "Valheim managed assemblies not found: $ValheimManagedPath" }
if (-not (Test-Path -LiteralPath $ModAssemblyPath -PathType Leaf)) { throw "Build the mod first; assembly not found: $ModAssemblyPath" }

$assemblyDirs = @($ValheimManagedPath)
foreach ($relative in @('BepInEx/core', 'BepInEx/plugins/Jotunn', 'BepInEx/plugins/NpcCompanions')) {
    $path = Join-Path $ProfilePath $relative
    if (Test-Path -LiteralPath $path -PathType Container) { $assemblyDirs += $path }
}
$assemblyDirs = @($assemblyDirs | Select-Object -Unique)
$resolver = [System.Func[System.Runtime.Loader.AssemblyLoadContext, System.Reflection.AssemblyName, System.Reflection.Assembly]] {
    param($context, $name)
    foreach ($directory in $assemblyDirs) {
        $candidate = Join-Path $directory ($name.Name + '.dll')
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            try { return $context.LoadFromAssemblyPath($candidate) } catch { }
        }
    }
    return $null
}
[System.Runtime.Loader.AssemblyLoadContext]::Default.add_Resolving($resolver)

$managed = [System.Runtime.Loader.AssemblyLoadContext]::Default
$gameAssembly = $managed.LoadFromAssemblyPath((Join-Path $ValheimManagedPath 'assembly_valheim.dll'))
$modAssembly = $managed.LoadFromAssemblyPath([IO.Path]::GetFullPath($ModAssemblyPath))
$worldAccess = $modAssembly.GetType('ValheimNpcCompanions.WorldAccess', $true)
$inventoryType = $gameAssembly.GetType('Inventory', $true)
$itemType = $gameAssembly.GetType('ItemDrop+ItemData', $true)
$sharedType = $gameAssembly.GetType('ItemDrop+ItemData+SharedData', $true)
$utilsAssembly = $managed.LoadFromAssemblyPath((Join-Path $ValheimManagedPath 'assembly_utils.dll'))
$vecType = $utilsAssembly.GetType('Vector2i', $true)
$binding = [Reflection.BindingFlags]'Static,Instance,Public,NonPublic'
$capacityMethod = $worldAccess.GetMethod('Capacity', $binding)
$putMethod = $worldAccess.GetMethod('Put', $binding)
$sameMethod = $worldAccess.GetMethod('SameStack', $binding)
if (-not $capacityMethod -or -not $putMethod -or -not $sameMethod) { throw 'Expected WorldAccess inventory methods were not found in the built mod.' }

function Set-Field($Object, [string]$Name, $Value) {
    $field = $Object.GetType().GetField($Name, $binding)
    if (-not $field) { throw "Expected field missing: $Name" }
    $field.SetValue($Object, $Value)
}
function Get-Field($Object, [string]$Name) { $Object.GetType().GetField($Name, $binding).GetValue($Object) }
function Assert-Equal($Expected, $Actual, [string]$Message) {
    if ($Expected -ne $Actual) { throw "$Message (expected '$Expected', got '$Actual')" }
}
function New-Item([int]$Stack, [string]$CustomValue = 'mod:one') {
    $item = [Activator]::CreateInstance($itemType)
    $shared = [Activator]::CreateInstance($sharedType)
    Set-Field $shared 'm_maxStackSize' 10
    Set-Field $shared 'm_name' '$item_wood'
    Set-Field $item 'm_shared' $shared
    Set-Field $item 'm_stack' $Stack
    Set-Field $item 'm_quality' 3
    Set-Field $item 'm_durability' ([single]74.5)
    Set-Field $item 'm_variant' 2
    Set-Field $item 'm_crafterID' 8123L
    Set-Field $item 'm_crafterName' 'Test Crafter'
    Set-Field $item 'm_worldLevel' 4
    Set-Field $item 'm_pickedUp' $true
    Set-Field $item 'm_cheated' $false
    $customType = $itemType.GetField('m_customData', $binding).FieldType
    $custom = [Activator]::CreateInstance($customType)
    $custom.Add('mod-key', $CustomValue)
    Set-Field $item 'm_customData' $custom
    return $item
}
function New-Inventory([int]$Width, [int]$Height) {
    return [Activator]::CreateInstance($inventoryType, @('metadata-test', $null, $Width, $Height))
}
function Add-At($Inventory, $Item, [int]$X, [int]$Y) {
    $position = [Activator]::CreateInstance($vecType, @($X, $Y))
    $add = $inventoryType.GetMethods($binding) | Where-Object { $_.Name -eq 'AddItem' -and $_.GetParameters().Count -eq 2 -and $_.GetParameters()[0].ParameterType -eq $itemType } | Select-Object -First 1
    if (-not $add.Invoke($Inventory, @($Item, $position))) { throw 'Inventory rejected a test item.' }
}

# Exercise the shipped game Inventory and mod WorldAccess methods, rather than a test copy.
$source = New-Inventory 1 1
$destination = New-Inventory 1 1
$original = New-Item 10
Add-At $source $original 0 0
Assert-Equal 10 $capacityMethod.Invoke($null, @($destination, $original)) 'empty destination capacity'
$moved = [int]$putMethod.Invoke($null, @($destination, $original, 4))
Assert-Equal 4 $moved 'partial transfer amount'
Assert-Equal 10 ([int](Get-Field $original 'm_stack')) 'source remains unchanged until caller commits transaction'
$getAll = $inventoryType.GetMethods($binding) | Where-Object { $_.Name -eq 'GetAllItems' -and $_.GetParameters().Count -eq 0 } | Select-Object -First 1
$placed = $getAll.Invoke($destination, @())[0]
Assert-Equal 4 ([int](Get-Field $placed 'm_stack')) 'destination receives the requested partial stack'
foreach ($name in @('m_quality','m_durability','m_variant','m_crafterID','m_crafterName','m_worldLevel','m_pickedUp','m_cheated')) {
    Assert-Equal (Get-Field $original $name) (Get-Field $placed $name) "cloned stack preserves $name"
}
Assert-Equal 'mod:one' (Get-Field $placed 'm_customData').Get_Item('mod-key') 'cloned stack preserves custom data'
Set-Field $original 'm_stack' ([int](Get-Field $original 'm_stack') - $moved)
Assert-Equal 6 ([int](Get-Field $original 'm_stack')) 'source remainder after transaction commit'
Assert-Equal 10 ([int](Get-Field $original 'm_stack') + [int](Get-Field $placed 'm_stack')) 'partial move preserves total item count'

$differentCustom = New-Item 1 'mod:two'
if ($sameMethod.Invoke($null, @($original, $differentCustom))) { throw 'Stacks with distinct custom data must not merge.' }
$full = New-Inventory 1 1
Add-At $full $differentCustom 0 0
Assert-Equal 0 $capacityMethod.Invoke($null, @($full, $original)) 'distinct custom data has no merge capacity in a full inventory'

Write-Output 'Passed: actual Valheim Inventory and WorldAccess partial-stack metadata checks.'

# An incompatible nearly full stack must not absorb metadata-distinct incoming items.
$mixedDestination = New-Inventory 3 1
$different = New-Item 9 'mod:other'
Add-At $mixedDestination $different 0 0
$incoming = New-Item 10 'mod:incoming'
Assert-Equal 10 $putMethod.Invoke($null, @($mixedDestination, $incoming, 10)) 'metadata-distinct insertion reports exact moved amount'
$mixedItems = @($getAll.Invoke($mixedDestination, @()))
Assert-Equal 19 (($mixedItems | ForEach-Object { [int](Get-Field $_ 'm_stack') } | Measure-Object -Sum).Sum) 'metadata-distinct insertion conserves total count'
Assert-Equal 9 ([int](Get-Field $different 'm_stack')) 'unrelated stack remains unchanged'
$incomingItems = @($mixedItems | Where-Object { (Get-Field $_ 'm_customData').Get_Item('mod-key') -eq 'mod:incoming' })
Assert-Equal 10 (($incomingItems | ForEach-Object { [int](Get-Field $_ 'm_stack') } | Measure-Object -Sum).Sum) 'all incoming metadata stays on incoming items'

$compact = $worldAccess.GetMethod('CompactStacks', $binding)
$stackSerialize = $worldAccess.GetMethod('Serialize', $binding)
$chestToStack = New-Inventory 5 1
$firstStack = New-Item 6
$middleStack = New-Item 6
$lastStack = New-Item 5
$otherMetadataStack = New-Item 3 'mod:other'
$otherQualityStack = New-Item 3
Set-Field $otherQualityStack 'm_quality' 2
$separateStacks = @($firstStack, $middleStack, $lastStack, $otherMetadataStack, $otherQualityStack)
$chestItems = $getAll.Invoke($chestToStack, @())
foreach ($slot in 0..4) {
    # Keep the test stacks separated, as if a player split them in the chest.
    Set-Field $separateStacks[$slot] 'm_gridPos' ([Activator]::CreateInstance($vecType, @($slot, 0)))
    $chestItems.Add($separateStacks[$slot])
}
Assert-Equal $true ($compact.Invoke($null, @($chestToStack, $true))) 'preview finds three compatible partial stacks'
Assert-Equal 6 (Get-Field $firstStack 'm_stack') 'preview leaves the first stack intact'
Assert-Equal 5 ($getAll.Invoke($chestToStack, @()).Count) 'preview leaves every slot occupied'
$beforeStacking = $stackSerialize.Invoke($null, @($chestToStack))
Assert-Equal $true ($compact.Invoke($null, @($chestToStack, $false))) 'compaction merges compatible stacks'
Assert-Equal 4 ($getAll.Invoke($chestToStack, @()).Count) 'compaction frees one slot'
Assert-Equal 10 (Get-Field $firstStack 'm_stack') 'first stack fills to the native limit'
Assert-Equal 7 (Get-Field $middleStack 'm_stack') 'remaining matching items share one partial stack'
Assert-Equal 3 (Get-Field $otherMetadataStack 'm_stack') 'different custom metadata stays separate'
Assert-Equal 3 (Get-Field $otherQualityStack 'm_stack') 'different quality stays separate'
Assert-Equal $false ($compact.Invoke($null, @($chestToStack, $false))) 'a second compaction leaves the chest intact'
$afterStacking = $stackSerialize.Invoke($null, @($chestToStack))
Write-Output 'Passed: in-chest stack preview, quantity conservation, metadata isolation and repeat compaction.'

# Remote equipment selection must match native GetCurrentWeapon predicates.
$selectWeapon = $modAssembly.GetType('ValheimNpcCompanions.GuardEquipment', $true).GetMethod('SelectWeapon', $binding)
$itemEnum = $gameAssembly.GetType('ItemDrop+ItemData+ItemType', $true)
$guardSword = New-Item 1
$guardShield = New-Item 1
$guardBow = New-Item 1
$guardTorch = New-Item 1
Set-Field (Get-Field $guardSword 'm_shared') 'm_itemType' ([Enum]::Parse($itemEnum, 'OneHandedWeapon'))
Set-Field (Get-Field $guardShield 'm_shared') 'm_itemType' ([Enum]::Parse($itemEnum, 'Shield'))
Set-Field (Get-Field $guardBow 'm_shared') 'm_itemType' ([Enum]::Parse($itemEnum, 'Bow'))
Set-Field (Get-Field $guardTorch 'm_shared') 'm_itemType' ([Enum]::Parse($itemEnum, 'Torch'))
if (-not [Object]::ReferenceEquals($guardSword, $selectWeapon.Invoke($null, @($guardSword, $guardShield)))) { throw 'Guard must prefer equipped right-hand weapon.' }
if ($null -ne $selectWeapon.Invoke($null, @($null, $guardShield))) { throw 'A shield alone must not increase guard weapon tier.' }
if (-not [Object]::ReferenceEquals($guardBow, $selectWeapon.Invoke($null, @($null, $guardBow)))) { throw 'Guard must recognize equipped left-hand bow.' }
if ($null -ne $selectWeapon.Invoke($null, @($null, $guardTorch))) { throw 'Left-hand torch must match native unarmed fallback.' }
Write-Output 'Passed: native guard equipment predicates for sword, shield, bow and torch.'

# Real equipment movement preserves the same ItemData rather than recreating template gear.
$gearSource = New-Inventory 2 1
$gearDestination = New-Inventory 2 1
$realWeapon = New-Item 1 'enchantment:preserve'
Set-Field (Get-Field $realWeapon 'm_shared') 'm_itemType' ([Enum]::Parse($itemEnum, 'OneHandedWeapon'))
Add-At $gearSource $realWeapon 0 0
$moveGear = $inventoryType.GetMethods($binding) | Where-Object { $_.Name -eq 'MoveItemToThis' -and $_.GetParameters().Count -eq 2 } | Select-Object -First 1
$null = $moveGear.Invoke($gearDestination, @($gearSource, $realWeapon))
Assert-Equal 0 $getAll.Invoke($gearSource, @()).Count 'equipment move removes source item'
Assert-Equal 1 $getAll.Invoke($gearDestination, @()).Count 'equipment move adds one destination item'
$movedGear = $getAll.Invoke($gearDestination, @())[0]
foreach ($name in @('m_quality','m_durability','m_variant','m_crafterID','m_crafterName','m_worldLevel','m_pickedUp','m_cheated')) {
    Assert-Equal (Get-Field $realWeapon $name) (Get-Field $movedGear $name) "native equipment move preserves $name"
}
Assert-Equal 'enchantment:preserve' (Get-Field $movedGear 'm_customData').Get_Item('mod-key') 'native equipment move preserves enchantment/custom data'

# Validate Harmony bindings against installed game signatures, including private RPC parameter names.
foreach ($patchName in @('NpcFixedAutoSlot','NpcFixedPositionSlot','NpcFixedAmountSlot','NpcEquipmentOpenGuard','NpcEquipmentResponseGuard','NpcEquipmentInsertGuard','NpcEquipmentRemoveGuard','NpcEquipmentMoveGuard','NpcEquipmentMoveAllGuard','NpcEquipmentDropGuard',
    'RecruitmentOfferingsRequestGuard','RecruitmentOfferingsResponseGuard','RecruitmentOfferingMutationGuard','RecruitmentOfferingMoveGuard','RecruitmentOfferingDropGuard','RecruitmentOfferingClickGuard','RecruitmentOfferingsRefreshBeforeUse',
    'OpenDoorOnSettlerRoute','AttachSettlerDoorAccess','ClearAutomaticDoorClose','PaintSettlerMapPins','RebuildSettlerMapPins')) {
    $patch = $modAssembly.GetType('ValheimNpcCompanions.' + $patchName, $true)
    $prefix = $patch.GetMethod('Prefix', $binding)
    if ($null -eq $prefix) { $prefix = $patch.GetMethod('Postfix', $binding) }
    # Reflection inspects actual game metadata without running Harmony's Mono-specific runtime initializer.
    $containerType = $gameAssembly.GetType('Container', $true)
    $humanoidType = $gameAssembly.GetType('Humanoid', $true)
    $targets = switch ($patchName) {
        'NpcFixedAutoSlot' { $inventoryType.GetMethods($binding) | Where-Object { $_.Name -eq 'AddItem' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType -eq $itemType } }
        'NpcFixedPositionSlot' { $inventoryType.GetMethods($binding) | Where-Object { $_.Name -eq 'AddItem' -and $_.GetParameters().Count -eq 2 -and $_.GetParameters()[0].ParameterType -eq $itemType -and $_.GetParameters()[1].ParameterType -eq $vecType } }
        'NpcFixedAmountSlot' { $inventoryType.GetMethods($binding) | Where-Object { $_.Name -eq 'AddItem' -and $_.GetParameters().Count -eq 5 -and $_.GetParameters()[0].ParameterType -eq $itemType } }
        'NpcEquipmentOpenGuard' { $containerType.GetMethods($binding) | Where-Object Name -in @('RPC_RequestOpen','RPC_RequestStack','RPC_RequestTakeAll') }
        'NpcEquipmentResponseGuard' { $containerType.GetMethods($binding) | Where-Object Name -in @('RPC_OpenResponse','RPC_StackResponse','RPC_TakeAllResponse') }
        'NpcEquipmentInsertGuard' { $inventoryType.GetMethods($binding) | Where-Object { $_.Name -in @('AddItem','CanAddItem') -and $_.GetParameters().Count -in @(1,2,5) -and $_.GetParameters()[0].ParameterType -eq $itemType } }
        'NpcEquipmentRemoveGuard' { $inventoryType.GetMethods($binding) | Where-Object { $_.Name -eq 'RemoveItem' -and $_.GetParameters()[0].ParameterType -eq $itemType } }
        'NpcEquipmentMoveGuard' { $inventoryType.GetMethods($binding) | Where-Object Name -eq 'MoveItemToThis' }
        'NpcEquipmentMoveAllGuard' { $inventoryType.GetMethods($binding) | Where-Object Name -eq 'MoveAll' }
        'NpcEquipmentDropGuard' { $humanoidType.GetMethods($binding) | Where-Object Name -eq 'DropItem' }
        'RecruitmentOfferingsRequestGuard' { $containerType.GetMethods($binding) | Where-Object Name -in @('RPC_RequestOpen','RPC_RequestStack','RPC_RequestTakeAll') }
        'RecruitmentOfferingsResponseGuard' { $containerType.GetMethods($binding) | Where-Object Name -in @('RPC_OpenResponse','RPC_StackResponse','RPC_TakeAllResponse') }
        'RecruitmentOfferingMutationGuard' { $inventoryType.GetMethods($binding) | Where-Object { $_.Name -in @('AddItem','RemoveItem') -and $_.GetParameters().Count -in @(1,2,5) -and $_.GetParameters()[0].ParameterType -eq $itemType } }
        'RecruitmentOfferingMoveGuard' { $inventoryType.GetMethods($binding) | Where-Object Name -in @('MoveItemToThis','MoveAll') }
        'RecruitmentOfferingDropGuard' { $humanoidType.GetMethods($binding) | Where-Object Name -eq 'DropItem' }
        'RecruitmentOfferingClickGuard' { $gameAssembly.GetType('InventoryGui', $true).GetMethods($binding) | Where-Object Name -eq 'OnSelectedItem' }
        'RecruitmentOfferingsRefreshBeforeUse' { $containerType.GetMethods($binding) | Where-Object Name -eq 'SetInUse' }
        'OpenDoorOnSettlerRoute' { $gameAssembly.GetType('BaseAI', $true).GetMethods($binding) | Where-Object Name -eq 'MoveTo' }
        'AttachSettlerDoorAccess' { $gameAssembly.GetType('Door', $true).GetMethods($binding) | Where-Object Name -eq 'Awake' }
        'ClearAutomaticDoorClose' { $gameAssembly.GetType('Door', $true).GetMethods($binding) | Where-Object Name -eq 'RPC_UseDoor' }
        'PaintSettlerMapPins' { $gameAssembly.GetType('Minimap', $true).GetMethods($binding) | Where-Object Name -eq 'UpdatePins' }
        'RebuildSettlerMapPins' { $gameAssembly.GetType('Minimap', $true).GetMethods($binding) | Where-Object Name -eq 'ClearPins' }
    }
    if (@($targets).Count -eq 0) { throw "Missing native target for $patchName" }
    foreach ($targetMethod in $targets) {
        if ($null -eq $targetMethod) { throw "Missing native target for $patchName" }
        $nativeParameters = @($targetMethod.GetParameters())
        foreach ($parameter in $prefix.GetParameters()) {
            $expectedType = $null
            if ($parameter.Name -eq '__instance') { $expectedType = $targetMethod.DeclaringType }
            elseif ($parameter.Name -eq '__result') { $expectedType = $targetMethod.ReturnType }
            elseif ($parameter.Name -eq '__args') { $expectedType = [object[]] }
            elseif ($parameter.Name -eq '__originalMethod') { $expectedType = [Reflection.MethodBase] }
            elseif ($parameter.Name -match '^__(\d+)$') {
                $position = [int]$Matches[1]
                if ($position -ge $nativeParameters.Count) { throw "Invalid native ordinal in $patchName" }
                $expectedType = $nativeParameters[$position].ParameterType
            } else {
                $nativeParameter = $nativeParameters | Where-Object Name -EQ $parameter.Name | Select-Object -First 1
                if ($null -eq $nativeParameter) { throw "Unbound Harmony parameter $patchName.$($parameter.Name) on $targetMethod" }
                $expectedType = $nativeParameter.ParameterType
            }
            $actualType = $parameter.ParameterType
            if ($actualType.IsByRef) { $actualType = $actualType.GetElementType() }
            if ($actualType -ne $expectedType) { throw "Harmony type mismatch for $patchName.$($parameter.Name)" }
        }
    }
}
Write-Output 'Passed: native equipment transfer metadata and equipment/recruitment Harmony signature contracts.'

# Remote identity comes from the character ZDO, as Player.GetPlayerID does, rather
# than the unrelated session UID or the legacy (normally zero) peer player field.
$networkType = $modAssembly.GetType('ValheimNpcCompanions.QuartermasterNetwork', $true)
$characterPlayerId = $networkType.GetMethod('CharacterPlayerId', $binding)
if (-not $characterPlayerId) { throw 'Expected CharacterPlayerId helper was not found; rebuild the mod.' }
$zdoType = $gameAssembly.GetType('ZDO', $true)
$zdoIdType = $gameAssembly.GetType('ZDOID', $true)
$extraDataType = $gameAssembly.GetType('ZDOExtraData', $true)
$zdoVarsType = $gameAssembly.GetType('ZDOVars', $true)
$playerIdKey = $zdoVarsType.GetField('s_playerID', $binding).GetValue($null)
$setLong = $extraDataType.GetMethod('Set', $binding, $null, [Type[]]@($zdoIdType, [int], [long]), $null)
$releaseLongs = $extraDataType.GetMethod('ReleaseLongs', $binding)
$sessionUid = 564799673L
$persistentPlayerId = 812345678901L
$characterId = [Activator]::CreateInstance($zdoIdType, @($sessionUid, [uint32]777))
# ZDO's constructor calls Unity native rotation code. Its long-data accessor only
# needs m_uid, so bypass that constructor and exercise the actual native data store.
$characterData = [Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($zdoType)
Set-Field $characterData 'm_uid' $characterId
try {
    Assert-Equal 0L $characterPlayerId.Invoke($null, [object[]]@($null)) 'missing character has no player identity'
    Assert-Equal 0L $characterPlayerId.Invoke($null, @($characterData)) 'character without playerID does not use its session UID'
    $null = $setLong.Invoke($null, @($characterId, $playerIdKey, $persistentPlayerId))
    Assert-Equal $persistentPlayerId $characterPlayerId.Invoke($null, @($characterData)) 'character identity reads native playerID long data'
    if ($characterPlayerId.Invoke($null, @($characterData)) -eq $sessionUid) { throw 'Character identity must not be the ZDO session UID.' }
} finally {
    $null = $releaseLongs.Invoke($null, @($characterId))
}
Assert-Equal 0L $characterPlayerId.Invoke($null, @($characterData)) 'identity test releases its native ZDO long data'
Write-Output 'Passed: native character ZDO identity differs from network session UID and handles missing playerID.'
# Exercise the game's actual JSON serializer against the built configuration type.
$jsonType = $managed.LoadFromAssemblyPath((Join-Path $ValheimManagedPath 'Newtonsoft.Json.dll')).GetType('Newtonsoft.Json.JsonConvert', $true)
$configType = $modAssembly.GetType('ValheimNpcCompanions.QuartermasterConfig', $true)
$deserialize = $jsonType.GetMethod('DeserializeObject', [Type[]]@([string], [Type]))
$serialize = $jsonType.GetMethod('SerializeObject', [Type[]]@([object]))
$legacyConfig = $deserialize.Invoke($null, @('{"HasHome":true,"Chests":[]}', $configType))
Assert-Equal 30.0 ($configType.GetField('WorkRadius').GetValue($legacyConfig)) 'legacy configs default to 30 metres'
$configType.GetField('WorkRadius').SetValue($legacyConfig, [single]100)
$savedConfig = $serialize.Invoke($null, @($legacyConfig))
$loadedConfig = $deserialize.Invoke($null, @($savedConfig, $configType))
Assert-Equal 100.0 ($configType.GetField('WorkRadius').GetValue($loadedConfig)) 'configured radius survives native JSON save/reload'
Write-Output 'Passed: legacy home-radius default and configured-radius native JSON roundtrip.'
# Native ItemData.Load decodes metadata without resolving Unity prefabs; compare complete records.
$snapshots = $modAssembly.GetType('ValheimNpcCompanions.InventorySnapshots', $true)
$equivalent = $snapshots.GetMethod('Equivalent', $binding)
$nativeSnapshot = 'bgAAAAEAECcAAAAAAEkMANvKJlUA'
$oldBytes = [Convert]::FromBase64String($nativeSnapshot); $oldBytes[0] = 109
$oldSnapshot = [Convert]::ToBase64String($oldBytes)
Assert-Equal $true $equivalent.Invoke($null, @($oldSnapshot, $nativeSnapshot)) 'nonempty109 and110 snapshots preserve full decoded metadata'
$changedBytes = [byte[]]$oldBytes.Clone(); $changedBytes[14] = 13
Assert-Equal $false $equivalent.Invoke($null, @([Convert]::ToBase64String($changedBytes), $nativeSnapshot)) 'changed item stack is never normalized away'
$changedBytes = [byte[]]$oldBytes.Clone(); $changedBytes[6] = 17
Assert-Equal $false $equivalent.Invoke($null, @([Convert]::ToBase64String($changedBytes), $nativeSnapshot)) 'changed durability is preserved as a conflict'
$changedBytes = [byte[]]$oldBytes.Clone(); $changedBytes[16] = $changedBytes[16] -bxor 1
Assert-Equal $false $equivalent.Invoke($null, @([Convert]::ToBase64String($changedBytes), $nativeSnapshot)) 'different prefab hash is a conflict'
Assert-Equal $false $equivalent.Invoke($null, @(($oldSnapshot + 'AAAA'), $nativeSnapshot)) 'extra native payload cannot be ignored'
$serializeNative = $worldAccess.GetMethod('Serialize', $binding)
$fullSnapshot = $serializeNative.Invoke($null, @($source))
$oldFull = [Convert]::FromBase64String($fullSnapshot); $oldFull[0] = 109
Assert-Equal $true $equivalent.Invoke($null, @([Convert]::ToBase64String($oldFull), $fullSnapshot)) 'quality variant crafter custom data survive version comparison'
Set-Field $original 'm_crafterName' 'Different Crafter'
$changedFull = $serializeNative.Invoke($null, @($source))
Assert-Equal $false $equivalent.Invoke($null, @($changedFull, $fullSnapshot)) 'crafter metadata edits remain conflicts'
Write-Output 'Passed: nonempty inventory109/110 native metadata equivalence and strict changed-item rejection.'
# Origin matching permits a partial return but never a different item or extra quantity.
$sameCargo = $snapshots.GetMethod('SameCargoIdentity', $binding)
Assert-Equal $true $sameCargo.Invoke($null, @($oldSnapshot, $nativeSnapshot)) 'origin identity survives supported inventory version changes'
$lessBytes = [Convert]::FromBase64String($nativeSnapshot); $lessBytes[14] = 1
$lessSnapshot = [Convert]::ToBase64String($lessBytes)
Assert-Equal $true $sameCargo.Invoke($null, @($nativeSnapshot, $lessSnapshot)) 'partial cargo extraction/delivery retains original source identity'
Assert-Equal $false $sameCargo.Invoke($null, @($lessSnapshot, $nativeSnapshot)) 'cargo cannot grow beyond the picked-up stack'
Assert-Equal $false $sameCargo.Invoke($null, @($fullSnapshot, $changedFull)) 'different crafter metadata invalidates source provenance'
$differentPrefab = [Convert]::FromBase64String($nativeSnapshot); $differentPrefab[16] = $differentPrefab[16] -bxor 1
Assert-Equal $false $sameCargo.Invoke($null, @($nativeSnapshot, [Convert]::ToBase64String($differentPrefab))) 'different prefab cannot use old cargo origin'
Assert-Equal $false $sameCargo.Invoke($null, @('', $nativeSnapshot)) 'legacy cargo without source snapshot needs manual removal'
Assert-Equal $false $sameCargo.Invoke($null, @($nativeSnapshot, 'not-a-snapshot')) 'malformed origin/cargo is rejected safely'
$journalType = $modAssembly.GetType('ValheimNpcCompanions.TransferJournal', $true)
$legacyJournalJson = '{"Id":"tx","Npc":"settler","Chest":"source","BeforeChest":"a","AfterChest":"b","BeforeCargo":"c","AfterCargo":"d"}'
$legacyJournal = $deserialize.Invoke($null, @($legacyJournalJson, $journalType))
Assert-Equal $legacyJournalJson $serialize.Invoke($null, @($legacyJournal)) 'legacy immutable journal remains byte-for-byte serializable after upgrade'
Set-Field $legacyJournal 'ReturnToSource' $true
Set-Field $legacyJournal 'ReturnPrefab' 'Wood'
Set-Field $legacyJournal 'ReturnIssue' 'Wood storage full'
$returnJournalJson = $serialize.Invoke($null, @($legacyJournal))
$returnJournal = $deserialize.Invoke($null, @($returnJournalJson, $journalType))
Assert-Equal $true (Get-Field $returnJournal 'ReturnToSource') 'return direction survives reload'
Assert-Equal 'Wood' (Get-Field $returnJournal 'ReturnPrefab') 'return cooldown item survives reload'
Assert-Equal $returnJournalJson $serialize.Invoke($null, @($returnJournal)) 'return recovery journal remains immutable after reload'
Write-Output 'Passed: native cargo origin metadata, partial quantity, stale/malformed provenance and legacy/return journal reload compatibility.'
$returnSource = New-Inventory 1 1
$returnCargo = New-Inventory 4 1
$returnStored = New-Item 8 'return-metadata'
$returnCarried = New-Item 5 'return-metadata'
$getAll.Invoke($returnSource, @()).Add($returnStored)
$getAll.Invoke($returnCargo, @()).Add($returnCarried)
$returnBeforeSource = $serializeNative.Invoke($null, @($returnSource))
$returnBeforeCargo = $serializeNative.Invoke($null, @($returnCargo))
$returned = $putMethod.Invoke($null, @($returnSource, $returnCarried, 5))
Assert-Equal 2 $returned 'source with partial stack capacity accepts only available room'
$removeAmount = $inventoryType.GetMethod('RemoveItem', $binding, $null, [Type[]]@($itemType, [int]), $null)
$null = $removeAmount.Invoke($returnCargo, @($returnCarried, [int]$returned))
Assert-Equal 10 (Get-Field $returnStored 'm_stack') 'source stack grows by returned quantity'
Assert-Equal 3 (Get-Field $returnCarried 'm_stack') 'undelivered remainder stays as cargo'
Assert-Equal 13 ((Get-Field $returnStored 'm_stack') + (Get-Field $returnCarried 'm_stack')) 'partial return conserves all resources'
$returnAfterSource = $serializeNative.Invoke($null, @($returnSource))
$returnAfterCargo = $serializeNative.Invoke($null, @($returnCargo))
Assert-Equal $true $sameCargo.Invoke($null, @($returnBeforeCargo, $returnAfterCargo)) 'partial return preserves cargo provenance and full metadata'
$recoveryJournal = [Activator]::CreateInstance($journalType)
foreach ($pair in @(@('BeforeChest',$returnBeforeSource), @('AfterChest',$returnAfterSource), @('BeforeCargo',$returnBeforeCargo), @('AfterCargo',$returnAfterCargo))) { Set-Field $recoveryJournal $pair[0] $pair[1] }
$decide = $snapshots.GetMethod('Decide', $binding)
$stackJournal = [Activator]::CreateInstance($journalType)
$emptyStackCargo = $stackSerialize.Invoke($null, @((New-Inventory 4 1)))
foreach ($pair in @(@('BeforeChest',$beforeStacking), @('AfterChest',$afterStacking), @('BeforeCargo',$emptyStackCargo), @('AfterCargo',$emptyStackCargo))) { Set-Field $stackJournal $pair[0] $pair[1] }
Assert-Equal 'ApplyAfter' ($decide.Invoke($null, @($beforeStacking, $emptyStackCargo, $stackJournal)).ToString()) 'recover a pending in-chest stack change'
Assert-Equal 'AlreadyApplied' ($decide.Invoke($null, @($afterStacking, $emptyStackCargo, $stackJournal)).ToString()) 'completed in-chest stacking is not reapplied'
Assert-Equal 'Conflict' ($decide.Invoke($null, @($returnAfterSource, $emptyStackCargo, $stackJournal)).ToString()) 'recovery preserves intervening chest edits'
Assert-Equal 'AlreadyApplied' ($decide.Invoke($null, @($returnAfterSource, $returnAfterCargo, $recoveryJournal)).ToString()) 'replaying a completed return does not add items again'
Assert-Equal 'ApplyAfter' ($decide.Invoke($null, @($returnAfterSource, $returnBeforeCargo, $recoveryJournal)).ToString()) 'return recovery handles chest-first interrupted commit'
Assert-Equal 'ApplyAfter' ($decide.Invoke($null, @($returnBeforeSource, $returnAfterCargo, $recoveryJournal)).ToString()) 'return recovery handles cargo-first interrupted commit'
Write-Output 'Passed: native partial return conservation and completed/half-applied return recovery.'
# Cargo is a detached projection of the canonical four-slot native inventory.
$projection = $modAssembly.GetType('ValheimNpcCompanions.NpcInventoryProjection', $true)
$projectCargo = $projection.GetMethod('Cargo', $binding)
$replaceCargo = $projection.GetMethod('ReplaceCargo', $binding)
$root = New-Inventory 4 1
$rootItems = $getAll.Invoke($root, @())
foreach ($slot in 0..3) {
    $entry = New-Item (2 + $slot) "slot:$slot"
    Set-Field $entry 'm_gridPos' ([Activator]::CreateInstance($vecType, @($slot, 0)))
    $rootItems.Add($entry)
}
$cargoProjection = $projectCargo.Invoke($null, @($root))
$projected = $getAll.Invoke($cargoProjection, @())[0]
Assert-Equal 5 (Get-Field $projected 'm_stack') 'cargo projection selects only cargo slot'
Assert-Equal 'slot:3' (Get-Field $projected 'm_customData').Get_Item('mod-key') 'cargo custom data preserved'
Assert-Equal 0 (Get-Field (Get-Field $projected 'm_gridPos') 'x') 'cargo projection normalizes position'
foreach ($name in @('m_quality','m_durability','m_variant','m_crafterID','m_crafterName','m_worldLevel','m_pickedUp','m_cheated')) {
    Assert-Equal (Get-Field $rootItems[3] $name) (Get-Field $projected $name) "cargo projection preserves $name"
}
Set-Field $projected 'm_stack' 3
Assert-Equal 5 (Get-Field $rootItems[3] 'm_stack') 'projecting cargo does not alias native item'
$null = $replaceCargo.Invoke($null, @($root, $cargoProjection))
Assert-Equal 4 $rootItems.Count 'partial cargo replacement preserves four slots'
Assert-Equal 3 (Get-Field $rootItems[3] 'm_stack') 'partial cargo removal survives projection replacement'
foreach ($slot in 0..2) {
    Assert-Equal "slot:$slot" (Get-Field $rootItems[$slot] 'm_customData').Get_Item('mod-key') 'cargo edit leaves gear and food untouched'
}
$emptyCargo = New-Inventory 4 1
$null = $replaceCargo.Invoke($null, @($root, $emptyCargo))
Assert-Equal 3 $rootItems.Count 'empty cargo removes only cargo slot'
$tooMuch = New-Inventory 4 1
$getAll.Invoke($tooMuch, @()).Add((New-Item 1))
$getAll.Invoke($tooMuch, @()).Add((New-Item 1))
$rejected = $false
try { $null = $replaceCargo.Invoke($null, @($root, $tooMuch)) } catch { $rejected = $true }
Assert-Equal $true $rejected 'multiple cargo stacks rejected'
Assert-Equal 3 $rootItems.Count 'invalid cargo does not mutate inventory'
$mealType = $modAssembly.GetType('ValheimNpcCompanions.NpcMeal', $true)
$meal = $deserialize.Invoke($null, @('{"Name":"Raspberries","Remaining":123.5,"Regen":2}', $mealType))
$mealSaved = $serialize.Invoke($null, @($meal))
$mealLoaded = $deserialize.Invoke($null, @($mealSaved, $mealType))
Assert-Equal 123.5 (Get-Field $mealLoaded 'Remaining') 'remaining healing duration survives JSON reload'
Assert-Equal 2 (Get-Field $mealLoaded 'Regen') 'healing rate survives JSON reload'
Write-Output 'Passed: native cargo projection, partial extraction, metadata isolation, gear/food preservation and meal persistence.'
# Temporary actor state keeps persistent player IDs and one-shot speech flags on reload.
$actType = $modAssembly.GetType('ValheimNpcCompanions.SettlerAct', $true)
$act = $deserialize.Invoke($null, @('{"Id":"act-test","Target":812345678901,"PreviousFollow":812345678902,"PreviousSorting":true,"PauseRevision":17,"Until":160,"Emote":"dance","EmoteUntil":108,"Phrase":"Mostly wood.","Said":true}', $actType))
$actSaved = $serialize.Invoke($null, @($act))
$actLoaded = $deserialize.Invoke($null, @($actSaved, $actType))
Assert-Equal 812345678901L (Get-Field $actLoaded 'Target') 'fun target uses persistent player identity after reload'
Assert-Equal 812345678902L (Get-Field $actLoaded 'PreviousFollow') 'previous follower identity retained for deferred restoration'
Assert-Equal $true (Get-Field $actLoaded 'PreviousSorting') 'previous work mode retained'
Assert-Equal 17 (Get-Field $actLoaded 'PauseRevision') 'revision restoration guard retained'
Assert-Equal $true (Get-Field $actLoaded 'Said') 'already-spoken phrase not replayed by state reload'
Assert-Equal 160 (Get-Field $actLoaded 'Until') 'temporary act expiry retained'
Write-Output 'Passed: native JSON actor identity, prior work/follow state, expiry and one-shot phrase persistence.'
# Value-type native fields must be initialized/tested in C#, avoiding PowerShell boxing copies.
$bodyTestSource = @"
public static class NativeSettlerBodyTest {
 public static void Run() {
  var input = new HitData.DamageModifiers {
   m_nonPlayer = HitData.DamageModifier.Ignore,
   m_poison = HitData.DamageModifier.Normal,
   m_spirit = HitData.DamageModifier.Immune
  };
  var result = ValheimNpcCompanions.SettlerBodyRules.HumanDamage(input);
  if (result.m_nonPlayer != HitData.DamageModifier.Normal ||
      result.m_poison != HitData.DamageModifier.Normal ||
      result.m_spirit != HitData.DamageModifier.Immune ||
      input.m_nonPlayer != HitData.DamageModifier.Ignore)
   throw new System.Exception("Human combat baseline or source isolation is incorrect.");
 }
}
"@
foreach ($name in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $name) }
$bodyReferences = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    (Get-ChildItem -LiteralPath $ValheimManagedPath -Filter '*.dll').FullName + $modAssembly.Location |
    ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) }
)
$bodySources = [Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($bodyTestSource))
$bodyOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$bodyCompilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('NativeSettlerBodyTest', $bodySources, $bodyReferences, $bodyOptions)
$bodyStream = [IO.MemoryStream]::new()
try {
    $bodyResult = $bodyCompilation.Emit($bodyStream)
    if (!$bodyResult.Success) { throw ($bodyResult.Diagnostics -join [Environment]::NewLine) }
    $bodyStream.Position = 0
    $bodyAssembly = $managed.LoadFromStream($bodyStream)
    $bodyAssembly.GetType('NativeSettlerBodyTest').GetMethod('Run').Invoke($null,@())
} finally { $bodyStream.Dispose() }
$restorePatch = $modAssembly.GetType('ValheimNpcCompanions.RestoreSettlerFollow', $true)
Assert-Equal $true ($null -ne $restorePatch) 'native follow restoration patch is compiled'
$tameableType = $gameAssembly.GetType('Tameable', $true)
Assert-Equal $true ($null -ne $tameableType.GetMethod('UpdateSavedFollowTarget', $binding)) 'saved-follow patch matches installed native method'
Write-Output 'Passed: human combat baseline and native saved-follow restoration contract.'
# Canonical chest rules stay off schema2 settler JSON, while schema1 remains recoverable.
$configTestSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ConfigPersistenceNativeTests.cs'))
$configTestSources = [Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($configTestSource))
$configTestCompilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ConfigPersistenceNativeTests', $configTestSources, $bodyReferences, $bodyOptions)
$configTestStream = [IO.MemoryStream]::new()
try {
    $configTestResult = $configTestCompilation.Emit($configTestStream)
    if (!$configTestResult.Success) { throw ($configTestResult.Diagnostics -join [Environment]::NewLine) }
    $configTestStream.Position = 0
    $configTestAssembly = $managed.LoadFromStream($configTestStream)
    $configTestAssembly.GetType('ConfigPersistenceNativeTests').GetMethod('Run').Invoke($null,@())
} finally { $configTestStream.Dispose() }
Write-Output 'Passed: native JSON schema2 Id-only references, global settings, full transport payload, canonical hydration isolation and schema1 migration fallback.'
