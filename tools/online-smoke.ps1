<#
.SYNOPSIS
  Two headless clients play one Epic private game: one hosts, one joins with its invite.
.DESCRIPTION
  Both copies sign in to Epic's Dev sandbox (a private lobby; every link goes through Epic's relay),
  the guest as a second Epic user (--eos-fresh-device). Needs a build with Epic's SDK: project runs
  need EOS_SDK_DIR set when building, and -Exe dist/windows/Majik.exe tests an export made with
  tools/export-windows.ps1 -Eos (two copies of the same export). Passes when both exit 0 and one won
  while the other lost. -DropAtTurn N makes the guest drop its link at that turn, so the game must
  resume. Run `dotnet build Majik.Client.sln` first. Never prints an id: the invite goes through a file.
#>
param([int]$Seed = 1, [int]$DropAtTurn = 0, [string]$HostDeck = 'Burn', [string]$GuestDeck = 'Prowess', [int]$TimeoutSeconds = 600,
      [string]$Exe = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$godot = Join-Path $root 'tools/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe'
if ($Exe) { $godot = (Resolve-Path $Exe).Path }
if (-not (Test-Path $godot)) { throw "Godot not found: run tools/get-godot.ps1" }
$out = Join-Path $root 'artifacts/online-smoke'
New-Item -ItemType Directory -Force $out | Out-Null
$hostLog = Join-Path $out 'host.log'; $guestLog = Join-Path $out 'guest.log'; $inviteFile = Join-Path $out 'invite.txt'
Remove-Item $hostLog, $guestLog, "$hostLog.err", "$guestLog.err", $inviteFile -ErrorAction SilentlyContinue

$project = if ($Exe) { @() } else { @('--path', (Join-Path $root 'game')) }
$common = @('--headless', '--audio-driver', 'Dummy') + $project + @('--', '--autoplay', '--online=private', "--seed=$Seed", '--timeout-s=180', "--invite-file=$inviteFile")
$hostArgs = $common + @('--host', "--deck=$HostDeck")

$h = Start-Process $godot -ArgumentList $hostArgs -NoNewWindow -PassThru -RedirectStandardOutput $hostLog -RedirectStandardError "$hostLog.err"
$deadline = (Get-Date).AddSeconds(90)
while (-not ((Test-Path $inviteFile) -and (Get-Item $inviteFile).Length -gt 0)) {
    if ($h.HasExited -or (Get-Date) -gt $deadline) { Get-Content $hostLog -ErrorAction SilentlyContinue | Select-String '\[autoplay\]|error|ERROR' | Select-Object -Last 10; throw 'The host never wrote its private invite.' }
    Start-Sleep -Milliseconds 250
}
$guestArgs = $common + @('--eos-fresh-device', "--deck=$GuestDeck")
if ($DropAtTurn -gt 0) { $guestArgs += "--drop-at-turn=$DropAtTurn" }
$g = Start-Process $godot -ArgumentList $guestArgs -NoNewWindow -PassThru -RedirectStandardOutput $guestLog -RedirectStandardError "$guestLog.err"

$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
while (-not ($h.HasExited -and $g.HasExited)) {
    if ((Get-Date) -gt $deadline) { $h, $g | Where-Object { -not $_.HasExited } | Stop-Process -Force; throw 'Timed out.' }
    Start-Sleep -Milliseconds 500
}
$h.WaitForExit(); $g.WaitForExit()

function Result($log) { (Select-String -Path $log -Pattern '\[autoplay\] game 1 over: (\w+)' | Select-Object -First 1).Matches.Groups[1].Value }
$hostResult = Result $hostLog; $guestResult = Result $guestLog
Write-Host "host:  exit $($h.ExitCode) $hostResult"
Write-Host "guest: exit $($g.ExitCode) $guestResult"
Select-String -Path $guestLog -Pattern 'dropping the link' | ForEach-Object { Write-Host "guest: $($_.Line.Trim())" }
$ok = $h.ExitCode -eq 0 -and $g.ExitCode -eq 0 -and (@($hostResult, $guestResult) | Sort-Object) -join ',' -eq 'Lost,Won'
if ($ok) { Write-Host 'PASS'; exit 0 }
Write-Host 'FAIL (logs in artifacts/online-smoke)'
Get-Content $hostLog | Select-String '\[autoplay\]|error|ERROR' | Select-Object -Last 8
Get-Content $guestLog | Select-String '\[autoplay\]|error|ERROR' | Select-Object -Last 8
exit 1
