<#
.SYNOPSIS
  Checks for the orchestration of tools/release/weekly-alpha.ps1 (WeeklyAlpha.Lib.ps1) with fake
  gates: it stops at the first failure, the report says what it must, and there is no way to publish.
  Plain script like Test-ReleaseZip.Tests.ps1 (no Pester): prints PASS/FAIL per case, exits 1 on a
  failure. Needs no SDK, no Godot, no gh, no network.
#>
$ErrorActionPreference = 'Stop'
$release = Split-Path -Parent $PSScriptRoot
. (Join-Path $release 'WeeklyAlpha.Lib.ps1')

$script:failed = 0
function Check([string]$name, [scriptblock]$body) {
    try { $ok = [bool](& $body); $why = '' } catch { $ok = $false; $why = $_.Exception.Message }
    if ($ok) { "PASS  $name" } else { "FAIL  $name $why"; $script:failed++ }
}
$quiet = { param($t) }

function New-FakeGates([string[]]$failing = @(), [string[]]$throwing = @()) {
    $ran = [System.Collections.Generic.List[string]]::new()
    $gates = foreach ($n in 'preflight', 'build', 'tests', 'click-games') {
        $name = $n
        @{ Name = $name; Title = "title of $name"; Rerun = "tools/release/weekly-alpha.ps1 -Gate $name"; Run = {
                $ran.Add($name)
                if ($name -in $throwing) { throw "boom in $name" }
                $data = $null
                if ($name -eq 'click-games') {
                    $data = Read-ClickGamesOutput @(
                        'PASS burn-vs-yawg-s1 (124 s): game 1 over: Won turn 15 seed 1'
                        '     driven through the screen: exercised Attackers 5, Priority 141, Choice(graveyard) 2; failures 0'
                        '     answered by the client itself none'
                        'PASS yawg-vs-burn-s1 (45 s): game 1 over: Lost turn 8 seed 1'
                        '     driven through the screen: exercised Attackers 2, Priority 28; failures 0'
                        '     answered by the client itself Priority 3')
                }
                @{ Passed = ($name -notin $failing); Summary = $(if ($name -in $failing) { "$name broke" } else { '' }); Details = @("detail of $name"); Data = $data }
            }.GetNewClosure() }
    }
    @($gates, $ran)
}
function New-Context {
    @{ Rehearsal = $false; Date = '2026-12-09 12:00'; Version = (ConvertTo-AlphaVersion '0.2.0-alpha.7')
       ClientCommit = 'c1c1c1c1c (client subject)'; ClientCommitShort = 'c1c1c1c1c'; ClientCommitFull = ('c1' * 20)
       EngineCommit = 'e2e2e2e2e (engine subject)'; EngineCommitShort = 'e2e2e2e2e'
       Decks = [pscustomobject]@{ decks = @('Burn', 'Yawg'); commanderDecks = @('AureliaAggro'); notPlayable = @(1, 2, 3) }; Publish = $null }
}

# ---- versions and pairs
Check 'next version counts on the newest alpha tag, not the last listed' {
    $v = Get-NextAlphaVersion @('v0.2.0-alpha.10', 'v0.2.0-alpha.9', 'v0.1.0-alpha.12', 'v0.2.0-alpha.2')
    $v.Tag -eq 'v0.2.0-alpha.11' -and $v.FileVersion -eq '0.2.0.10'
}
Check 'alpha.7 is export version 0.2.0.6 (as in #146)' { (ConvertTo-AlphaVersion 'v0.2.0-alpha.7').FileVersion -eq '0.2.0.6' }
Check 'a version that is not an alpha is refused' { try { ConvertTo-AlphaVersion '1.0.0'; $false } catch { $true } }
Check 'no alpha tag is an error, not a guess' { try { Get-NextAlphaVersion @('v1.0.0'); $false } catch { $true } }
Check 'deck pairs: each deck once, odd one out meets the first' {
    $p = @(Get-DeckPairs @('a', 'b', 'c'))
    $p.Count -eq 2 -and ($p[0] -join ',') -eq 'a,b' -and ($p[1] -join ',') -eq 'c,a'
}
Check 'deck pairs: one deck plays itself, none plays nothing' { @(Get-DeckPairs @('a')).Count -eq 1 -and @(Get-DeckPairs @()).Count -eq 0 }

