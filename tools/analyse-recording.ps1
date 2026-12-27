<#
.SYNOPSIS
Summarises a Neap recording text file to speed up adding support for a new
headset, and optionally writes a draft tracker in docs/headsets/.

.DESCRIPTION
Read-only unless -WriteTracker is passed. Parses the recording's header,
plugged-in USB devices, headset values, unanswered groups, timeline markers
(step, skipped, diff, headset), end snapshot and sound devices, then prints a
structured comparison against Stealth Pro II and Atlas Air key layouts.

.PARAMETER Path
Path to a Neap recording (.txt) file.

.PARAMETER WriteTracker
Optional path where a draft headset tracker markdown file will be written,
following the format in docs/headsets/README.md.

.PARAMETER ModelName
Optional headset model name for the draft tracker (defaults to the first USB
product name found, or "New headset").

.EXAMPLE
powershell -ExecutionPolicy Bypass -File tools\analyse-recording.ps1 -Path "Neap recording.txt"

.EXAMPLE
powershell -ExecutionPolicy Bypass -File tools\analyse-recording.ps1 -Path "Neap recording.txt" -WriteTracker docs\headsets\stealth-600-gen-3.md -ModelName "Stealth 600 Gen 3"
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Path,
    [string]$WriteTracker = '',
    [string]$ModelName = ''
)

if (-not (Test-Path -LiteralPath $Path)) {
    throw "Recording file not found: $Path"
}

$lines = [System.IO.File]::ReadAllLines((Resolve-Path -LiteralPath $Path).Path)

$app = ''
$system = ''
$section = ''
$subsection = ''

$plugged = New-Object System.Collections.Generic.List[string]
$values = [ordered]@{}       # hex (lower) -> @{ Name = ...; Value = ... }
$unnamed = New-Object System.Collections.Generic.List[string]
$soundLines = New-Object System.Collections.Generic.List[string]
$unread = New-Object System.Collections.Generic.List[string]
$skipped = New-Object System.Collections.Generic.List[string]
$diffLines = New-Object System.Collections.Generic.List[string]
$stepMoves = [ordered]@{}    # step label -> List[string]
$currentStep = '(no step marker)'

foreach ($line in $lines) {
    if ($line -match '^App:\s*(.+)$' -and -not $section) { $app = $Matches[1].Trim(); continue }
    if ($line -match '^System:\s*(.+)$' -and -not $section) { $system = $Matches[1].Trim(); continue }
    if ($line -match '^== (.+) ==$') {
        $section = $Matches[1].Trim()
        $subsection = ''
        continue
    }

    if ($section -eq 'At the start') {
        if ($line -match '^(Plugged in|Transmitter slots|Headset values|Sound|Could not read):') {
            $subsection = $Matches[1]
            continue
        }
        if ($subsection -eq 'Plugged in' -and $line -match '^\s{2}(.+)$') {
            $plugged.Add($Matches[1].Trim())
            continue
        }
        if ($subsection -eq 'Headset values' -and $line -match '^\s+0x([0-9a-fA-F]+)\s+(.+?)\s{2,}(.*)$') {
            $hex = $Matches[1].ToLowerInvariant()
            $name = $Matches[2].Trim()
            $val = $Matches[3].Trim()
            $values[$hex] = @{ Name = $name; Value = $val }
            if ($name -eq 'not yet identified') {
                $unnamed.Add(("0x{0,-5} {1}" -f $hex, $val))
            }
            continue
        }
        if ($subsection -eq 'Headset values' -and $line -match '^\s+0x([0-9a-fA-F]+)\s+(not yet identified)\s*$') {
            $hex = $Matches[1].ToLowerInvariant()
            $values[$hex] = @{ Name = 'not yet identified'; Value = '' }
            $unnamed.Add(("0x{0,-5} (empty)" -f $hex))
            continue
        }
        if ($subsection -eq 'Sound' -and $line -match '^\s{2}(.+)$') {
            $soundLines.Add($Matches[1].Trim())
            continue
        }
        if ($subsection -eq 'Could not read' -and $line -match '^\s{2}(.+)$') {
            $unread.Add($Matches[1].Trim())
            continue
        }
    }
    elseif ($section -eq 'During') {
        if ($line -match '^\d{2}:\d{2}:\d{2}\.\d+\s+step\s+(.+)$') {
            $currentStep = $Matches[1].Trim()
            if (-not $stepMoves.Contains($currentStep)) {
                $stepMoves[$currentStep] = New-Object System.Collections.Generic.List[string]
            }
            continue
        }
        if ($line -match '^\d{2}:\d{2}:\d{2}\.\d+\s+skipped\s+(.+)$') {
            $skipped.Add($Matches[1].Trim())
            continue
        }
        if ($line -match '^\d{2}:\d{2}:\d{2}\.\d+\s+diff\s+(.+)$') {
            $diffLines.Add($Matches[1].Trim())
            continue
        }
        if ($line -match '^\d{2}:\d{2}:\d{2}\.\d+\s+headset\s+\S+\s+(0x[0-9a-fA-F]+\s+.+)$') {
            if (-not $stepMoves.Contains($currentStep)) {
                $stepMoves[$currentStep] = New-Object System.Collections.Generic.List[string]
            }
            $entry = $Matches[1].Trim()
            if (-not $stepMoves[$currentStep].Contains($entry)) {
                $stepMoves[$currentStep].Add($entry)
            }
            continue
        }
    }
}

