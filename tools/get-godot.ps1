<#
.SYNOPSIS
  Puts the pinned Godot (4.7.2-stable, .NET edition, portable) under tools/godot/.

.DESCRIPTION
  tools/godot/ is gitignored. Nothing is installed system-wide.
  -From <dir>   link an existing unzipped Godot_v4.7.2-stable_mono_win64 folder instead of
                downloading (a directory junction, so nothing is copied).
  Without -From the official zip is downloaded from the Godot GitHub release and unzipped.
  An empty "_sc_" file next to the executable keeps editor data self-contained.
#>
param(
    [string]$From
)
$ErrorActionPreference = 'Stop'
$version = '4.7.2-stable'
$name = "Godot_v${version}_mono_win64"
$root = Join-Path $PSScriptRoot 'godot'
$target = Join-Path $root $name
$exe = Join-Path $target "${name}_console.exe"

if (Test-Path $exe) {
    Write-Host "Godot already present: $exe"
    exit 0
}
New-Item -ItemType Directory -Force $root | Out-Null

if ($From) {
    $source = (Resolve-Path $From).Path
    if (-not (Test-Path (Join-Path $source "${name}_console.exe"))) {
        throw "No ${name}_console.exe in $source"
    }
    if (Test-Path $target) { Remove-Item $target -Force -Recurse }
    New-Item -ItemType Junction -Path $target -Target $source | Out-Null
    Write-Host "Linked $target -> $source"
    exit 0
}

$url = "https://github.com/godotengine/godot/releases/download/$version/$name.zip"
$zip = Join-Path $root "$name.zip"
Write-Host "Downloading $url"
Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
Expand-Archive -Path $zip -DestinationPath $root -Force
Remove-Item $zip
New-Item -ItemType File -Force (Join-Path $target '_sc_') | Out-Null
Write-Host "Godot ready: $exe"
