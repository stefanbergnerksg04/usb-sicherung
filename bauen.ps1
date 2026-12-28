# Baut die EXE (mit dem in Windows eingebauten C#-Compiler) und die MSI (mit WiX 5).
#   .\bauen.ps1            EXE und MSI
#   .\bauen.ps1 -NurExe    nur die EXE
param([switch]$NurExe)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$aus = Join-Path $root 'ausgabe'
New-Item -ItemType Directory -Force $aus | Out-Null

# ---- EXE ----
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "C#-Compiler nicht gefunden: $csc" }
$quellen = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }
$exe = Join-Path $aus 'USB-Sicherung.exe'
& $csc /nologo /target:winexe /optimize+ /codepage:65001 /platform:anycpu `
    "/out:$exe" "/win32icon:$(Join-Path $root 'src\symbol.ico')" "/win32manifest:$(Join-Path $root 'src\app.manifest')" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll /r:System.Web.Extensions.dll `
    $quellen
if ($LASTEXITCODE -ne 0) { throw "EXE konnte nicht gebaut werden." }
Write-Host "EXE gebaut: $exe"
if ($NurExe) { return }

# ---- MSI ----
$wix = Get-Command wix -ErrorAction SilentlyContinue
if (-not $wix) {
    $kandidat = Join-Path $env:USERPROFILE '.dotnet\tools\wix.exe'
    if (Test-Path $kandidat) { $wix = $kandidat } else { throw "WiX nicht gefunden. Siehe ANLEITUNG.md, Abschnitt 'Bauen'." }
} else { $wix = $wix.Source }
$msi = Join-Path $aus 'USB-Sicherung.msi'
& $wix build (Join-Path $root 'installer\Produkt.wxs') -culture de-DE -ext WixToolset.UI.wixext `
    -d "ExeQuelle=$exe" -arch x64 -o $msi
if ($LASTEXITCODE -ne 0) { throw "MSI konnte nicht gebaut werden." }
Remove-Item (Join-Path $aus 'USB-Sicherung.wixpdb') -ErrorAction SilentlyContinue
Write-Host "MSI gebaut: $msi"
