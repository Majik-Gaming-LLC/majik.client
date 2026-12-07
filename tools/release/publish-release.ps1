<#
.SYNOPSIS
  Publish a Windows pre-release of the Majik client to GitHub with the required notices.

.DESCRIPTION
  Every release must carry the Wizards of the Coast trademark notice, both in the README.txt
  inside the zip and on the GitHub release page. This script:
    1. refuses to publish a zip that fails tools/release/Test-ReleaseZip.ps1: README.txt without the
       notice; an Epic build (EOSSDK-Win64-Shipping.dll inside) without EPIC-TERMS.txt, PRIVACY.txt
       or ThirdPartyNotices/EOS/; or any eos-*.json / EosCredentials* file;
    2. appends the notice to the release notes if they lack it;
    3. creates the release (pre-release) on the given commit with the zip attached;
    4. downloads the published zip and checks it is byte-for-byte the local one.

.PARAMETER DryRun
  Run the zip checks and the notes check only; never calls gh.

.EXAMPLE
  tools/release/publish-release.ps1 -Tag v0.2.0-alpha.5 -Title "Majik 0.2.0 alpha 5 (Windows): ..." `
    -Notes notes.md -Zip Majik-0.2.0-alpha.5-windows-x64.zip -Target <client commit sha>
#>
param(
    [Parameter(Mandatory)][string]$Tag,
    [Parameter(Mandatory)][string]$Title,
    [Parameter(Mandatory)][string]$Notes,
    [Parameter(Mandatory)][string]$Zip,
    [Parameter(Mandatory)][string]$Target,
    [string]$Repo = 'Majik-Gaming-LLC/majik.client',
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
$Notice = 'Magic: The Gathering is a trademark of Wizards of the Coast. Majik is not affiliated with, endorsed by or sponsored by Wizards of the Coast.'

function Get-Flat([string]$text) { ($text -replace '\s+', ' ').Trim() }

# 1. The zip's own checks (README notice; for a zip with the Epic SDK its terms, privacy notice and
#    third-party notices; never a credentials file). Throws "Refused: ..." on a problem.
& (Join-Path $PSScriptRoot 'Test-ReleaseZip.ps1') -Zip $Zip

# 2. The release page must carry it too.
$body = Get-Content -Raw $Notes
if (-not (Get-Flat $body).Contains($Notice)) { $body = $body.TrimEnd() + "`n`n$Notice`n" }
$notesOut = Join-Path ([System.IO.Path]::GetTempPath()) "majik-release-notes-$Tag.md"
Set-Content -Path $notesOut -Value $body -NoNewline -Encoding utf8

if ($DryRun) { Remove-Item $notesOut; "Dry run: the zip checks passed and the release notes carry the notice; nothing was published."; return }

# 3. Publish.
gh release create $Tag $Zip -R $Repo --target $Target --prerelease --title $Title --notes-file $notesOut
if ($LASTEXITCODE -ne 0) { throw 'gh release create failed.' }
Remove-Item $notesOut

# 4. The published zip must be the one that was tested.
$dl = Join-Path ([System.IO.Path]::GetTempPath()) "majik-release-check-$Tag"
if (Test-Path $dl) { Remove-Item -Recurse -Force $dl }
gh release download $Tag -R $Repo -D $dl -p (Split-Path -Leaf $Zip)
if ($LASTEXITCODE -ne 0) { throw 'gh release download failed.' }
$local = (Get-FileHash $Zip -Algorithm SHA256).Hash
$remote = (Get-FileHash (Join-Path $dl (Split-Path -Leaf $Zip)) -Algorithm SHA256).Hash
Remove-Item -Recurse -Force $dl
if ($local -ne $remote) { throw "Published zip differs from the local one ($remote vs $local)." }
$page = gh release view $Tag -R $Repo --json body --jq .body
if (-not (Get-Flat $page).Contains($Notice)) { throw 'The release page lacks the trademark notice.' }
"Published $Tag; zip verified ($($local.Substring(0, 16))); trademark notice in README.txt and on the release page."