function Get-Val([string]$hex) {
    if ($values.Contains($hex)) { return $values[$hex].Value }
    return '(absent)'
}

$headsetPid = if ($values.Contains('110')) { $values['110'].Value } else { 'unknown' }
$firmware = if ($values.Contains('130')) { $values['130'].Value } else { 'unknown' }
$txFlag = if ($values.Contains('150')) { $values['150'].Value } else { 'unknown' }

Write-Host '== Hardware summary =='
Write-Host "App:              $app"
Write-Host "System:           $system"
Write-Host "Headset PID:      $headsetPid"
Write-Host "Firmware:         $firmware"
Write-Host "Transmitter flag: $txFlag"
Write-Host 'Plugged in:'
if ($plugged.Count -eq 0) { Write-Host '  (none listed)' }
else { foreach ($p in $plugged) { Write-Host "  $p" } }
Write-Host 'Audio devices:'
if ($soundLines.Count -eq 0) { Write-Host '  (none recorded)' }
else { foreach ($s in $soundLines) { Write-Host "  $s" } }

Write-Host ''
Write-Host '== Key comparison (Stealth Pro II vs Atlas Air) =='
$comparison = @(
    @{ Label = 'Volume mirror';       Sp2 = '2a0'; Atlas = '260'; Keys = @('2a0', '260') }
    @{ Label = 'Link state';          Sp2 = '290'; Atlas = '290'; Keys = @('290') }
    @{ Label = 'Voice prompts';       Sp2 = '2d0'; Atlas = 'c00'; Keys = @('2d0', 'c00') }
    @{ Label = 'Lights';              Sp2 = '401, 402'; Atlas = '430'; Keys = @('401', '402', '430') }
    @{ Label = 'Chat wheel';          Sp2 = '510'; Atlas = '(none)'; Keys = @('510') }
    @{ Label = 'Mic monitoring / AI'; Sp2 = '620, 630'; Atlas = '630 (mon)'; Keys = @('620', '630') }
    @{ Label = 'Noise gate';          Sp2 = '700, 710'; Atlas = '700, 710'; Keys = @('700', '710') }
    @{ Label = 'Superhuman Hearing';  Sp2 = '720..740'; Atlas = '800..820'; Keys = @('720', '730', '740', '800', '810', '820') }
    @{ Label = 'Noise cancellation';  Sp2 = '750, 760'; Atlas = '(none)'; Keys = @('750', '760') }
)
foreach ($row in $comparison) {
    $seen = ($row.Keys | ForEach-Object { "0x$_=$(Get-Val $_)" }) -join ', '
    Write-Host ("  {0,-20} SP2:{1,-10} Atlas:{2,-10}  {3}" -f $row.Label, $row.Sp2, $row.Atlas, $seen)
}

