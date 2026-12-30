<#
.SYNOPSIS
Builds, tests, checks formatting and publishes, and ends with one line
saying whether the change is ready to look at.

.DESCRIPTION
The code check for every change. It stops at the first step that fails and
shows that step's output; a step that passes shows only its time. Formatting
is checked for whitespace here, since the build already holds every analyzer
rule as an error; the full format check runs before a push.

.PARAMETER NoPublish
Skip the publish, for a change that no screen check will run against.

.PARAMETER Fast
Incremental check: skips publish unless -Publish is also passed, optionally
filters tests with -Filter, and checks whitespace on changed .cs files only.

.PARAMETER Filter
Optional xUnit test class filter used with -Fast (for example AudioAutoSwitchTests).

.PARAMETER Publish
Include the publish step even when -Fast is passed.

.EXAMPLE
powershell -ExecutionPolicy Bypass -File tools\check.ps1

.EXAMPLE
powershell -ExecutionPolicy Bypass -File tools\check.ps1 -Fast -Filter AudioAutoSwitchTests
#>
param(
    [switch]$NoPublish,
    [switch]$Fast,
    [Parameter(Position = 0)][string]$Filter = '',
    [switch]$Publish
)
$root = Split-Path $PSScriptRoot -Parent
$solution = Join-Path $root 'Neap.sln'
. (Join-Path $PSScriptRoot 'publish-stamp.ps1')

function Test-CanSkipRestore {
    $assets = @(
        (Join-Path $root 'src\Neap.Core\obj\project.assets.json'),
        (Join-Path $root 'src\Neap.Services\obj\project.assets.json'),
        (Join-Path $root 'src\Neap.Desktop\obj\project.assets.json'),
        (Join-Path $root 'src\Neap.Probe\obj\project.assets.json'),
        (Join-Path $root 'src\Neap.WinRt\obj\project.assets.json'),
        (Join-Path $root 'tests\Neap.Core.Tests\obj\project.assets.json')
    )
    $oldest = [DateTime]::MaxValue
    foreach ($a in $assets) {
        if (-not (Test-Path -LiteralPath $a)) { return $false }
        $t = (Get-Item -LiteralPath $a).LastWriteTimeUtc
        if ($t -lt $oldest) { $oldest = $t }
    }
    $meta = @((Join-Path $root 'Directory.Build.props'), (Join-Path $root 'global.json'), $solution)
    $meta += @(Get-ChildItem (Join-Path $root 'src'), (Join-Path $root 'tests') -Recurse -Filter '*.csproj' -File | ForEach-Object { $_.FullName })
    foreach ($m in $meta) {
        if ((Test-Path -LiteralPath $m) -and (Get-Item -LiteralPath $m).LastWriteTimeUtc -gt $oldest) { return $false }
    }
    return $true
}

$total = [Diagnostics.Stopwatch]::StartNew()

function Run-Step([string]$Name, [scriptblock]$Action) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $output = & $Action 2>&1
    if ($LASTEXITCODE -ne 0) {
        $output | ForEach-Object { Write-Host $_ }
        Write-Host ("FAIL  {0} failed after {1:0}s" -f $Name, $clock.Elapsed.TotalSeconds)
        exit 1
    }
    Write-Host ("ok    {0} {1:0}s" -f $Name, $clock.Elapsed.TotalSeconds)
}

Run-Step 'build' {
    if (Test-CanSkipRestore) {
        $out = dotnet build $solution -c Release --no-restore --nologo -v:q 2>&1
        if ($LASTEXITCODE -eq 0) { return $out }
        if (($out -join "`n") -match 'NETSDK1004') {
            return (dotnet build $solution -c Release --nologo -v:q 2>&1)
        }
        return $out
    }
    dotnet build $solution -c Release --nologo -v:q 2>&1
}

Run-Step 'tests' {
    $proj = Join-Path $root 'tests\Neap.Core.Tests'
    if ($Fast -and $Filter) {
        $pattern = $Filter
        if ($pattern -notmatch '[*.]') { $pattern = "*$pattern*" }
        dotnet test --project $proj -c Release --no-build -- --filter-class $pattern
    }
    else {
        dotnet test --project $proj -c Release --no-build
    }
}

if ($Fast) {
    $changedCs = @(@(git -C $root diff --name-only HEAD -- '*.cs' 2>$null) + @(git -C $root ls-files --others --exclude-standard -- '*.cs' 2>$null) |
        Where-Object { $_ -and (Test-Path -LiteralPath (Join-Path $root $_)) } |
        Sort-Object -Unique)
    if ($changedCs.Count -eq 0) {
        Write-Host 'ok    format 0s (no changed .cs files)'
    }
    else {
        Run-Step 'format' {
            Push-Location $root
            try { dotnet format whitespace --folder --verify-no-changes --include @changedCs }
            finally { Pop-Location }
        }
    }
}
else {
    Run-Step 'format' { dotnet format whitespace $solution --verify-no-changes --no-restore }
}

$shouldPublish = (-not $NoPublish) -and ((-not $Fast) -or $Publish)
if ($shouldPublish) {
    if (-not (Publish-NeapWin64 -Root $root)) { exit 1 }
}

Write-Host ("ok    ready in {0:0}s" -f $total.Elapsed.TotalSeconds)
