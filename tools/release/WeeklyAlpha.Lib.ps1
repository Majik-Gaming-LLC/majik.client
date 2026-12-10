<#
.SYNOPSIS
  The orchestration logic of tools/release/weekly-alpha.ps1, kept apart so a test can run it with
  fake gates (tools/release/tests/WeeklyAlpha.Tests.ps1). Dot-source this file.

.DESCRIPTION
  Nothing here runs a gate, calls gh or publishes anything. A gate is a hashtable
  { Name; Title; Rerun; Run = { ... } } whose Run returns { Passed; Summary; Details; Data }.
  The functions run gates in order, stop at the first failure, and format the report.
  Publishing is never done here: Get-PublishPlan only returns text.
#>

# The notice publish-release.ps1 enforces; named in the report so the owner sees it is not forgotten.
$script:TrademarkNotice = 'Magic: The Gathering is a trademark of Wizards of the Coast. Majik is not affiliated with, endorsed by or sponsored by Wizards of the Coast.'

# ---- versions --------------------------------------------------------------------------------

# The version after the newest alpha tag in $Tags (a list of "v0.2.0-alpha.6"). Tag, Version,
# FileVersion (the export presets use alpha.N <-> x.y.z.(N-1): v0.2.0-alpha.7 is 0.2.0.6, #146).
function Get-NextAlphaVersion([string[]]$Tags) {
    $best = $null
    foreach ($t in $Tags) {
        if ($t -notmatch '^v(\d+)\.(\d+)\.(\d+)-alpha\.(\d+)$') { continue }
        $key = [version]"$($Matches[1]).$($Matches[2]).$($Matches[3]).$($Matches[4])"
        if (-not $best -or $key -gt $best) { $best = $key }
    }
    if (-not $best) { throw 'No alpha tag (vX.Y.Z-alpha.N) to count on; pass -Version.' }
    ConvertTo-AlphaVersion "$($best.Major).$($best.Minor).$($best.Build)-alpha.$($best.Revision + 1)"
}

# "0.2.0-alpha.7" (or with a leading v) -> Tag, Version, FileVersion, Display ("0.2.0 alpha 7").
function ConvertTo-AlphaVersion([string]$Version) {
    if ($Version -notmatch '^v?(\d+)\.(\d+)\.(\d+)-alpha\.(\d+)$') { throw "Not an alpha version: '$Version' (expected 0.2.0-alpha.7)." }
    $base = "$($Matches[1]).$($Matches[2]).$($Matches[3])"
    $n = [int]$Matches[4]
    [pscustomobject]@{
        Tag         = "v$base-alpha.$n"
        Version     = "$base-alpha.$n"
        FileVersion = "$base.$($n - 1)"
        Display     = "$base alpha $n"
    }
}

# The pairs of decks click-driven games are played in: each deck meets one other, both seats
# (click-games plays every ordered pair of the decks it is given). An odd one out meets the first.
function Get-DeckPairs([string[]]$Decks) {
    $Decks = @($Decks | Where-Object { $_ })
    for ($i = 0; $i -lt $Decks.Count; $i += 2) {
        if ($i + 1 -lt $Decks.Count) { , @($Decks[$i], $Decks[$i + 1]) }
        elseif ($Decks.Count -gt 1) { , @($Decks[$i], $Decks[0]) }
        else { , @($Decks[$i]) }
    }
}

# ---- running a command into a log -------------------------------------------------------------