# ---- the gates stop at the first failure
Check 'all gates pass: every one ran, in order' {
    $g, $ran = New-FakeGates
    $r = Invoke-WeeklyAlphaGates $g -Say $quiet
    ($r.Status -join ',') -eq 'PASS,PASS,PASS,PASS' -and ($ran -join ',') -eq 'preflight,build,tests,click-games'
}
Check 'a failure stops the run: later gates are not run and say why' {
    $g, $ran = New-FakeGates -failing 'build'
    $r = Invoke-WeeklyAlphaGates $g -Say $quiet
    ($r.Status -join ',') -eq 'PASS,FAIL,NOT RUN,NOT RUN' -and ($ran -join ',') -eq 'preflight,build' -and $r[2].Summary -like "*'build'*"
}
Check 'a gate that throws is a failure with its message' {
    $g, $ran = New-FakeGates -throwing 'tests'
    $r = Invoke-WeeklyAlphaGates $g -Say $quiet
    $r[2].Status -eq 'FAIL' -and $r[2].Summary -like '*boom in tests*' -and $r[3].Status -eq 'NOT RUN'
}
Check '-Gate runs only the selected gate, and preflight always' {
    $g, $ran = New-FakeGates
    $r = Invoke-WeeklyAlphaGates $g -Only @('tests') -Always @('preflight') -Say $quiet
    ($ran -join ',') -eq 'preflight,tests' -and $r[1].Summary -like '*not selected*'
}
Check 'every gate records its time' {
    $g, $ran = New-FakeGates
    $r = Invoke-WeeklyAlphaGates $g -Say $quiet
    @($r | Where-Object { $_.Seconds -is [double] }).Count -eq 4
}

