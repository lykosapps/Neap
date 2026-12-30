<#
.SYNOPSIS
Thin Windows wrapper forwarding to tools\which-checks.py.

.DESCRIPTION
Maps changed files to the cheapest Neap checks using the shared rules in
tools\which-checks.py.

.PARAMETER Since
Compare with this ref, such as main for a whole branch.
#>
param([string]$Since = '')

$py = Get-Command python3 -ErrorAction SilentlyContinue
if (-not $py) { $py = Get-Command python -ErrorAction SilentlyContinue }
if (-not $py) { throw 'python3 or python is required to run tools\which-checks.py' }

$script = Join-Path $PSScriptRoot 'which-checks.py'
$pyArgs = @($script, '--platform', 'windows')
if ($Since) { $pyArgs += @('--since', $Since) }

& $py.Source @pyArgs
exit $LASTEXITCODE