# Runs a program with its output appended to a log (and returned), never to the console.
function Invoke-Logged([string]$Log, [string]$File, [string[]]$Arguments = @()) {
    New-Item -ItemType Directory -Force (Split-Path -Parent $Log) | Out-Null
    Add-Content -Path $Log -Value ("> $File " + ($Arguments -join ' ')) -Encoding utf8
    $lines = @(& $File @Arguments 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    if ($lines) { Add-Content -Path $Log -Value $lines -Encoding utf8 }
    Add-Content -Path $Log -Value "(exit $code)" -Encoding utf8
    [pscustomobject]@{ Code = $code; Lines = $lines }
}

# "Passed!  - Failed: 0, Passed: 1234, Skipped: 5, Total: 1239" -> counts, or $null.
function Read-TestSummary([string[]]$Lines) {
    foreach ($l in $Lines) {
        if ($l -match '(?:Passed|Failed)!\s+-\s+Failed:\s+(\d+),\s+Passed:\s+(\d+),\s+Skipped:\s+(\d+),\s+Total:\s+(\d+)') {
            return [pscustomobject]@{ Failed = [int]$Matches[1]; Passed = [int]$Matches[2]; Skipped = [int]$Matches[3]; Total = [int]$Matches[4] }
        }
    }
    $null
}

# The output of tools/click-games.ps1 -> games, what was driven through the screen and what the
# client answered by itself, summed over the games.
function Read-ClickGamesOutput([string[]]$Lines) {
    $games = @(); $driven = [ordered]@{}; $auto = [ordered]@{}
    $add = { param($map, $text)
        foreach ($item in ($text -split ',\s*')) {
            if ($item -match '^(.+)\s+(\d+)$') { $map[$Matches[1]] = [int]$map[$Matches[1]] + [int]$Matches[2] }
        }
    }
    foreach ($l in $Lines) {
        if ($l -match '^PASS (\S+) \((\d+) s\): (.*)$') { $games += [pscustomobject]@{ Name = $Matches[1]; Passed = $true; Seconds = [int]$Matches[2]; Text = $Matches[3].Trim() } }
        elseif ($l -match '^FAIL (\S+) \(exit (-?\d+), (\d+) s\): (.*)$') { $games += [pscustomobject]@{ Name = $Matches[1]; Passed = $false; Seconds = [int]$Matches[3]; Text = "exit $($Matches[2]): $($Matches[4])".Trim() } }
        elseif ($l -match 'driven through the screen: exercised (.*?); failures \d+') { & $add $driven $Matches[1] }
        elseif ($l -match 'answered by the client itself (.*)$' -and $Matches[1].Trim() -ne 'none') { & $add $auto $Matches[1].Trim() }
    }
    [pscustomobject]@{ Games = $games; Driven = $driven; Auto = $auto }
}

# ---- the gates --------------------------------------------------------------------------------

# Runs $Gates in order. A gate not in $Only (when given) is "not selected"; the first failure stops
# the run and every later gate is "not run". $Always names gates that run even when not selected
# (preflight). Returns one result per gate. Console output: one line per gate.
function Invoke-WeeklyAlphaGates([object[]]$Gates, [string[]]$Only = @(), [string[]]$Always = @(), [scriptblock]$Say = { param($t) Write-Host $t }) {
    $results = [System.Collections.Generic.List[object]]::new()
    $stopped = $null
    foreach ($g in $Gates) {
        $r = [pscustomobject]@{ Name = $g.Name; Title = $g.Title; Rerun = $g.Rerun; Status = 'NOT RUN'; Seconds = 0.0; Summary = ''; Details = @(); Data = $null }
        if ($stopped) { $r.Summary = "stopped after the failure of '$stopped'" }
        elseif ($Only.Count -gt 0 -and $g.Name -notin $Only -and $g.Name -notin $Always) { $r.Summary = 'not selected (-Gate)' }
        else {
            & $Say "== $($g.Name): $($g.Title)"
            $sw = [Diagnostics.Stopwatch]::StartNew()
            try { $out = & $g.Run }
            catch { $out = @{ Passed = $false; Summary = "error: $($_.Exception.Message)" } }
            $r.Seconds = [math]::Round($sw.Elapsed.TotalSeconds, 1)
            $r.Status = if ($out.Passed) { 'PASS' } else { 'FAIL' }
            $r.Summary = [string]$out.Summary
            if ($out.Details) { $r.Details = @($out.Details) }
            $r.Data = $out.Data
            $shown = if ($r.Summary.Length -gt 300) { $r.Summary.Substring(0, 300) + '...' } else { $r.Summary }
            & $Say ("   {0}: {1} in {2} s{3}" -f $g.Name, $r.Status, $r.Seconds, $(if ($shown) { " ($shown)" }))
            if (-not $out.Passed) { $stopped = $g.Name }
        }
        $results.Add($r)
    }
    , $results.ToArray()
}

# ---- the report -------------------------------------------------------------------------------

function Get-AllGatesPassed($Results, [string[]]$Only = @()) {
    $Only.Count -eq 0 -and @($Results | Where-Object Status -ne 'PASS').Count -eq 0
}

# What was not driven through the real controls, from what the games were.
function Get-NotDriven($Decks, $Click) {
    $lines = [System.Collections.Generic.List[string]]::new()
    if (-not $Click) { $lines.Add('Everything: the click-driven games did not run.'); return $lines }
    $lines.Add('Cards and prompts the games never drew or raised (the games are seeded, not exhaustive).')
    $lines.Add('Keyboard-only play (the games click with the mouse; the visual check does not play keyboard games).')
    $lines.Add('Commander tables of three to five players (the games are two seats).')
    $lines.Add('Online play through Epic (needs a release export and credentials: tools/online-smoke.ps1 -Exe <export>); not run here.')
    $lines.Add('Any deck the engine does not offer yet (see the list above); a person cannot pick it.')
    $lines
}

# The report, as markdown, with no local path in it (logs are named relative to the output folder).
function Format-WeeklyAlphaReport($Context, $Results, [string[]]$Only = @()) {
    $sb = [System.Text.StringBuilder]::new()
    $line = { param([string]$t = '') [void]$sb.AppendLine($t) }
    $failed = @($Results | Where-Object Status -eq 'FAIL')
    $allPassed = Get-AllGatesPassed $Results $Only
    $verdict = if ($failed.Count -gt 0) { "FAILED at gate '$($failed[0].Name)'" }
               elseif ($allPassed) { 'every gate passed' }
               else { 'PARTIAL: not every gate was run (-Gate)' }
    $tag = if ($Context.Version) { $Context.Version.Tag } else { '(version not determined)' }
    & $line "# Weekly alpha ${tag}: $verdict"
    & $line
    & $line "- Date: $($Context.Date)"
    & $line "- Mode: $(if ($Context.Rehearsal) { 'REHEARSAL (the checkout is not main; this build is not a release candidate)' } else { 'release candidate' })"
    & $line "- Engine commit: $($Context.EngineCommit)"
    & $line "- Client commit: $($Context.ClientCommit)"
    & $line
    & $line '## Gates'
    & $line
    & $line '| Gate | Result | Seconds | What it ran |'
    & $line '| --- | --- | ---: | --- |'
    foreach ($r in $Results) {
        $short = if ($r.Summary.Length -gt 160) { $r.Summary.Substring(0, 160) + '...' } else { $r.Summary }
        $s = if ($short) { ("$($r.Status) ($short)") -replace '\|', '/' } else { $r.Status }
        & $line "| $($r.Name) | $s | $($r.Seconds) | $($r.Title) |"
    }
    & $line
    foreach ($r in $Results | Where-Object { $_.Details.Count -gt 0 }) {
        & $line "### $($r.Name)"
        & $line
        foreach ($d in $r.Details) { & $line "- $d" }
        & $line
    }
    if ($failed.Count -gt 0) {
        $f = $failed[0]
        & $line '## Failure'
        & $line
        & $line "Gate **$($f.Name)** failed:"
        & $line
        & $line '```'
        & $line $f.Summary
        & $line '```'
        & $line
        & $line "Re-run it: ``$($f.Rerun)``"
        if ($Context.LogDir -and (Test-Path (Join-Path $Context.LogDir "$($f.Name).log"))) { & $line "Log: ``logs/$($f.Name).log`` in the output folder." }
        & $line
        & $line 'File it as a blocker on the board (title: the gate and the failure; evidence: this report and the log; acceptance: the gate passes on main).'
        & $line
    }
    & $line '## Decks a player can pick'
    & $line
    if ($Context.Decks) {
        & $line "- 60-card decks (Modern): $((@($Context.Decks.decks) -join ', '))"
        & $line "- Commander decks: $((@($Context.Decks.commanderDecks) -join ', '))"
        & $line "- Listed but not playable yet (the engine refuses cards in them): $(@($Context.Decks.notPlayable).Count)"
        & $line "- Your own list: pasted in deck select (import), played against a built-in deck."
    }
    else { & $line '- Not listed: the deck lister was not built (the build gate did not run).' }
    & $line
    & $line '## Driven through the real controls'
    & $line
    $click = $Results | Where-Object { $_.Name -eq 'click-games' -and $_.Data } | Select-Object -First 1
    if ($click) {
        $games = @($click.Data.Games)
        & $line "- Games played by clicks and keys injected into the game ($(@($games | Where-Object Passed).Count) of $($games.Count) passed): $((@($games | ForEach-Object { $_.Name }) -join ', '))"
        $kinds = @($click.Data.Driven.Keys | ForEach-Object { "$_ $($click.Data.Driven[$_])" })
        & $line "- Prompt kinds answered by pressing the on-screen control: $(if ($kinds) { $kinds -join ', ' } else { 'none' })"
        $auto = @($click.Data.Auto.Keys | ForEach-Object { "$_ $($click.Data.Auto[$_])" })
        & $line "- Answered by the client itself (auto-pass): $(if ($auto) { $auto -join ', ' } else { 'none' })"
    }
    else { & $line '- Nothing: the click-driven games did not run.' }
    & $line
    & $line '## Not driven through the real controls'
    & $line
    foreach ($n in (Get-NotDriven $Context.Decks $click)) { & $line "- $n" }
    & $line
    if ($Context.Publish) {
        & $line '## Next: publishing (the script never does this)'
        & $line
        foreach ($step in $Context.Publish) { & $line $step }
        & $line
    }
    elseif ($allPassed -eq $false) {
        & $line '## Publishing'
        & $line
        & $line 'No publish command: the gates did not all pass in this run.'
        & $line
    }
    $sb.ToString()
}

# The commands to print after a full pass. Text only: this function runs nothing. $Zip and $Notes
# are display paths (relative to the client checkout).
function Get-PublishPlan($Version, [string]$Summary, [string]$ClientCommitFull, [string]$Notes, [string]$Rehearsal) {
    $zip = "dist/Majik-$($Version.Version)-windows-x64.zip"
    $title = "Majik $($Version.Display) (Windows): $($Summary -replace '[`"`$``]', '')"
    $steps = @(
        'Run these from the client checkout, in order. Each is a separate, explicit step:'
        ''
        "1. ``tools/export-windows.ps1 -Eos`` (release credentials in EOS_CREDENTIALS; see CLAUDE.md Releasing)"
        "2. ``tools/release/pack-zip.ps1 -Version $($Version.Version)``"
        "3. ``tools/online-smoke.ps1 -Exe dist/windows/Majik.exe`` (two copies of the export play one Epic game)"
        '4. Edit the notes draft if you want to, then publish (the script refuses a zip without the trademark notice and adds it to the notes if missing):'
        ''
        '```powershell'
        "tools/release/publish-release.ps1 -Tag $($Version.Tag) -Title `"$title`" -Notes $Notes -Zip $zip -Target $ClientCommitFull"
        '```'
    )
    if ($Rehearsal) { $steps += @('', $Rehearsal) }
    $steps
}

