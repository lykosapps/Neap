<#
.SYNOPSIS
Shared Windows PowerShell 5.1 helper that skips redundant win-x64 publishes
when the published output matches the current git HEAD and working-tree files.
#>

function Get-NeapBuildStamp {
    param([Parameter(Mandatory)][string]$Root)
    $head = (git -C $Root rev-parse HEAD 2>$null)
    if ($LASTEXITCODE -ne 0 -or -not $head) { $head = 'unknown' }
    $statusLines = @(git -C $Root status --porcelain -- src Directory.Build.props CHANGELOG.md global.json Neap.sln 2>$null)
    $parts = New-Object System.Collections.Generic.List[string]
    $parts.Add("head=$head")
    foreach ($line in ($statusLines | Sort-Object)) {
        $parts.Add($line)
        if ($line.Length -gt 3) {
            $rel = $line.Substring(3).Trim('"')
            $arrow = $rel.IndexOf(' -> ')
            if ($arrow -ge 0) { $rel = $rel.Substring($arrow + 4).Trim('"') }
            $full = Join-Path $Root $rel
            if (Test-Path -LiteralPath $full -PathType Leaf) {
                $info = Get-Item -LiteralPath $full
                $parts.Add("$rel|$($info.Length)|$($info.LastWriteTimeUtc.Ticks)")
            }
        }
    }
    $joined = [string]::Join("`n", $parts.ToArray())
    $bytes = [Text.Encoding]::UTF8.GetBytes($joined)
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $hash = ($sha.ComputeHash($bytes) | ForEach-Object { $_.ToString('x2') }) -join ''
    }
    finally {
        $sha.Dispose()
    }
    return $hash
}

function Test-NeapPublishCurrent {
    param([Parameter(Mandatory)][string]$Root)
    $pubDir = Join-Path $Root 'src\Neap.Desktop\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish'
    $dll = Join-Path $pubDir 'Neap.Desktop.dll'
    $stampFile = Join-Path $pubDir '.neap-publish-stamp'
    if (-not (Test-Path -LiteralPath $dll) -or -not (Test-Path -LiteralPath $stampFile)) {
        return $false
    }
    $saved = [IO.File]::ReadAllText($stampFile).Trim()
    $current = Get-NeapBuildStamp -Root $Root
    return ($saved -eq $current)
}

function Publish-NeapWin64 {
    param(
        [Parameter(Mandatory)][string]$Root,
        [switch]$Force
    )
    $pubDir = Join-Path $Root 'src\Neap.Desktop\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish'
    $stampFile = Join-Path $pubDir '.neap-publish-stamp'
    if (-not $Force -and (Test-NeapPublishCurrent -Root $Root)) {
        Write-Host 'ok    publish 0s (up to date)'
        return $true
    }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $output = dotnet publish (Join-Path $Root 'src\Neap.Desktop') -c Release -r win-x64 -f net10.0-windows10.0.19041.0 --self-contained --nologo -v:q 2>&1
    if ($LASTEXITCODE -ne 0) {
        $output | ForEach-Object { Write-Host $_ }
        Write-Host ("FAIL  publish failed after {0:0}s" -f $clock.Elapsed.TotalSeconds)
        return $false
    }
    $stamp = Get-NeapBuildStamp -Root $Root
    [IO.File]::WriteAllText($stampFile, $stamp + "`n")
    Write-Host ("ok    publish {0:0}s" -f $clock.Elapsed.TotalSeconds)
    return $true
}
