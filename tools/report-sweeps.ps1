<#
.SYNOPSIS
  Reports a failed whole-game sweep run in one tracking issue (.github/workflows/whole-game-sweeps.yml).
.DESCRIPTION
  Reads the .trx files under -Results and opens the tracking issue, or rewrites it in place (reopening
  it if it was closed). At most two API calls. The issue is found by a hidden marker among the issues
  the Actions bot created. -DryRun prints the body and calls nothing.
#>
param(
    [Parameter(Mandatory)] [string] $Results,
    [string] $Repo = $env:GITHUB_REPOSITORY,
    [string] $RunUrl = '',
    [string] $EngineSha = '',
    [switch] $DryRun
)
$ErrorActionPreference = 'Stop'
$marker = '<!-- whole-game-sweeps -->'
$title = 'The whole-game sweeps fail against engine main'
$shown = 20

$files = @(if (Test-Path $Results) { Get-ChildItem $Results -Recurse -Filter *.trx })
$failed = @(foreach ($file in $files) {
    ([xml](Get-Content -LiteralPath $file.FullName -Raw)).TestRun.Results.UnitTestResult | Where-Object outcome -eq 'Failed'
})

# Everything from the tests goes in a code block, so nothing in it is read as Markdown or a mention.
function Format-Line([string] $text, [int] $max) {
    $line = ($text -replace '\s+', ' ' -replace '```', "'''").Trim()
    if ($line.Length -gt $max) { $line.Substring(0, $max) + '…' } else { $line }
}

$body = @($marker, "The last failed run: $RunUrl ($([DateTime]::UtcNow.ToString('yyyy-MM-dd HH:mm')) UTC, engine ``$EngineSha``).", '')
if ($failed.Count -eq 0) {
    $body += 'No failing test was recorded: the restore or build failed, the test host crashed, the run timed out or no test ran. See the run log.'
} else {
    $body += "$($failed.Count) failing test(s). By test:", '```'
    $body += $failed | Group-Object { $_.testName -replace '\(.*', '' } | Sort-Object Name |
        ForEach-Object { "$($_.Count)  $(Format-Line $_.Name 220)" }
    $body += '```', '', "First $([Math]::Min($shown, $failed.Count)):", '```'
    $body += $failed | Select-Object -First $shown | ForEach-Object {
        Format-Line $_.testName 220
        '    ' + (Format-Line $_.Output.ErrorInfo.Message 300)
    }
    $body += '```'
}
$body += '', 'Acceptance: the sweeps pass, or each failure has its own filed item. Priority: P1.',
    'This body is rewritten by each failed run. Close the issue when fixed; the next failure reopens it.'
$text = $body -join "`n"

if ($DryRun) { $text; return }

$mine = gh api "repos/$Repo/issues?state=all&creator=github-actions%5Bbot%5D&per_page=100" | ConvertFrom-Json
if ($LASTEXITCODE) { throw 'Could not list issues.' }
$issue = $mine | Where-Object { -not $_.pull_request -and "$($_.body)".Contains($marker) } | Select-Object -First 1

$payload = @{ title = $title; body = $text }
if ($issue) {
    $payload.state = 'open'
    $payload | ConvertTo-Json | gh api -X PATCH "repos/$Repo/issues/$($issue.number)" --input - --jq .html_url
} else {
    $payload | ConvertTo-Json | gh api -X POST "repos/$Repo/issues" --input - --jq .html_url
}
if ($LASTEXITCODE) { throw 'Could not write the tracking issue.' }
