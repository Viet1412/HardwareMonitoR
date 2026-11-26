# HardwareMonitoR - copies the published build from tmp\publish into bin. Windows PowerShell 5.1.
# Called by scripts\setup.cmd. The bin folder is locked to administrators after the first start,
# so a rebuild may need one permission prompt (UAC).
param([Parameter(Mandatory = $true)][string]$Root)
$ErrorActionPreference = 'Stop'

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    return (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

try {
    $base = [System.IO.Path]::GetFullPath($Root).TrimEnd('\')
    $bin = Join-Path $base 'bin'
    $pub = Join-Path $base 'tmp\publish'
    if (-not (Test-Path -LiteralPath $pub)) { throw 'Nothing was published.' }
    if (-not (Test-Path -LiteralPath $bin)) { New-Item -ItemType Directory -Path $bin | Out-Null }

    $canWrite = $true
    $probe = Join-Path $bin '.w'
    try {
        New-Item -ItemType File -Path $probe -Force -ErrorAction Stop | Out-Null
        Remove-Item -LiteralPath $probe -Force -ErrorAction Stop
    }
    catch { $canWrite = $false }

    if (-not $canWrite) {
        if (Test-Admin) { throw 'The bin folder cannot be written.' }
        Write-Host 'Windows asks once for permission to update the app folder.'
        $q = [char]34
        $args2 = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ($q + $PSCommandPath + $q), '-Root', ($q + $base + $q))
        $p = Start-Process -FilePath 'powershell.exe' -ArgumentList $args2 -Verb RunAs -Wait -PassThru
        exit $p.ExitCode
    }

    & robocopy.exe $pub $bin /MIR /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw 'Copying the build failed.' }
    Remove-Item -LiteralPath $pub -Recurse -Force
    & (Join-Path $PSScriptRoot 'needs-build.ps1') -Root $base -Write
    exit 0
}
catch {
    Write-Host $_.Exception.Message
    exit 1
}
