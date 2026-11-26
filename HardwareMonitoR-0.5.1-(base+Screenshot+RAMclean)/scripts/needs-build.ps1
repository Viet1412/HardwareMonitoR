# HardwareMonitoR - decides whether bin\HardwareMonitoR.exe is up to date. Windows PowerShell 5.1.
# Called by scripts\setup.cmd. Without -Write: exit 0 = up to date (no SDK needed), exit 1 = build needed.
# With -Write: records the current source fingerprint in bin after a successful build.
# The fingerprint covers src (without obj and bin), Directory.Build.props and global.json.
# It uses file contents, not file dates, so unzipping a new version over an old folder is always noticed.
param(
    [Parameter(Mandatory = $true)][string]$Root,
    [switch]$Write
)
$ErrorActionPreference = 'Stop'

function Get-SourceHash([string]$Base) {
    # Judge obj and bin by the path below the app folder, so a parent folder called bin does not matter.
    $files = @(Get-ChildItem -LiteralPath (Join-Path $Base 'src') -Recurse -File |
        Where-Object { $_.FullName.Substring($Base.Length) -notmatch '\\(obj|bin)\\' })
    foreach ($n in 'Directory.Build.props', 'global.json') {
        $p = Join-Path $Base $n
        if (Test-Path -LiteralPath $p) { $files += Get-Item -LiteralPath $p }
    }
    $sb = New-Object System.Text.StringBuilder
    foreach ($f in ($files | Sort-Object FullName)) {
        $rel = $f.FullName.Substring($Base.Length)
        $h = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash
        [void]$sb.Append($rel).Append(':').Append($h).Append(';')
    }
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($sb.ToString())
    return [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '')
}

try {
    $base = [System.IO.Path]::GetFullPath($Root).TrimEnd('\')
    $stamp = Join-Path $base 'bin\build-source.hash'
    $now = Get-SourceHash $base
    if ($Write) {
        Set-Content -LiteralPath $stamp -Value $now -Encoding ASCII
        exit 0
    }
    if (-not (Test-Path -LiteralPath (Join-Path $base 'bin\HardwareMonitoR.exe'))) { exit 1 }
    if (-not (Test-Path -LiteralPath $stamp)) { exit 1 }
    $old = (Get-Content -Raw -LiteralPath $stamp).Trim()
    if ($old -eq $now) { exit 0 }
    exit 1
}
catch {
    if ($Write) { exit 0 }
    exit 1
}