# ---- the report
Check 'report of a full pass: commits, gates with times, decks, driven, not driven, publish' {
    $g, $ran = New-FakeGates
    $r = Invoke-WeeklyAlphaGates $g -Say $quiet
    $ctx = New-Context
    $ctx.Publish = Get-PublishPlan $ctx.Version 'weekly alpha' $ctx.ClientCommitFull 'artifacts/weekly-alpha/x/release-notes-v0.2.0-alpha.7.md' $null
    $t = Format-WeeklyAlphaReport $ctx $r
    $want = @('every gate passed', 'e2e2e2e2e', 'c1c1c1c1c', '| build | PASS |', '| click-games | PASS |', '| Seconds |',
              '60-card decks (Modern): Burn, Yawg', 'Commander decks: AureliaAggro', 'Attackers 7', 'Priority 169', 'Choice(graveyard) 2',
              'Answered by the client itself (auto-pass): Priority 3', 'Not driven through the real controls', 'Online play through Epic',
              'tools/release/publish-release.ps1 -Tag v0.2.0-alpha.7')
    $miss = @($want | Where-Object { -not $t.Contains($_) })
    if ($miss) { throw "missing: $($miss -join ' | ')" }
    $true
}
Check 'the publish command is exact: tag, title, notes, zip, target commit' {
    $v = ConvertTo-AlphaVersion '0.2.0-alpha.7'
    $plan = (Get-PublishPlan $v 'weekly alpha' ('ab' * 20) 'artifacts/n.md' $null) -join "`n"
    $plan.Contains("tools/release/publish-release.ps1 -Tag v0.2.0-alpha.7 -Title `"Majik 0.2.0 alpha 7 (Windows): weekly alpha`" -Notes artifacts/n.md -Zip dist/Majik-0.2.0-alpha.7-windows-x64.zip -Target $('ab' * 20)")
}
Check 'report of a failure: names the gate and the command to re-run it, prints no publish command' {
    $g, $ran = New-FakeGates -failing 'tests'
    $r = Invoke-WeeklyAlphaGates $g -Say $quiet
    $t = Format-WeeklyAlphaReport (New-Context) $r
    $t.Contains("FAILED at gate 'tests'") -and $t.Contains('tools/release/weekly-alpha.ps1 -Gate tests') -and $t.Contains('| click-games | NOT RUN') -and
        -not $t.Contains('publish-release.ps1') -and $t.Contains('No publish command')
}
Check 'a preflight failure before the version is known still reports' {
    $g, $ran = New-FakeGates -failing 'preflight'
    $c = New-Context; $c.Version = $null
    (Format-WeeklyAlphaReport $c (Invoke-WeeklyAlphaGates $g -Say $quiet)).Contains("FAILED at gate 'preflight'")
}
Check 'a partial run (-Gate) is not a pass and gets no publish command' {
    $g, $ran = New-FakeGates
    $r = Invoke-WeeklyAlphaGates $g -Only @('build') -Always @('preflight') -Say $quiet
    -not (Get-AllGatesPassed $r @('build')) -and (Format-WeeklyAlphaReport (New-Context) $r @('build')).Contains('PARTIAL')
}
Check 'the report names a rehearsal as not a release candidate' {
    $g, $ran = New-FakeGates; $c = New-Context; $c.Rehearsal = $true
    (Format-WeeklyAlphaReport $c (Invoke-WeeklyAlphaGates $g -Say $quiet)).Contains('REHEARSAL')
}
Check 'the report holds no local path' {
    $g, $ran = New-FakeGates
    $c = New-Context; $c.Publish = Get-PublishPlan $c.Version 'x' $c.ClientCommitFull 'artifacts/weekly-alpha/x/n.md' $null
    $t = (Format-WeeklyAlphaReport $c (Invoke-WeeklyAlphaGates $g -Say $quiet)) + (Format-ReleaseNotes $c (Invoke-WeeklyAlphaGates $g -Say $quiet))
    $t -notmatch '[A-Za-z]:[\\/]' -and $t -notmatch '/Users/|\\Users\\'
}
Check 'release notes carry the trademark notice and the facts' {
    $g, $ran = New-FakeGates
    $n = Format-ReleaseNotes (New-Context) (Invoke-WeeklyAlphaGates $g -Say $quiet)
    $n.Contains('Magic: The Gathering is a trademark of Wizards of the Coast.') -and $n.Contains('2 of 2 games') -and $n.Contains('c1c1c1c1c')
}

# ---- reading the tools' output
Check 'click-games output: pass and fail games, driven kinds summed' {
    $o = Read-ClickGamesOutput @('PASS a-vs-b-s1 (10 s): over', '     driven through the screen: exercised Targets 2, Priority 3; failures 0',
        'FAIL b-vs-a-s1 (exit 2, 7 s): [autoplay] FAILED unanswerable prompt', '     driven through the screen: exercised Targets 1; failures 1')
    $o.Games.Count -eq 2 -and $o.Games[1].Passed -eq $false -and $o.Games[1].Text -like 'exit 2:*' -and $o.Driven['Targets'] -eq 3 -and $o.Driven['Priority'] -eq 3
}
Check 'test summary line is read' {
    $s = Read-TestSummary @('x', 'Passed!  - Failed:     0, Passed:  1234, Skipped:     5, Total:  1239, Duration: 3 s - a.dll (net10.0)')
    $s.Passed -eq 1234 -and $s.Skipped -eq 5 -and $s.Total -eq 1239 -and $s.Failed -eq 0
}

# ---- the script cannot publish, and runs no test outside the slot wrapper
$scriptPath = Join-Path $release 'weekly-alpha.ps1'
$libPath = Join-Path $release 'WeeklyAlpha.Lib.ps1'
function Get-Ast([string]$path) { $e = $null; [System.Management.Automation.Language.Parser]::ParseFile($path, [ref]$null, [ref]$e) }
Check 'no parameter publishes' {
    $names = @((Get-Ast $scriptPath).ParamBlock.Parameters | ForEach-Object { $_.Name.VariablePath.UserPath })
    $names.Count -gt 0 -and @($names | Where-Object { $_ -match 'publish|release|upload|tag' }).Count -eq 0
}
foreach ($p in $scriptPath, $libPath) {
    $file = Split-Path -Leaf $p
    Check "$file runs publish-release, gh, git push or Invoke-Expression nowhere" {
        $cmds = (Get-Ast $p).FindAll({ param($n) $n -is [System.Management.Automation.Language.CommandAst] }, $true)
        $bad = @($cmds | Where-Object {
                $name = $_.GetCommandName()
                $text = ($_.CommandElements | Select-Object -First 3 | ForEach-Object { $_.Extent.Text }) -join ' '
                ($name -in 'gh', 'Invoke-Expression', 'iex', 'Start-Process', 'Invoke-RestMethod', 'Invoke-WebRequest') -or
                ($text -match 'publish-release|pack-zip|export-windows|release (create|upload|edit)|push') -or
                ($name -eq 'git' -and $text -match ' push')
            })
        if ($bad) { throw ($bad | ForEach-Object { $_.Extent.Text }) -join '; ' }
        $true
    }
}
Check 'publish-release.ps1 appears only inside printed text' {
    $ast = Get-Ast $scriptPath
    $hits = $ast.FindAll({ param($n) $n.Extent.Text -match 'publish-release' -and $n -is [System.Management.Automation.Language.CommandAst] }, $true)
    @($hits).Count -eq 0
}
Check 'weekly-alpha.ps1 starts tests only through test-slot.ps1' {
    $t = Get-Content -Raw $scriptPath
    ([regex]::Matches($t, "'dotnet',\s*'test'")).Count -eq 1 -and $t.Contains("tools/test-slot.ps1") -and $t -notmatch '&\s+dotnet\s+test'
}

if ($script:failed -gt 0) { "$script:failed case(s) failed."; exit 1 }
'All cases passed.'