Write-Host ''
Write-Host "== During: moves by step =="
if ($stepMoves.Count -eq 0) {
    Write-Host '  (no headset value changes recorded)'
}
else {
    foreach ($step in $stepMoves.Keys) {
        Write-Host "  [$step]"
        $moves = $stepMoves[$step]
        if ($moves.Count -eq 0) { Write-Host '    (no changes)' }
        else { foreach ($m in $moves) { Write-Host "    $m" } }
    }
}

Write-Host ''
Write-Host '== Swarm II diffs =='
if ($diffLines.Count -eq 0) { Write-Host '  (none)' }
else { foreach ($d in $diffLines) { Write-Host "  $d" } }

Write-Host ''
Write-Host "== Not yet identified keys ($($unnamed.Count)) =="
if ($unnamed.Count -eq 0) { Write-Host '  (none)' }
else { foreach ($u in $unnamed) { Write-Host "  $u" } }

Write-Host ''
Write-Host '== Unanswered groups / read errors =='
if ($unread.Count -eq 0) { Write-Host '  (none)' }
else { foreach ($u in $unread) { Write-Host "  $u" } }

Write-Host ''
Write-Host '== Skipped steps =='
if ($skipped.Count -eq 0) { Write-Host '  (none)' }
else { foreach ($s in $skipped) { Write-Host "  $s" } }

