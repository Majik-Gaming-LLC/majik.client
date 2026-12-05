<#
.SYNOPSIS
  Export the Windows desktop build of the Majik client to dist/windows/Majik.exe.

.DESCRIPTION
  Needs the Godot 4.7.2 .NET export templates. With the portable Godot in tools/godot
  (self-contained, "_sc_" marker) they belong in
    tools/godot/Godot_v4.7.2-stable_mono_win64/editor_data/export_templates/4.7.2.stable.mono/
  (windows_release_x86_64.exe, windows_debug_x86_64.exe and friends from
  Godot_v4.7.2-stable_mono_export_templates.tpz). This script never downloads them.

  -Eos makes a release build with online lobbies through Epic: it requires EOS_SDK_DIR (the folder
  holding SDK/Source and SDK/Bin) and EOS_CREDENTIALS (the path of the RELEASE credentials file),
  builds with them, and copies EOSSDK-Win64-Shipping.dll next to Majik.exe. This is the one place a
  release gets the Epic DLL. Without -Eos the DLL is removed from dist/windows so a stale one is
  never packed. Package with tools/release/pack-zip.ps1. The build reads the credentials from the
  file; this script never prints them.
#>
param([switch]$Debug, [switch]$Eos)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ($Eos) {
    if (-not $env:EOS_SDK_DIR -or -not (Test-Path (Join-Path $env:EOS_SDK_DIR 'SDK/Bin/EOSSDK-Win64-Shipping.dll'))) {
        throw '-Eos needs EOS_SDK_DIR set to the Epic SDK folder (holding SDK/Bin/EOSSDK-Win64-Shipping.dll).'
    }
    if (-not $env:EOS_CREDENTIALS -or -not (Test-Path $env:EOS_CREDENTIALS)) {
        throw '-Eos needs EOS_CREDENTIALS set to the path of the release credentials file (it must exist).'
    }
}
$godot = Join-Path $root 'tools/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe'
if (-not (Test-Path $godot)) { throw "Godot not found at $godot. Run tools/get-godot.ps1 first." }
$templates = Join-Path (Split-Path -Parent $godot) 'editor_data/export_templates/4.7.2.stable.mono'
if (-not (Test-Path (Join-Path $templates 'windows_release_x86_64.exe'))) {
    Write-Warning "Export templates missing: expected $templates (from Godot_v4.7.2-stable_mono_export_templates.tpz)."
}
dotnet build (Join-Path $root 'Majik.Client.sln') -c Release
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
# Godot's .NET export looks for game/<assembly_name>.sln and, without it, exports no assemblies
# (the build then crashes at start). Generate it here; it is gitignored.
$gameSln = Join-Path $root 'game/Majik.Client.Game.sln'
if (-not (Test-Path $gameSln)) {
    dotnet new sln --name Majik.Client.Game --output (Join-Path $root 'game') --format sln | Out-Null
    dotnet sln $gameSln add (Join-Path $root 'game/Majik.Client.Game.csproj') | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'could not create game/Majik.Client.Game.sln' }
}
New-Item -ItemType Directory -Force (Join-Path $root 'dist/windows') | Out-Null
$mode = if ($Debug) { '--export-debug' } else { '--export-release' }
& $godot --headless --path (Join-Path $root 'game') $mode 'Windows Desktop' (Join-Path $root 'dist/windows/Majik.exe')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
# Godot reports success even when the .NET build step failed; without the assemblies the
# build crashes at start. A first export on a machine can fail that way while the runtime
# packs restore; running it again works.
if (-not (Test-Path (Join-Path $root 'dist/windows/data_Majik.Client.Game_windows_x86_64'))) {
    throw 'Export has no .NET assemblies (data_Majik.Client.Game_windows_x86_64 missing): run the export again.'
}

# What a player needs beside the program: how to run it and play a friend, and the licence.
foreach ($f in 'tools/release/README.txt', 'LICENSE', 'NOTICE') { Copy-Item (Join-Path $root $f) (Join-Path $root 'dist/windows') -Force }

# Epic's native library: only in a build made with -Eos, and then beside Majik.exe.
$eosDll = Join-Path $root 'dist/windows/EOSSDK-Win64-Shipping.dll'
if ($Eos) {
    Copy-Item (Join-Path $env:EOS_SDK_DIR 'SDK/Bin/EOSSDK-Win64-Shipping.dll') $eosDll -Force
    "Epic build: EOSSDK-Win64-Shipping.dll copied beside Majik.exe (credentials from EOS_CREDENTIALS, not printed)."
} elseif (Test-Path $eosDll) { Remove-Item $eosDll -Force }
