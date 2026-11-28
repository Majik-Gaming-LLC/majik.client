<#
.SYNOPSIS
  Export the Windows desktop build of the Majik client to dist/windows/Majik.exe.

.DESCRIPTION
  Needs the Godot 4.7.2 .NET export templates. With the portable Godot in tools/godot
  (self-contained, "_sc_" marker) they belong in
    tools/godot/Godot_v4.7.2-stable_mono_win64/editor_data/export_templates/4.7.2.stable.mono/
  (windows_release_x86_64.exe, windows_debug_x86_64.exe and friends from
  Godot_v4.7.2-stable_mono_export_templates.tpz). This script never downloads them.
#>
param([switch]$Debug)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$godot = Join-Path $root 'tools/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe'
if (-not (Test-Path $godot)) { throw "Godot not found at $godot. Run tools/get-godot.ps1 first." }
$templates = Join-Path (Split-Path -Parent $godot) 'editor_data/export_templates/4.7.2.stable.mono'
if (-not (Test-Path (Join-Path $templates 'windows_release_x86_64.exe'))) {
    Write-Warning "Export templates missing: expected $templates (from Godot_v4.7.2-stable_mono_export_templates.tpz)."
}
dotnet build (Join-Path $root 'Majik.Client.sln') -c Release
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
New-Item -ItemType Directory -Force (Join-Path $root 'dist/windows') | Out-Null
$mode = if ($Debug) { '--export-debug' } else { '--export-release' }
& $godot --headless --path (Join-Path $root 'game') $mode 'Windows Desktop' (Join-Path $root 'dist/windows/Majik.exe')
exit $LASTEXITCODE
