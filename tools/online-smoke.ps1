<#
.SYNOPSIS
  Two headless clients play one online game over loopback: one hosts, one joins.
.DESCRIPTION
  Passes when both exit 0 and one won while the other lost. -DropAtTurn N makes the guest drop
  its link at that turn, so the game must resume. Run `dotnet build Majik.Client.sln` first.
#>
param([int]$Seed = 1, [int]$DropAtTurn = 0, [int]$Port = 0, [string]$HostDeck = 'Burn', [string]$GuestDeck = 'Prowess', [int]$TimeoutSeconds = 600,
      [string]$Exe = '')  # -Exe dist/windows/Majik.exe tests an exported build instead of the project
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$godot = Join-Path $root 'tools/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe'
if ($Exe) { $godot = (Resolve-Path $Exe).Path }
if (-not (Test-Path $godot)) { throw "Godot not found: run tools/get-godot.ps1" }
if ($Port -eq 0) { $Port = Get-Random -Minimum 43000 -Maximum 48000 }
$code = 'SM0KE1'
$out = Join-Path $root 'artifacts/online-smoke'
New-Item -ItemType Directory -Force $out | Out-Null
$hostLog = Join-Path $out 'host.log'; $guestLog = Join-Path $out 'guest.log'
Remove-Item $hostLog, $guestLog, "$hostLog.err", "$guestLog.err" -ErrorAction SilentlyContinue

$project = if ($Exe) { @() } else { @('--path', (Join-Path $root 'game')) }
$common = @('--headless', '--audio-driver', 'Dummy') + $project + @('--', '--autoplay', "--seed=$Seed", '--timeout-s=120')
# The host binds loopback only (no Windows Firewall prompt) and says which address it took;
# the guest joins that one (::1 where IPv6 works, else 127.0.0.1).
$hostArgs = $common + @('--host', '--bind=loopback', "--port=$Port", "--code=$code", "--deck=$HostDeck")

$h = Start-Process $godot -ArgumentList $hostArgs -NoNewWindow -PassThru -RedirectStandardOutput $hostLog -RedirectStandardError "$hostLog.err"
$deadline = (Get-Date).AddSeconds(60)
while (-not (Select-String -Path $hostLog -Pattern 'hosting on port' -Quiet -ErrorAction SilentlyContinue)) {
    if ($h.HasExited -or (Get-Date) -gt $deadline) { Get-Content $hostLog -ErrorAction SilentlyContinue | Select-Object -Last 20; throw 'The host never started listening.' }
    Start-Sleep -Milliseconds 250
}
$bound = (Select-String -Path $hostLog -Pattern 'hosting on port \d+ code \w+ bound (\S+)' | Select-Object -First 1).Matches.Groups[1].Value
if (-not $bound) { throw 'The host did not say which address it bound.' }
if ($bound -notmatch '^(::1|127\.0\.0\.1)$') { throw "The smoke host bound $bound, not loopback." }
$joinHost = if ($bound.Contains(':')) { "[$bound]" } else { $bound }
$guestArgs = $common + @("--join=${joinHost}:$Port#$code", "--deck=$GuestDeck")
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
