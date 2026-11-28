<#
.SYNOPSIS
  Build the client and run the Godot project with the pinned portable Godot.
.EXAMPLE
  tools/run.ps1                                   # windowed, main menu
  tools/run.ps1 -Headless -- --autoplay --seed=1  # smoke path, exits 0 on success
  tools/run.ps1 -- --autoplay --shots=docs/screenshots
.NOTES
  Arguments after -- go to the game (OS.GetCmdlineUserArgs). -NoBuild skips dotnet build.
#>
param(
    [switch]$Headless,
    [switch]$NoBuild,
    [Parameter(ValueFromRemainingArguments = $true)][string[]]$GameArgs
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$godot = Join-Path $PSScriptRoot 'godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe'
if (-not (Test-Path $godot)) { throw "Godot not found; run tools/get-godot.ps1 first." }
if (-not $NoBuild) {
    dotnet build (Join-Path $repo 'Majik.Client.sln') --source https://api.nuget.org/v3/index.json
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
$argsList = @('--path', (Join-Path $repo 'game'))
if ($Headless) { $argsList = @('--headless') + $argsList }
$userArgs = @($GameArgs | Where-Object { $_ -ne '--' })
if ($userArgs.Count -gt 0) { $argsList += @('--') + $userArgs }
& $godot @argsList
exit $LASTEXITCODE
