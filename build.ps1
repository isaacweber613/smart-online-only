$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$distDir = Join-Path $root 'dist'
New-Item -ItemType Directory -Path $distDir -Force | Out-Null

# 1. Generate icon assets
& (Join-Path $root 'scripts\make-icon.ps1')

# 2. Find .NET Framework 4.x csc.exe
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
  throw "Could not find csc.exe at $csc"
}

$outExe = Join-Path $distDir 'SmartOnlineOnly.exe'
$icoPath = Join-Path $root 'assets\app.ico'
$manifestPath = Join-Path $root 'src\app.manifest'
$sources = Get-ChildItem (Join-Path $root 'src') -Filter '*.cs' | Select-Object -ExpandProperty FullName

$args = @(
  '/nologo',
  '/target:winexe',
  '/platform:anycpu',
  '/optimize+',
  '/warn:4',
  "/out:$outExe",
  "/win32icon:$icoPath",
  "/win32manifest:$manifestPath",
  '/r:System.dll',
  '/r:System.Core.dll',
  '/r:System.Drawing.dll',
  '/r:System.Windows.Forms.dll'
) + $sources

& $csc @args
if ($LASTEXITCODE -ne 0) {
  throw "Compilation failed with exit code $LASTEXITCODE"
}

$hash = (Get-FileHash -Algorithm SHA256 -Path $outExe).Hash
$sizeKB = [math]::Round((Get-Item $outExe).Length / 1KB, 1)
"$hash  SmartOnlineOnly.exe" | Set-Content -Path (Join-Path $distDir 'SHA256SUMS.txt') -Encoding ASCII
Copy-Item $outExe (Join-Path $root 'docs\SmartOnlineOnly.exe') -Force
Write-Output "Built $outExe ($sizeKB KB)"
Write-Output "SHA256: $hash"
