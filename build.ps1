# Build standalone SudanAutoFill (net6.0 library for MelonLoader 0.7.x + Il2CppInterop)
# Usage: powershell -File variants\standalone\build.ps1
$ErrorActionPreference = 'Stop'

$root = '<repo-dir>'
$game = "<SULTANS_GAME_DIR>"
$dotnet = 'C:\Program Files\dotnet\dotnet.exe'
$csc = "$root\.tools\compiler\tasks\netcore\bincore\csc.dll"
$net6 = 'C:\Program Files\dotnet\shared\Microsoft.NETCore.App\6.0.31'
$melon = "$game\MelonLoader\net6"
$asm = "$game\MelonLoader\Il2CppAssemblies"
$src = "$root\variants\standalone\src\SudanAutoFill"
$outDir = "$root\variants\standalone\dist\SudanAutoFill"

if (-not (Test-Path $csc)) { throw "csc not found: $csc" }
if (-not (Test-Path $net6)) { throw ".NET 6 runtime not found: $net6" }

function Get-ManagedRefs($dir, $filter) {
    $out = @()
    foreach ($f in Get-ChildItem $dir -Filter $filter -File) {
        try {
            [void][System.Reflection.AssemblyName]::GetAssemblyName($f.FullName)
            $out += $f.FullName
        } catch { }
    }
    return , $out
}

$refs = @()
$refs += Get-ManagedRefs $net6 '*.dll'
$refs += Get-ManagedRefs $melon '*.dll'
$refs += @(
    "$asm\Il2CppCommon.dll", "$asm\Il2CppBase.dll",
    "$asm\Il2Cppmscorlib.dll", "$asm\Il2CppSystem.dll", "$asm\Il2CppSystem.Core.dll",
    "$asm\Il2CppDataNode.Core.dll", "$asm\Il2CppPromise.dll",
    "$asm\UnityEngine.CoreModule.dll", "$asm\UnityEngine.UI.dll", "$asm\Unity.TextMeshPro.dll",
    "$asm\UnityEngine.IMGUIModule.dll", "$asm\UnityEngine.UIModule.dll",
    "$asm\UnityEngine.ImageConversionModule.dll", "$asm\UnityEngine.InputLegacyModule.dll",
    "$asm\Unity.InputSystem.dll", "$asm\Il2CppMultiLanguageTranslate.dll"
)

New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$sources = @(Get-ChildItem $src -Recurse -Filter '*.cs' | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) { throw "no sources found: $src" }

$argsList = @(
    '-nologo', '-target:library', "-out:$outDir\SudanAutoFill.dll",
    '-langversion:latest', '-nullable:enable', '-optimize+', '-deterministic',
    '-nostdlib+', '-codepage:65001', '-utf8output'
)
foreach ($r in $refs) { $argsList += "-r:$r" }
$argsList += "-r:CoreAsm=$asm\Il2CppCore.dll", "-r:GameAsm=$asm\Il2CppGame.dll"
$argsList += $sources

$cscLog = Join-Path $outDir 'csc.log'
& $dotnet exec $csc @argsList *>&1 | Tee-Object -FilePath $cscLog | Out-Null
if ($LASTEXITCODE -ne 0) {
    Get-Content $cscLog | Where-Object { $_ -match 'error CS' } | Select-Object -First 40
    throw "compile failed (exit $LASTEXITCODE)"
}

Copy-Item "$root\variants\standalone\sudan-code-mod.json" $outDir -Force
Write-Host "Build OK: $outDir\SudanAutoFill.dll"
Get-ChildItem $outDir | Select-Object Name, Length | Format-Table -AutoSize