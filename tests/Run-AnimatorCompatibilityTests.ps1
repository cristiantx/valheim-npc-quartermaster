#Requires -Version 7.2
[CmdletBinding()]
param(
    [string]$ValheimPath = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim',
    [string]$ControllerSnapshot = (Join-Path $PSScriptRoot 'PlayerAnimatorParameters.json'),
    [switch]$ValidateNativeSignatures
)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
if ($ValidateNativeSignatures) {
Add-Type -Path (Join-Path $projectRoot 'test-profile/BepInEx/core/Mono.Cecil.dll')
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $ValheimPath 'valheim_Data/Managed/assembly_valheim.dll'))
try {
    $sync = $assembly.MainModule.Types | Where-Object Name -EQ ZSyncAnimation
    $expected = @{
        SetBool = @('System.Int32', 'System.Boolean')
        SetFloat = @('System.Int32', 'System.Single')
        SetInt = @('System.Int32', 'System.Int32')
        SetTrigger = @('System.String')
        RPC_SetTrigger = @('System.Int64', 'System.String')
    }
    foreach ($name in $expected.Keys) {
        $signature = $expected[$name] -join ','
        $method = @($sync.Methods | Where-Object {
            $_.Name -eq $name -and (($_.Parameters | ForEach-Object { $_.ParameterType.FullName }) -join ',') -eq $signature
        })
        if ($method.Count -ne 1) { throw "Native patch target missing: $name($signature)" }
        $argument = if ($name -in 'SetBool', 'SetFloat', 'SetInt') { 'hash' } else { 'name' }
        if ($argument -notin $method[0].Parameters.Name) { throw "Native Harmony argument changed: $name.$argument" }
        if ($name -in 'SetBool', 'SetFloat', 'SetInt') {
            $overload = $sync.Methods | Where-Object { $_.Name -eq $name -and $_.Parameters[0].ParameterType.FullName -eq 'System.String' }
            $delegation = $overload.Body.Instructions | Where-Object {
                $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq $name -and
                $_.Operand.Parameters[0].ParameterType.FullName -eq 'System.Int32'
            }
            if (!$delegation) { throw "Native string overload no longer delegates to guarded hash overload: $name" }
        }
    }
} finally { $assembly.Dispose() }
Write-Host 'Native ZSyncAnimation patch signatures and string-overload delegation verified against installed game assembly.'
}
$controller = Get-Content -LiteralPath $ControllerSnapshot -Raw | ConvertFrom-Json -Depth 100
if ($controller -isnot [array] -and $controller.m_TOS) {
    # Optional full local snapshot; the committed fixture stores only parameter facts.
    $labels = @{}
    foreach ($pair in $controller.m_TOS) { $labels[[string]$pair[0]] = $pair[1] }
    $parameters = @($controller.m_Controller.m_Values.data.m_ValueArray | ForEach-Object {
        [pscustomobject]@{ Name = $labels[[string]$_.m_ID]; Type = $_.m_Type }
    })
} else { $parameters = @($controller) }
if ($parameters.Count -lt 20) { throw 'Controller snapshot has no usable parameter table.' }
[string[]]$names = @($parameters | ForEach-Object { $_.Name })
[int[]]$types = @($parameters | ForEach-Object { $_.Type })
Add-Type -Path @(
    (Join-Path $projectRoot 'src/SettlerAnimatorCompatibility.cs'),
    (Join-Path $PSScriptRoot 'SettlerAnimatorCompatibilityHarness.cs')
)
[ValheimNpcCompanions.Tests.SettlerAnimatorCompatibilityHarness]::Run($names, $types)
