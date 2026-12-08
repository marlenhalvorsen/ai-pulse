# Set up repository skill discovery on Windows.
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') {
    throw 'This script creates Windows directory junctions.'
}

$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$canonical = Join-Path $root 'skills'
if (-not (Test-Path -LiteralPath $canonical -PathType Container)) {
    throw "Canonical skills directory is missing: $canonical"
}

foreach ($agent in '.agents', '.claude') {
    $parent = Join-Path $root $agent
    $parentItem = Get-Item -LiteralPath $parent -Force -ErrorAction SilentlyContinue
    if ($null -eq $parentItem) {
        New-Item -Path $parent -ItemType Directory | Out-Null
    }
    elseif (-not $parentItem.PSIsContainer -or ($parentItem.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a regular directory: $parent"
    }

    $path = Join-Path $parent 'skills'
    $existing = Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
    $backupName = $null
    if ($null -ne $existing) {
        if ($existing.LinkType -eq 'Junction' -and [string]$existing.Target -eq $canonical) {
            Write-Output "Already linked: $path"
            continue
        }

        if (-not $existing.PSIsContainer -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unexpected file or link at $path. Resolve it before running setup."
        }

        $backupName = 'skills.backup-' + [guid]::NewGuid().ToString('N')
        Rename-Item -LiteralPath $path -NewName $backupName
    }

    try {
        New-Item -Path $path -ItemType Junction -Target $canonical | Out-Null
    }
    catch {
        if ($backupName -and -not (Test-Path -LiteralPath $path)) {
            Rename-Item -LiteralPath (Join-Path $parent $backupName) -NewName 'skills'
        }
        throw
    }

    Write-Output "Linked: $path -> $canonical"
    if ($backupName) {
        Write-Output "Previous directory preserved at $(Join-Path $parent $backupName)"
    }
}
