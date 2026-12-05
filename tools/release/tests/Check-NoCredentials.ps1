<#
.SYNOPSIS
  Confirms no Epic credential value appears in a release zip or in log files. Prints file names only.

.DESCRIPTION
  Reads the values from the credentials file (default <user profile>/.majik/eos-dev.json, or
  EOS_CREDENTIALS), then looks for each value (UTF-8 and UTF-16 bytes) in every zip entry and every
  -Log file. Exits 1 and names the files if any value is found; never prints a value.
  Note: the build compiles the credentials into an assembly (by design), so an assembly built from
  them contains the values; the check names such an entry and is meant for zips built without that,
  logs, and the loose files.
#>
param([Parameter(Mandatory)][string]$Zip, [string[]]$Log = @(), [string]$Credentials)
$ErrorActionPreference = 'Stop'
if (-not $Credentials) { $Credentials = if ($env:EOS_CREDENTIALS) { $env:EOS_CREDENTIALS } else { Join-Path $env:USERPROFILE '.majik/eos-dev.json' } }
$values = @((Get-Content -Raw $Credentials | ConvertFrom-Json).PSObject.Properties | ForEach-Object { [string]$_.Value } | Where-Object { $_.Length -ge 8 })
$needles = foreach ($v in $values) { , [Text.Encoding]::UTF8.GetBytes($v); , [Text.Encoding]::Unicode.GetBytes($v) }

function Test-Contains([byte[]]$hay, [byte[]]$n) {
    $first = $n[0]; $last = $hay.Length - $n.Length
    $i = [Array]::IndexOf($hay, $first, 0)
    while ($i -ge 0 -and $i -le $last) {
        $m = $true
        for ($j = 1; $j -lt $n.Length; $j++) { if ($hay[$i + $j] -ne $n[$j]) { $m = $false; break } }
        if ($m) { return $true }
        $i = if ($i + 1 -lt $hay.Length) { [Array]::IndexOf($hay, $first, $i + 1) } else { -1 }
    }
    $false
}
function Test-Bytes([byte[]]$bytes) { foreach ($n in $needles) { if (Test-Contains $bytes $n) { return $true } }; $false }

$hits = @()
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path $Zip).Path)
try {
    foreach ($e in $archive.Entries | Where-Object { $_.Length -gt 0 }) {
        $ms = New-Object IO.MemoryStream; $s = $e.Open(); $s.CopyTo($ms); $s.Dispose()
        if (Test-Bytes $ms.ToArray()) { $hits += $e.FullName }
    }
} finally { $archive.Dispose() }
foreach ($l in $Log) { if ((Test-Path $l) -and (Test-Bytes ([IO.File]::ReadAllBytes((Resolve-Path $l))))) { $hits += $l } }
if ($hits) { "FOUND credential values in: $($hits -join ', ')"; exit 1 }
"No credential value ($($values.Count) checked) in $(Split-Path -Leaf $Zip) or $($Log.Count) log file(s)."
