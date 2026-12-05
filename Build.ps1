#Requires -Version 7.2
[CmdletBinding()]
param(
    [string]$ValheimPath = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim',
    [string]$ProfilePath = "$env:APPDATA\Thunderstore Mod Manager\DataFolder\Valheim\profiles\Default"
)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $ValheimPath 'valheim_Data/Managed'
$core = Join-Path $ProfilePath 'BepInEx/core'
$jotunn = Join-Path $ProfilePath 'BepInEx/plugins/ValheimModding-Jotunn/Jotunn.dll'
foreach ($required in @("$managed/assembly_valheim.dll", "$managed/mscorlib.dll", "$core/BepInEx.dll", $jotunn)) {
    if (!(Test-Path -LiteralPath $required)) { throw "Missing dependency: $required. Supply -ValheimPath and -ProfilePath for your installation." }
}
foreach ($compiler in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    $compilerPath = Join-Path $PSHOME $compiler
    if (!(Test-Path -LiteralPath $compilerPath)) { throw "PowerShell's bundled C# compiler is missing. Use the .csproj with the .NET SDK instead." }
    Add-Type -Path $compilerPath
}

# Compile against Valheim's Mono framework, never the PowerShell/.NET host framework.
$referencePaths = @((Get-ChildItem -LiteralPath $managed -Filter '*.dll').FullName) +
    @("$core/BepInEx.dll", "$core/0Harmony.dll", $jotunn)
$references = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    $referencePaths | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) }
)
$sources = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
    Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -Recurse | ForEach-Object {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_.FullName))
    }
)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary
).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ValheimNpcCompanions', $sources, $references, $options)
$iconResourcePath = Join-Path $PSScriptRoot 'assets/bell-icon.png'
if (!(Test-Path -LiteralPath $iconResourcePath)) { throw 'Missing bell icon asset.' }
$iconProvider = [Func[IO.Stream]]({ [IO.File]::OpenRead($iconResourcePath) }.GetNewClosure())
$resources = [Microsoft.CodeAnalysis.ResourceDescription[]]@(
    [Microsoft.CodeAnalysis.ResourceDescription]::new('ValheimNpcCompanions.BellIcon.png', $iconProvider, $true)
)
$destination = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$dllPath = Join-Path $destination 'ValheimNpcCompanions.dll'
$temporaryPath = "$dllPath.tmp"
$stream = [IO.File]::Open($temporaryPath, [IO.FileMode]::Create)
try { $result = $compilation.Emit($stream, $null, $null, $null, $resources) }
finally { $stream.Dispose() }
$result.Diagnostics | ForEach-Object { $_.ToString() } | Select-Object -Unique | ForEach-Object { Write-Host $_ }
if (!$result.Success) {
    Remove-Item -LiteralPath $temporaryPath
    throw 'Compilation failed. The previously built DLL, if any, was preserved.'
}
Move-Item -LiteralPath $temporaryPath -Destination $dllPath -Force
Write-Host "Build succeeded: $dllPath"
Write-Host 'This script does not install the mod or launch Valheim.'
