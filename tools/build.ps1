# 用 csc.exe 直接编译（不依赖 .NET SDK），产物是单个 net48 exe。
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File tools\build.ps1 [-OutDir dist]

param(
    [string]$OutDir = "dist",
    [switch]$Debug
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
if (-not $root) { $root = (Get-Location).Path }
$src = Join-Path $root "src\ScaleSimulator"
$csc = "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe"
if (-not (Test-Path $csc)) { $csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" }
if (-not (Test-Path $csc)) { throw "no csc.exe found" }

$refDir = "C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if (-not (Test-Path $refDir)) { throw "net48 reference assemblies not found: $refDir" }

$refs = @(
    "mscorlib.dll",
    "System.dll",
    "System.Core.dll",
    "System.Drawing.dll",
    "System.Windows.Forms.dll",
    "System.Xml.dll",
    "System.Xml.Linq.dll",
    "System.Runtime.Serialization.dll"
)

$sources = Get-ChildItem -Path $src -Recurse -Filter *.cs |
    Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
    Sort-Object FullName |
    Select-Object -ExpandProperty FullName
if (-not $sources -or $sources.Count -eq 0) { throw "no .cs files under $src" }

$out = Join-Path $root $OutDir
if (-not (Test-Path $out)) { New-Item -ItemType Directory -Path $out | Out-Null }
$exe = Join-Path $out "ScaleSimulator.exe"
if (Test-Path $exe) { Remove-Item $exe -Force }

$cscArgs = New-Object System.Collections.Generic.List[string]
$cscArgs.Add("/nostdlib+")
$cscArgs.Add("/target:winexe")
$cscArgs.Add("/platform:anycpu")
$cscArgs.Add("/langversion:latest")
$cscArgs.Add("/deterministic")
if ($Debug) {
    $cscArgs.Add("/optimize-")
    $cscArgs.Add("/debug:full")
} else {
    $cscArgs.Add("/optimize+")
    $cscArgs.Add("/debug-")
}
$cscArgs.Add("/out:`"$exe`"")
$cscArgs.Add("/win32icon:`"$(Join-Path $src 'app.ico')`"")
$cscArgs.Add("/win32manifest:`"$(Join-Path $src 'app.manifest')`"")
foreach ($r in $refs) { $cscArgs.Add("/r:`"$(Join-Path $refDir $r)`"") }
foreach ($s in $sources) { $cscArgs.Add("`"$s`"") }

$rsp = Join-Path $env:TEMP "scalesim-csc.rsp"
$cscArgs | Set-Content -Path $rsp -Encoding UTF8

Write-Host "csc  : $csc"
Write-Host "files: $($sources.Count)"
$sw = [System.Diagnostics.Stopwatch]::StartNew()
& $csc /noconfig "@$rsp"
$code = $LASTEXITCODE
$sw.Stop()

if ($code -ne 0) { throw "csc failed with exit code $code" }

Remove-Item (Join-Path $out "ScaleSimulator.exe.config") -Force -ErrorAction SilentlyContinue
Get-ChildItem $out | ForEach-Object { "{0,-24} {1,8:N0} bytes" -f $_.Name, $_.Length }
Write-Host ("ok in {0:N1}s" -f $sw.Elapsed.TotalSeconds)
