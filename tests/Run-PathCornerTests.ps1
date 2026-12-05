#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Add-Type -Path @((Join-Path $PSScriptRoot 'PathCornerHarness.cs'), (Join-Path $root 'src/SettlerPathCorners.cs'), (Join-Path $root 'src/SettlerPathRules.cs'))
Add-Type -Path (Join-Path $root 'test-profile/BepInEx/core/Mono.Cecil.dll')
$native = [Mono.Cecil.AssemblyDefinition]::ReadAssembly('C:/Program Files (x86)/Steam/steamapps/common/Valheim/valheim_Data/Managed/assembly_valheim.dll')
try {
    $move = ($native.MainModule.Types | Where-Object Name -EQ BaseAI).Methods | Where-Object Name -EQ MoveTo
    $map = @{}
    [Reflection.Emit.OpCodes].GetFields([Reflection.BindingFlags]'Public,Static') | ForEach-Object { $op = $_.GetValue($null); $map[[int]$op.Value] = $op }
    $source = [Collections.Generic.List[HarmonyLib.CodeInstruction]]::new()
    foreach ($instruction in $move.Body.Instructions) {
        $operand = $instruction.Operand
        if ($operand -is [Mono.Cecil.MethodReference] -and $operand.DeclaringType.Name -eq 'Utils' -and $operand.Name -eq 'DistanceXZ') {
            $operand = [Utils].GetMethod('DistanceXZ')
        }
        $source.Add([HarmonyLib.CodeInstruction]::new($map[[int]$instruction.OpCode.Value], $operand))
    }
    $type = [ValheimNpcCompanions.Plugin].Assembly.GetType('ValheimNpcCompanions.SettlerPathCorners', $true)
    $binding = [Reflection.BindingFlags]'Static,NonPublic'
    $transpile = $type.GetMethod('Transpiler', $binding)
    $patched = @($transpile.Invoke($null, [object[]]@(,$source)))
    if ($patched.Count -ne $source.Count + 2) { throw 'Actual installed MoveTo did not receive exactly one threshold hook.' }
    $hooks = @($patched | Where-Object { $_.operand -is [Reflection.MethodInfo] -and $_.operand.Name -eq 'Tolerance' })
    if ($hooks.Count -ne 1) { throw 'Expected exactly one corner threshold hook.' }
    $index = [Array]::IndexOf($patched, $hooks[0])
    if ($patched[$index-1].opcode -ne [Reflection.Emit.OpCodes]::Ldarg_0 -or $patched[$index-2].opcode -ne [Reflection.Emit.OpCodes]::Ldloc_0 -or
        $patched[$index-3].operand.Name -ne 'DistanceXZ' -or $patched[$index+1].opcode.FlowControl -ne [Reflection.Emit.FlowControl]::Cond_Branch) { throw 'Hook altered the wrong native comparison.' }
    $retained = @($patched | Where-Object { $_ -ne $hooks[0] -and $_ -ne $patched[$index-1] })
    for ($i=0; $i -lt $source.Count; $i++) { if (-not [object]::ReferenceEquals($retained[$i], $source[$i])) { throw 'Native instructions were unexpectedly replaced.' } }
    $settler = [BaseAI]::new(); $settler.Settler = $true
    $other = [BaseAI]::new()
    $tolerance = $type.GetMethod('Tolerance', $binding)
    if ($tolerance.Invoke($null, @([single]0.5, $settler)) -ne [single]0.12 -or $tolerance.Invoke($null, @([single]0.5, $other)) -ne [single]0.5) { throw 'Settler-only threshold guard failed.' }
    $settler.transform.position = [UnityEngine.Vector3]::new(-80.33, 36.78, 769.54)
    $settler.m_path.Add([UnityEngine.Vector3]::new(-80.55, 37.02, 769.64))
    $settler.m_path.Add([UnityEngine.Vector3]::new(-81.3, 37.02, 770.4))
    if ($tolerance.Invoke($null, @([single]0.5, $settler)) -ne [single]0.12) { throw 'A moving settler widened its threshold.' }
    $settler.Worker.WorkRouteStalled = $true
    if ($tolerance.Invoke($null, @([single]0.5, $settler)) -ne [single]0.30) { throw 'The logged intermediate corner could not be recovered.' }
    $settler.m_path.RemoveAt(1)
    if ($tolerance.Invoke($null, @([single]0.5, $settler)) -ne [single]0.12) { throw 'A final corner widened during recovery.' }
    $missing = [Collections.Generic.List[HarmonyLib.CodeInstruction]]::new()
    $unchanged = @($transpile.Invoke($null, [object[]]@(,$missing)))
    if ($unchanged.Count -ne 0 -or [ValheimNpcCompanions.Plugin]::Log.Warnings -ne 1) { throw 'Changed native layout did not fall back safely.' }
    'Passed: actual installed MoveTo IL gets one corner-only hook; original instructions, arrival logic and non-settlers preserved; incompatible layout falls back.'
} finally { $native.Dispose() }