if ($WriteTracker) {
    if (-not $ModelName) {
        $named = $plugged | Where-Object { $_ -match '"([^"]+)"' } | Select-Object -First 1
        if ($named -and $named -match '"([^"]+)"') { $ModelName = $Matches[1] }
        else { $ModelName = 'New headset' }
    }

    $txPids = @($plugged | ForEach-Object { if ($_ -match '\b([0-9A-Fa-f]{4})\b') { $Matches[1].ToUpperInvariant() } } | Select-Object -Unique)
    $txList = if ($txPids.Count -gt 0) { ($txPids | ForEach-Object { "``$_``" }) -join ', ' } else { 'unknown' }
    $date = (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd')
    $osCol = if ($system -match 'Linux|Debian|Ubuntu|Fedora|Nobara|Arch|CachyOS') { 'Linux' } else { 'Windows' }
    $winCol = if ($osCol -eq 'Windows') { 'Seen' } else { 'Untried' }
    $linCol = if ($osCol -eq 'Linux') { 'Seen' } else { 'Untried' }

    function Row-State([string[]]$keys) {
        foreach ($k in $keys) { if ($values.Contains($k)) { return $true } }
        return $false
    }

    $batteryState = if (Row-State @('240')) { @($winCol, $linCol, '`0x240`') } else { @('Untried', 'Untried', '—') }
    $volumeState = if (Row-State @('2a0', '260')) { @($winCol, $linCol, ((@('2a0', '260') | Where-Object { $values.Contains($_) } | ForEach-Object { "``0x$_``" }) -join ', ')) } else { @('Untried', 'Untried', '—') }
    $shhKeys = @('720', '730', '740', '800', '810', '820') | Where-Object { $values.Contains($_) }
    $shhState = if ($shhKeys.Count -gt 0) { @($winCol, $linCol, (($shhKeys | ForEach-Object { "``0x$_``" }) -join ', ')) } else { @('Untried', 'Untried', '—') }
    $micState = if (Row-State @('600', '610')) { @($winCol, $linCol, '`0x600`, `0x610`') } else { @('Untried', 'Untried', '—') }
    $eqState = if (Row-State @('1210', '1220')) { @($winCol, $linCol, '`0x1210`–`0x12B0`') } else { @('Untried', 'Untried', '—') }
    $micEqState = if (Row-State @('1310', '1320')) { @($winCol, $linCol, '`0x1310`–`0x13B0`') } else { @('Untried', 'Untried', '—') }
    $shutoffState = if (Row-State @('280')) { @($winCol, $linCol, '`0x280`') } else { @('Untried', 'Untried', '—') }

    $nl = "`n"
    $md = @(
        "# $ModelName",
        "",
        "Draft tracker generated from a recording on $date. In test build only until confirmed.",
        "",
        "- **Hardware:** transmitter $txList; headset ``$headsetPid``; firmware $firmware.",
        "- **Turtle Beach's feature list:** <link to the Swarm II article>.",
        "- **Testers:** <Windows tester, Linux tester ($system)>, on <GitHub issue link>.",
        "- **Latest test build:** none yet.",
        "",
        "## Connection",
        "",
        "| System | Neap connects | How sure | Next |",
        "|---|---|---|---|",
        "| Windows | Unknown | Untried | Needs a Windows recording. |",
        "| Linux | Unknown | $(if ($osCol -eq 'Linux') { 'Seen' } else { 'Untried' }) | Confirm reads and writes in a test build. |",
        "",
        "## Features",
        "",
        "### Audio",
        "",
        "| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |",
        "|---|---|---|---|---|---|---|---|",
        "| Master volume | Unknown | Yes | Hidden | $($volumeState[0]) | $($volumeState[1]) | $($volumeState[2]) | Confirm which key mirrors system volume. |",
        "| Superhuman Hearing | Unknown | Unknown | Hidden | $($shhState[0]) | $($shhState[1]) | $($shhState[2]) | Confirm keys and ear test. |",
        "",
        "### Microphone",
        "",
        "| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |",
        "|---|---|---|---|---|---|---|---|",
        "| Microphone mute and level | Unknown | Yes | Hidden | $($micState[0]) | $($micState[1]) | $($micState[2]) | Confirm mute switch and level. |",
        "",
        "### Equaliser",
        "",
        "| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |",
        "|---|---|---|---|---|---|---|---|",
        "| Game equaliser | Unknown | Yes | Hidden | $($eqState[0]) | $($eqState[1]) | $($eqState[2]) | Confirm presets and bands. |",
        "| Mic equaliser | Unknown | Yes | Hidden | $($micEqState[0]) | $($micEqState[1]) | $($micEqState[2]) | Confirm presets and bands. |",
        "",
        "### Additional settings",
        "",
        "| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |",
        "|---|---|---|---|---|---|---|---|",
        "| Battery level | Unknown | Yes | Hidden | $($batteryState[0]) | $($batteryState[1]) | $($batteryState[2]) | Confirm battery percentage. |",
        "| Auto shut-off | Unknown | Yes | Hidden | $($shutoffState[0]) | $($shutoffState[1]) | $($shutoffState[2]) | Confirm values. |",
        "",
        "## Problems",
        "",
        "| Problem | Found in | Status | Next |",
        "|---|---|---|---|",
        "",
        "## Next",
        "",
        "- [ ] Confirm the Swarm II feature list for $ModelName.",
        "- [ ] Resolve unnamed keys ($($unnamed.Count) seen) and unanswered groups ($($unread.Count) listed).",
        "- [ ] Add model behind ``TestBuildOnly = true`` and publish a four-number test build.",
        "",
        "## Evidence",
        "",
        "- $date — Recording from $app on ${system}: $($values.Count) values read ($($unnamed.Count) unnamed), $($unread.Count) unread items."
    ) -join $nl

    $parent = Split-Path -Parent $WriteTracker
    if ($parent -and -not (Test-Path -LiteralPath $parent)) {
        New-Item -ItemType Directory -Force -Path $parent | Out-Null
    }
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($WriteTracker, $md + $nl, $utf8NoBom)
    Write-Host ''
    Write-Host "Draft tracker written to $WriteTracker"
}
