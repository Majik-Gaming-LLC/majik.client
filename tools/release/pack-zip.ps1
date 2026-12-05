<#
.SYNOPSIS
  Pack dist/windows into a release zip laid out exactly like the alpha zips, then check it.

.DESCRIPTION
  Layout: README.txt, LICENSE, NOTICE, Majik.exe, Majik.pck and the data_Majik.Client.Game_windows_x86_64
  folder, all at the zip's top level, nothing else (no card images, no logs).
  When dist/windows holds EOSSDK-Win64-Shipping.dll (a build made with export-windows.ps1 -Eos) the zip
  also gets that DLL, EPIC-TERMS.txt and PRIVACY.txt (from release/), and the SDK's ThirdPartyNotices
  folder as ThirdPartyNotices/EOS/ (from $env:EOS_SDK_DIR/ThirdPartyNotices). The finished zip is run
  through Test-ReleaseZip.ps1, the same check publish-release.ps1 makes. Never publishes.

.EXAMPLE
  tools/release/pack-zip.ps1 -Version 0.3.0-alpha.1
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$OutDir
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$dist = Join-Path $root 'dist/windows'
if (-not $OutDir) { $OutDir = Join-Path $root 'dist' }
New-Item -ItemType Directory -Force $OutDir | Out-Null
$zip = Join-Path (Resolve-Path $OutDir) "Majik-$Version-windows-x64.zip"
$dll = 'EOSSDK-Win64-Shipping.dll'
$epic = Test-Path (Join-Path $dist $dll)

$stage = Join-Path ([System.IO.Path]::GetTempPath()) ("majik-pack-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $stage | Out-Null
try {
    foreach ($f in 'README.txt', 'LICENSE', 'NOTICE', 'Majik.exe', 'Majik.pck') {
        $src = Join-Path $dist $f
        if (-not (Test-Path $src)) { throw "$src is missing: run tools/export-windows.ps1 first." }
        Copy-Item $src $stage
    }
    $data = Join-Path $dist 'data_Majik.Client.Game_windows_x86_64'
    if (-not (Test-Path $data)) { throw "$data is missing: run tools/export-windows.ps1 first." }
    Copy-Item $data $stage -Recurse

    if ($epic) {
        if (-not $env:EOS_SDK_DIR) { throw "dist/windows has ${dll}: set EOS_SDK_DIR so the SDK's ThirdPartyNotices can be packed." }
        $notices = Join-Path $env:EOS_SDK_DIR 'ThirdPartyNotices'
        if (-not (Test-Path $notices)) { throw "No ThirdPartyNotices folder under EOS_SDK_DIR." }
        Copy-Item (Join-Path $dist $dll) $stage
        foreach ($f in 'EPIC-TERMS.txt', 'PRIVACY.txt') { Copy-Item (Join-Path $root "release/$f") $stage }
        $dest = Join-Path $stage 'ThirdPartyNotices/EOS'
        New-Item -ItemType Directory -Force $dest | Out-Null
        Copy-Item (Join-Path $notices '*') $dest -Recurse
    }

    if (Test-Path $zip) { Remove-Item $zip }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
} finally { Remove-Item -Recurse -Force $stage }

& (Join-Path $PSScriptRoot 'Test-ReleaseZip.ps1') -Zip $zip
$zip