# The draft of the release page's notes: facts only, no paths. The trademark notice is added by
# publish-release.ps1, and stated here too so a hand edit keeps it.
function Format-ReleaseNotes($Context, $Results) {
    $click = $Results | Where-Object { $_.Name -eq 'click-games' -and $_.Data } | Select-Object -First 1
    $sb = [System.Text.StringBuilder]::new()
    [void]$sb.AppendLine("Majik $($Context.Version.Display) (Windows), a pre-release.")
    [void]$sb.AppendLine()
    [void]$sb.AppendLine("Built from client commit $($Context.ClientCommitShort) and engine commit $($Context.EngineCommitShort) (engine main).")
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('Checked before this release: the client builds against engine main; the unit and session tests pass; every deck pair and prompt of the whole-game sweep is answerable on screen; click-driven games pass for the decks a person can pick; the quick visual check passes.')
    if ($Context.Decks) {
        [void]$sb.AppendLine()
        [void]$sb.AppendLine("Decks you can pick: $((@($Context.Decks.decks) + @($Context.Decks.commanderDecks)) -join ', '), or import your own list.")
    }
    if ($click) {
        [void]$sb.AppendLine()
        [void]$sb.AppendLine("$(@($click.Data.Games | Where-Object Passed).Count) of $(@($click.Data.Games).Count) games played only by clicking the on-screen controls passed.")
    }
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('This is an early alpha: some cards are not implemented and some rules may be wrong.')
    [void]$sb.AppendLine()
    [void]$sb.AppendLine($script:TrademarkNotice)
    $sb.ToString()
}
