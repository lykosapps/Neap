<#
.SYNOPSIS
Thin Windows wrapper forwarding to tools\release-check.py.

.DESCRIPTION
Keeps the original Windows command working while sharing one implementation
in tools\release-check.py. Any extra arguments are passed straight through.
#>
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Rest = @()
)

$py = Get-Command python3 -ErrorAction SilentlyContinue
if (-not $py) { $py = Get-Command python -ErrorAction SilentlyContinue }
if (-not $py) { throw 'python3 or python is required to run tools\release-check.py' }

$script = Join-Path $PSScriptRoot 'release-check.py'
& $py.Source $script @Rest
exit $LASTEXITCODE
