<#
.SYNOPSIS
Draws every page of the published app in pretend mode, in the dark, light and
high contrast themes, for a person to look over.

.DESCRIPTION
Each page is drawn by the app itself (--snapshot) into TestResults\ui as
looks-<theme>-<page>.png, with the window opened behind everything and
without taking the keyboard, so it can run while somebody uses the machine.
It needs no screen and no UI Automation, so it can run straight from a
non-interactive session. It checks only that each picture is made; whether a
page looks right is for the person reading the pictures. Publish first, or run
it through run.ps1, which publishes when the build stamp is stale.

.PARAMETER Parts
Which themes to draw: D dark, L light, H high contrast. All by default.

.PARAMETER Wait
Seconds to let each page settle before taking its picture. Eight by default.

.PARAMETER NoSheet
Skip stitching looks-contact-sheet.png.
#>
param(
    [string]$Parts = 'DLH',
    [int]$Wait = 8,
    [switch]$NoSheet
)

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$exe = Join-Path $root 'src\Neap.Desktop\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\Neap.Desktop.exe'
$out = Join-Path $root 'TestResults\ui'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$fails = 0
$made = @()

# "parametric" is the Equaliser page in its Parametric mode, turned on.
$pages = 'home', 'audio', 'equaliser', 'parametric', 'controls', 'profiles', 'device', 'settings'
$themes = @(
    @{ Part = 'D'; Name = 'dark'; Flags = @('--dark') }
    @{ Part = 'L'; Name = 'light'; Flags = @('--light') }
    @{ Part = 'H'; Name = 'contrast'; Flags = @('--dark', '--highcontrast') }
)
$chosenThemes = @($themes | Where-Object { $Parts.Contains($_.Part) })

foreach ($page in $pages) {
    Write-Host "== $page"
    $opens = if ($page -eq 'parametric') { @('--page', 'equaliser', '--parametric', '--wired') } else { @('--page', $page) }
    $runs = foreach ($theme in $chosenThemes) {
        $file = Join-Path $out "looks-$($theme.Name)-$page.png"
        Remove-Item $file -ErrorAction SilentlyContinue
        $env:NEAP_PRETEND_FOLDER = "PretendLooks-$page-$($theme.Name)"
        $arguments = @('--pretend', '--behind') + $opens + $theme.Flags + @('--wait', $Wait, '--snapshot', "`"$file`"")
        [pscustomobject]@{ Theme = $theme.Name; File = $file; Process = Start-Process $exe -ArgumentList $arguments -PassThru }
    }
    foreach ($run in $runs) {
        if (-not $run.Process.WaitForExit(90000)) {
            Stop-Process -Id $run.Process.Id -Force
            Write-Host "  FAIL  $($run.Theme) did not finish its picture"
            $fails++
            continue
        }
        if (Test-Path $run.File) { Write-Host "  ok    $($run.Theme)"; $made += $run.File }
        else { Write-Host "  FAIL  $($run.Theme) made no picture"; $fails++ }
    }
}

if (-not $NoSheet -and $made.Count -ge 2) {
    $py = Get-Command python3 -ErrorAction SilentlyContinue
    if (-not $py) { $py = Get-Command python -ErrorAction SilentlyContinue }
    if ($py) {
        $sheet = Join-Path $out 'looks-contact-sheet.png'
        $helper = Join-Path $PSScriptRoot 'contact-sheet.py'
        & $py.Source $helper @made --out $sheet
        if ($LASTEXITCODE -eq 0) { Write-Host "sheet $sheet" }
    }
}

Write-Host "$fails failures"
exit ([int]($fails -gt 0))
