<#
.SYNOPSIS
Thin Windows wrapper forwarding to tools\analyse-recording.py.

.DESCRIPTION
Keeps the original PowerShell parameter names for callers on Windows while
sharing one implementation in tools\analyse-recording.py.

.PARAMETER Path
Path to a Neap recording (.txt) file.

.PARAMETER WriteTracker
Optional path where a draft headset tracker markdown file will be written.

.PARAMETER ModelName
Optional headset model name for the draft tracker.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Path,
    [string]$WriteTracker = '',
    [string]$ModelName = ''
)

$py = Get-Command python3 -ErrorAction SilentlyContinue
if (-not $py) { $py = Get-Command python -ErrorAction SilentlyContinue }
if (-not $py) { throw 'python3 or python is required to run tools\analyse-recording.py' }

$script = Join-Path $PSScriptRoot 'analyse-recording.py'
$pyArgs = @($script, $Path)
if ($WriteTracker) { $pyArgs += @('--write-tracker', $WriteTracker) }
if ($ModelName) { $pyArgs += @('--model-name', $ModelName) }

& $py.Source @pyArgs
exit $LASTEXITCODE
