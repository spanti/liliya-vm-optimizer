param(
    [string]$GameDir = "",
    [switch]$NoDeploy
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $gameRoot = Split-Path -Parent $PSScriptRoot
} else {
    $gameRoot = (Resolve-Path -LiteralPath $GameDir).Path
}

$dotnetDir = Join-Path $gameRoot "dotnet"
$coreDir = Join-Path $gameRoot "BepInEx\core"
$interopDir = Join-Path $gameRoot "BepInEx\interop"

if (-not (Test-Path $interopDir)) {
    throw "Game interop directory not found: $interopDir`nUsage: pwsh -NoProfile -ExecutionPolicy Bypass -File Build.ps1 -GameDir `"<path-to-NoviceSuccubusLillia>`" [-NoDeploy]"
}

$srcFile = Join-Path $PSScriptRoot "src\VramOptimizerPlugin.cs"
if (-not (Test-Path $srcFile)) {
    $srcFile = Join-Path $PSScriptRoot "VramOptimizerPlugin.cs"
}
if (-not (Test-Path $srcFile)) {
    throw "Source file not found: VramOptimizerPlugin.cs"
}

$distDir = Join-Path $PSScriptRoot "dist"
if (-not (Test-Path $distDir)) {
    New-Item -ItemType Directory -Path $distDir -Force | Out-Null
}
$distDll = Join-Path $distDir "VramOptimizer.dll"
$deployDll = Join-Path $gameRoot "BepInEx\plugins\VramOptimizer.dll"

$pwshDir = Split-Path (Get-Process -Id $PID).Path
Write-Host "Using Roslyn from: $pwshDir"
Write-Host "Using game directory: $gameRoot"
Add-Type -Path (Join-Path $pwshDir "Microsoft.CodeAnalysis.dll")
Add-Type -Path (Join-Path $pwshDir "Microsoft.CodeAnalysis.CSharp.dll")

# Reference ONLY the game's bundled .NET 6.0.7 runtime assemblies, BepInEx core, and interop assemblies.
$refNamesDotnet = @(
    "System.Private.CoreLib.dll",
    "System.Runtime.dll",
    "System.Collections.dll",
    "System.Linq.dll",
    "System.Runtime.InteropServices.dll",
    "netstandard.dll"
)

$refNamesCore = @(
    "BepInEx.Core.dll",
    "BepInEx.Unity.IL2CPP.dll",
    "0Harmony.dll",
    "Il2CppInterop.Runtime.dll",
    "Il2CppInterop.Common.dll"
)

$refNamesInterop = @(
    "Assembly-CSharp.dll",
    "Il2Cppmscorlib.dll",
    "UnityEngine.CoreModule.dll",
    "UnityEngine.IMGUIModule.dll",
    "UnityEngine.TextRenderingModule.dll",
    "UnityEngine.UI.dll",
    "UnityEngine.TerrainModule.dll",
    "UnityEngine.AssetBundleModule.dll",
    "UnityEngine.AudioModule.dll",
    "UnityEngine.AnimationModule.dll",
    "UnityEngine.PhysicsModule.dll",
    "BakeryRuntimeAssembly.dll",
    "MagicaClothV2.dll",
    "Unity.Postprocessing.Runtime.dll",
    "Unity.Addressables.dll",
    "Unity.ResourceManager.dll",
    "LeTai.Asset.TranslucentImage.dll",
    "Unity.TextMeshPro.dll"
)

$refPaths = New-Object System.Collections.Generic.List[string]
foreach ($n in $refNamesDotnet) {
    $p = Join-Path $dotnetDir $n
    if (Test-Path $p) { $refPaths.Add($p) } else { Write-Warning "Missing dotnet ref: $p" }
}
foreach ($n in $refNamesCore) {
    $p = Join-Path $coreDir $n
    if (-not (Test-Path $p)) { throw "Missing core ref: $p" }
    $refPaths.Add($p)
}
foreach ($n in $refNamesInterop) {
    $p = Join-Path $interopDir $n
    if (-not (Test-Path $p)) { throw "Missing interop ref: $p" }
    $refPaths.Add($p)
}

# Optional interop assemblies if present
foreach ($n in @("Il2CppSystem.dll", "Il2CppSystem.Core.dll", "UnityEngine.TextCoreFontEngineModule.dll", "UnityEngine.TextCoreTextEngineModule.dll")) {
    $p = Join-Path $interopDir $n
    if (Test-Path $p) { $refPaths.Add($p) }
}

$refs = New-Object System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]
foreach ($p in $refPaths) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($p))
}

$sourceText = [System.IO.File]::ReadAllText($srcFile, [System.Text.Encoding]::UTF8)
$parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp10
)
$syntaxTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sourceText, $parseOptions, $srcFile, [System.Text.Encoding]::UTF8)

$compOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary
).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)

$trees = New-Object 'System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]'
$trees.Add($syntaxTree)

$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    "VramOptimizer",
    $trees,
    $refs,
    $compOptions
)

$outStream = [System.IO.File]::Create($distDll)
try {
    $emitResult = $compilation.Emit($outStream)
} finally {
    $outStream.Dispose()
}

$errors = 0
$warnings = 0
foreach ($diag in $emitResult.Diagnostics) {
    if ($diag.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Error) {
        Write-Host "[ERROR] $($diag.ToString())" -ForegroundColor Red
        $errors++
    } elseif ($diag.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Warning) {
        Write-Host "[WARN]  $($diag.ToString())" -ForegroundColor Yellow
        $warnings++
    }
}

Write-Host "Compile finished: Errors=$errors, Warnings=$warnings, Success=$($emitResult.Success)"
if (-not $emitResult.Success) {
    exit 1
}

Write-Host "Built: $distDll ($((Get-Item $distDll).Length) bytes)"

if (-not $NoDeploy) {
    $pluginsDir = Split-Path -Parent $deployDll
    if (-not (Test-Path $pluginsDir)) {
        New-Item -ItemType Directory -Path $pluginsDir -Force | Out-Null
    }
    Copy-Item -Path $distDll -Destination $deployDll -Force
    Write-Host "Deployed to: $deployDll ($((Get-Item $deployDll).Length) bytes)"
}
