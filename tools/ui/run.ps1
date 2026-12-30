<#
.SYNOPSIS
Runs one of the screen checks in this folder against the published app in
pretend mode.

.DESCRIPTION
Publishes first when the build stamp is stale. If it is run from inside an
app package, it starts itself again outside it, where the screen is drawn and
pictures are not black, and follows the log as it grows. Logs and pictures go
in TestResults\ui.

Only one practice run of the app can be open at a time, so run one check at a
time.

.PARAMETER Check
The check to run: the name of a script in this folder, such as banner, or all
for every one of them.

.PARAMETER Parts
Which parts of the check to run, if it has parts. All by default.

.PARAMETER TimeoutSeconds
How long to follow the check before giving up on it.

.EXAMPLE
powershell -ExecutionPolicy Bypass -File tools\ui\run.ps1 all

.EXAMPLE
powershell -ExecutionPolicy Bypass -File tools\ui\run.ps1 banner

.EXAMPLE
powershell -ExecutionPolicy Bypass -File tools\ui\run.ps1 banner -Parts AB
#>
param(
    [Parameter(Mandatory, Position = 0)][string]$Check,
    [string]$Parts = '',
    [int]$TimeoutSeconds = 600,
    [switch]$Inside,
    [switch]$NoPublish,
    # Anything more, such as a check's own -Theme, is passed on to the check.
    [Parameter(ValueFromRemainingArguments)][string[]]$Rest = @()
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
. (Join-Path $root 'tools\publish-stamp.ps1')

# Publishes when the git-state build stamp differs from the last publish, so a
# check never runs against stale binaries and never republishes unchanged code.
function Publish-IfStale {
    if (-not (Publish-NeapWin64 -Root $root)) { throw 'the publish failed' }
}

# Every check, one after another. Publish once up front so each child skips it.
if ($Check -eq 'all') {
    if (-not $NoPublish) { Publish-IfStale }
    $worst = 0
    foreach ($name in 'banner', 'notes', 'settings', 'profiles', 'lists', 'mini', 'overlay', 'parametric-screen', 'parametric-presets', 'parametric-home', 'parametric-follow', 'parametric-on', 'firmware') {
        Write-Host "### $name"
        # A check that stops on an error fails, and the next one still runs.
        try { & $PSCommandPath $name -TimeoutSeconds $TimeoutSeconds -NoPublish; $code = $LASTEXITCODE }
        catch { Write-Host "  FAIL  $name stopped: $_" -ForegroundColor Red; $code = 1 }
        $worst = [Math]::Max($worst, $code)
    }
    exit $worst
}

$script = Join-Path $PSScriptRoot "$Check.ps1"
if (-not (Test-Path $script)) { throw "there is no check named $Check in tools\ui" }

Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class NeapRun {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern int GetCurrentPackageFullName(ref int length, StringBuilder name);
}
'@
function Test-InPackage { $length = 0; [NeapRun]::GetCurrentPackageFullName([ref]$length, $null) -ne 15700 }

# Run through pretend-quiet, a check is -Inside with nothing outside it having
# published, so it publishes here.
if ($Inside -and $env:NEAP_QUIET_DESKTOP -and -not $NoPublish) { Publish-IfStale }

if (-not $Inside) {
    if (-not $NoPublish) { Publish-IfStale }
    if (Test-InPackage) {
        $logs = Join-Path $root 'TestResults\ui'
        New-Item -ItemType Directory -Force -Path $logs | Out-Null
        $log = Join-Path $logs "$Check.txt"
        Remove-Item $log -ErrorAction SilentlyContinue
        $extra = $(if ($Parts) { " -Parts $Parts" } else { '' }) + $(if ($Rest.Count) { ' ' + ($Rest -join ' ') } else { '' })
        $command = 'cmd /c powershell -NoProfile -ExecutionPolicy Bypass -File "{0}" {1}{2} -Inside > "{3}" 2>&1' -f $PSCommandPath, $Check, $extra, $log
        $started = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $command }
        if ($started.ReturnValue -ne 0) { throw "could not start the check outside the package ($($started.ReturnValue))" }

        # Follow the log until the check says it has finished.
        $shown = 0; $code = $null
        $clock = [Diagnostics.Stopwatch]::StartNew()
        while ($clock.Elapsed.TotalSeconds -lt $TimeoutSeconds -and $null -eq $code) {
            Start-Sleep -Milliseconds 400
            if (-not (Test-Path $log)) { continue }
            $stream = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite')
            $text = (New-Object IO.StreamReader($stream)).ReadToEnd().TrimStart([char]0xFEFF)
            $stream.Dispose()
            if ($text.Length -gt $shown) { Write-Host -NoNewline $text.Substring($shown); $shown = $text.Length }
            if ($text -match '== finished, exit (\d+)') { $code = [int]$Matches[1] }
        }
        if ($null -eq $code) {
            Write-Host "the check had not finished after $TimeoutSeconds s; stopping it"
            # Only this folder's own run and the copies it built, never another
            # checkout's check or the person's own copy.
            Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -and $_.CommandLine.Contains($PSCommandPath) -and $_.CommandLine -match ' -Inside' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
            $built = Join-Path $root 'src'
            Get-CimInstance Win32_Process -Filter "Name='Neap.Desktop.exe'" | Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($built, [StringComparison]::OrdinalIgnoreCase) -and $_.CommandLine -match '--pretend' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
            exit 2
        }
        Write-Host "(log: $log)"
        exit $code
    }
}

try {
    $passed = @{}
    for ($i = 0; $i + 1 -lt $Rest.Count; $i += 2) { $passed[$Rest[$i].TrimStart('-')] = $Rest[$i + 1] }
    if ($Parts) { $passed['Parts'] = $Parts }
    & $script @passed
    $code = $LASTEXITCODE
}
catch {
    Write-Host "  FAIL  the check stopped: $_" -ForegroundColor Red
    # Where, as the calls that led there, since a shared helper is often the line that failed.
    foreach ($line in $_.ScriptStackTrace -split "`n") { Write-Host "        $line" }
    $code = 1
}
Write-Host "== finished, exit $code"
exit $code
