# Compila dist\WatermarkRemover.exe con el compilador C# incluido en Windows (.NET Framework 4.x).
# No requiere instalar nada. Uso:  powershell -ExecutionPolicy Bypass -File build.ps1 [-Test]
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'No se encontró csc.exe de .NET Framework 4' }
$root = $PSScriptRoot
New-Item -ItemType Directory -Force (Join-Path $root 'dist') | Out-Null
$refs = '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll'
& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$root\dist\WatermarkRemover.exe" "/win32manifest:$root\src\app.manifest" @refs "$root\src\*.cs"
if ($LASTEXITCODE -ne 0) { exit 1 }
Write-Host 'Listo: dist\WatermarkRemover.exe'

if ($Test) {
    $tmp = Join-Path ([IO.Path]::GetTempPath()) 'watermark-selftest'
    New-Item -ItemType Directory -Force $tmp | Out-Null
    & $csc /nologo /codepage:65001 "/out:$tmp\SelfTest.exe" /r:System.Drawing.dll /r:System.Core.dll "$root\tests\SelfTest.cs" "$root\src\ImageCleaner.cs"
    if ($LASTEXITCODE -ne 0) { exit 1 }
    & "$tmp\SelfTest.exe" "$tmp\images"
    exit $LASTEXITCODE
}
