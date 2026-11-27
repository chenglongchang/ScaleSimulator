# 编译并运行自检程序（Core 层 + 串口回环）。
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File tools\build-selftest.ps1

param([switch]$Run)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$src = Join-Path $root "src\ScaleSimulator"
$test = Join-Path $root "tools\selftest"
$csc = "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe"
if (-not (Test-Path $csc)) { $csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" }

$refDir = "C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
$refs = @("mscorlib.dll", "System.dll", "System.Core.dll", "System.Xml.dll", "System.Xml.Linq.dll", "System.Runtime.Serialization.dll")

$sources = @()
$sources += Get-ChildItem -Path (Join-Path $src "Core") -Filter *.cs | Select-Object -ExpandProperty FullName
$sources += Join-Path $test "SelfTest.cs"
$sources = $sources | Where-Object { $_ -notmatch '\\(bin|obj)\\' } | Sort-Object

$out = Join-Path $root ".runtime\selftest"
if (-not (Test-Path $out)) { New-Item -ItemType Directory -Path $out | Out-Null }
$exe = Join-Path $out "selftest.exe"
if (Test-Path $exe) { Remove-Item $exe -Force }

$cscArgs = New-Object System.Collections.Generic.List[string]
$cscArgs.Add("/nostdlib+")
$cscArgs.Add("/target:exe")
$cscArgs.Add("/platform:anycpu")
$cscArgs.Add("/langversion:latest")
$cscArgs.Add("/optimize+")
$cscArgs.Add("/debug-")
$cscArgs.Add("/out:`"$exe`"")
foreach ($r in $refs) { $cscArgs.Add("/r:`"$(Join-Path $refDir $r)`"") }
foreach ($s in $sources) { $cscArgs.Add("`"$s`"") }

$rsp = Join-Path $env:TEMP "scalesim-selftest.rsp"
$cscArgs | Set-Content -Path $rsp -Encoding UTF8

& $csc /noconfig "@$rsp"
if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }

Write-Host "built: $exe"
if ($Run) {
    & $exe
    exit $LASTEXITCODE
}
