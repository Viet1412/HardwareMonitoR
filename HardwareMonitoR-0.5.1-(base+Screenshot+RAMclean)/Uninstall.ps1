# HardwareMonitoR - the one remove-everything function. Windows PowerShell 5.1.
# Exit codes: 0 done or "Nothing remains."; 1 cancelled or failed; 2 refused.
param(
    [string]$Root = $PSScriptRoot,
    [string]$TempDir = $env:TEMP,
    [string]$DesktopDir = [Environment]::GetFolderPath('Desktop'),
    [string]$ProfileDir = $env:USERPROFILE,
    [switch]$Yes,
    [switch]$SaveBackup,
    [switch]$NoProcessStop,
    [switch]$WaitHelper,
    [switch]$NoElevate,
    [string]$SchtasksExe = 'schtasks.exe',
    [string]$ScExe = 'sc.exe',
    [string]$WingetExe = 'winget.exe'
)
$ErrorActionPreference = 'Stop'

function Test-Admin {
    $id = [System.Security.Principal.WindowsIdentity]::GetCurrent()
    return (New-Object System.Security.Principal.WindowsPrincipal($id)).IsInRole([System.Security.Principal.WindowsBuiltInRole]::Administrator)
}

# Runs a program without letting its messages or exit code stop this script.
function Invoke-Native([string]$exe, [string[]]$arguments) {
    $old = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & $exe @arguments 2>&1 | Out-Null } finally { $ErrorActionPreference = $old }
}

function Quote-Arg([string]$s) {
    if ($null -eq $s) { $s = '' }
    return '"' + $s.TrimEnd('\') + '"'
}

# 1 Guards
$full = [System.IO.Path]::GetFullPath($Root)
$pathRoot = [System.IO.Path]::GetPathRoot($full)
$isDriveRoot = ($full.TrimEnd('\') -ieq $pathRoot.TrimEnd('\'))
$Root = $full.TrimEnd('\')
$refuse = $isDriveRoot
if (-not $refuse -and $ProfileDir) {
    $prof = [System.IO.Path]::GetFullPath($ProfileDir).TrimEnd('\')
    if ($prof -ieq $Root -or $prof.StartsWith($Root + '\', [System.StringComparison]::OrdinalIgnoreCase)) { $refuse = $true }
}
if ($refuse) {
    Write-Host 'Refused: not a HardwareMonitoR folder.'
    exit 2
}
if (-not (Test-Path -LiteralPath $Root)) {
    Write-Host 'Nothing remains.'
    exit 0
}
if (-not (Test-Path -LiteralPath (Join-Path $Root 'app-root.marker'))) {
    Write-Host ('Refused: app-root.marker not found in ' + $Root + '.')
    exit 2
}

$dataDir = Join-Path $Root 'data'
$presetsDir = Join-Path $dataDir 'presets'
$settingsFile = Join-Path $dataDir 'settings.json'

# User data worth a copy: settings and presets.
$hasData = $false
if (Test-Path -LiteralPath $settingsFile) { $hasData = $true }
if (-not $hasData -and (Test-Path -LiteralPath $presetsDir)) {
    $firstPreset = Get-ChildItem -LiteralPath $presetsDir -Filter '*.json' -File -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($firstPreset) { $hasData = $true }
}

# The ledger lists everything this app changed outside its own folder.
$ledgerFile = Join-Path $dataDir 'footprint-ledger.json'
$entries = @()
if (Test-Path -LiteralPath $ledgerFile) {
    try {
        $j = Get-Content -LiteralPath $ledgerFile -Raw | ConvertFrom-Json
        if ($j -and $j.entries) { $entries = @($j.entries) }
    } catch {
        $entries = @()
    }
}
$needsAdmin = $false
$serviceNames = @()
foreach ($e in $entries) {
    $k = [string]$e.kind
    if ($k -eq 'scheduled-task' -or $k -eq 'service' -or $k -eq 'acl' -or $k -eq 'package') { $needsAdmin = $true }
    if ($k -eq 'service' -and ([string]$e.name) -match '^[A-Za-z0-9_.-]{1,80}$') { $serviceNames += [string]$e.name }
}
$hasTask = (@($entries | Where-Object { $_.kind -eq 'scheduled-task' -and $_.name -eq 'HardwareMonitoR' })).Count -gt 0
$hasAcl = (@($entries | Where-Object { $_.kind -eq 'acl' -and $_.path -eq 'bin' })).Count -gt 0
$hasPawnIo = (@($entries | Where-Object { $_.kind -eq 'package' -and $_.name -eq 'namazso.PawnIO' })).Count -gt 0

# 2 Confirmation
$doBackup = [bool]$SaveBackup
if (-not $Yes) {
    Write-Host 'This will delete:'
    Write-Host ('  - the HardwareMonitoR folder: ' + $Root)
    Write-Host ('  - your settings, presets and logs in ' + $dataDir)
    if ($hasTask) { Write-Host '  - the Windows scheduled task HardwareMonitoR' }
    if ($serviceNames.Count -gt 0) { Write-Host ('  - the driver services recorded by the sensor library: ' + ($serviceNames -join ', ')) }
    if ($hasPawnIo) { Write-Host '  - the PawnIO driver that HardwareMonitoR installed (other programs that use PawnIO would stop working)' }
    if ($hasAcl) { Write-Host '  - and it restores the old permissions of the bin folder' }
    if ($hasData -and -not $doBackup) {
        $b = Read-Host 'Save a copy of my data first? (y/N)'
        if ($b -ceq 'y' -or $b -ceq 'Y') { $doBackup = $true }
    }
    $a = Read-Host 'Remove everything? (y/N)'
    if (-not ($a -ceq 'y' -or $a -ceq 'Y')) {
        Write-Host 'Cancelled.'
        exit 1
    }
}

# 3 Backup (settings.json and presets only), done before any elevation
if ($doBackup -and $hasData) {
    $zip = $null
    try {
        Add-Type -AssemblyName System.IO.Compression
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $dest = Join-Path $DesktopDir 'HardwareMonitoR-data-backup.zip'
        if (Test-Path -LiteralPath $dest) {
            $dest = Join-Path $DesktopDir ('HardwareMonitoR-data-backup-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.zip')
        }
        $zip = [System.IO.Compression.ZipFile]::Open($dest, [System.IO.Compression.ZipArchiveMode]::Create)
        if (Test-Path -LiteralPath $settingsFile) {
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $settingsFile, 'settings.json')
        }
        if (Test-Path -LiteralPath $presetsDir) {
            foreach ($f in @(Get-ChildItem -LiteralPath $presetsDir -Filter '*.json' -File)) {
                if ($f.Name -match '^[A-Za-z0-9 _-]{1,40}\.json$') {
                    [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, ('presets/' + $f.Name))
                }
            }
        }
        $zip.Dispose()
        $zip = $null
        Write-Host ('Saved a copy of your data to ' + $dest)
    } catch {
        if ($zip) { try { $zip.Dispose() } catch { } }
        Write-Host 'Could not save the backup. Nothing was removed.'
        exit 1
    }
}

# Elevation: one prompt, only when the ledger lists a task, a service, a package or a permission change.
if ($needsAdmin -and -not $NoElevate -and -not (Test-Admin)) {
    $relaunch = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Quote-Arg $PSCommandPath),
        '-Root', (Quote-Arg $Root), '-TempDir', (Quote-Arg $TempDir), '-DesktopDir', (Quote-Arg $DesktopDir),
        '-ProfileDir', (Quote-Arg $ProfileDir), '-SchtasksExe', (Quote-Arg $SchtasksExe), '-ScExe', (Quote-Arg $ScExe), '-WingetExe', (Quote-Arg $WingetExe), '-Yes')
    if ($NoProcessStop) { $relaunch += '-NoProcessStop' }
    if ($WaitHelper) { $relaunch += '-WaitHelper' }
    try {
        $child = Start-Process -FilePath 'powershell.exe' -ArgumentList $relaunch -Verb RunAs -Wait -PassThru
        exit $child.ExitCode
    } catch {
        Write-Host 'Administrator permission was not given. Nothing was removed.'
        exit 1
    }
}

# 4 Stop HardwareMonitoR and build servers (before the ledger is reversed, so a driver in use can be removed)
if (-not $NoProcessStop) {
    $dotnet = Join-Path $Root 'sdk\dotnet.exe'
    if (Test-Path -LiteralPath $dotnet) {
        try { & $dotnet 'build-server' 'shutdown' *> $null } catch { }
    }
    $prefix = $Root + '\'
    $procs = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
        try { $_.Path -and $_.Path.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase) } catch { $false }
    })
    foreach ($pr in $procs) { try { Stop-Process -Id $pr.Id -Force -ErrorAction SilentlyContinue } catch { } }
    $deadline = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $deadline) {
        $left = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
            try { $_.Path -and $_.Path.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase) } catch { $false }
        })
        if ($left.Count -eq 0) { break }
        Start-Sleep -Milliseconds 250
    }
}

# 5 Ledger reversal, newest entry first, only for entries read from the ledger file
if ($entries.Count -gt 0) {
    [array]::Reverse($entries)
    foreach ($e in $entries) {
        $name = [string]$e.name
        try {
            if ($e.kind -eq 'scheduled-task' -and $e.name -eq 'HardwareMonitoR') {
                Invoke-Native $SchtasksExe @('/delete', '/tn', $name, '/f')
            } elseif ($e.kind -eq 'service' -and $name -match '^[A-Za-z0-9_.-]{1,80}$') {
                Invoke-Native $ScExe @('stop', $name)
                Invoke-Native $ScExe @('delete', $name)
            } elseif ($e.kind -eq 'package' -and $e.name -eq 'namazso.PawnIO') {
                Invoke-Native $WingetExe @('uninstall', '--id', $name, '--exact', '--source', 'winget', '--silent', '--accept-source-agreements')
                if (Test-Path -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO') {
                    Write-Host 'PawnIO is still installed. Remove it in Windows Settings, Apps, if you want it gone.'
                }
            } elseif ($e.kind -eq 'acl' -and $e.path -eq 'bin') {
                $binDir = Join-Path $Root 'bin'
                $prior = [string]$e.prior
                if ($prior -and (Test-Path -LiteralPath $binDir)) {
                    $acl = Get-Acl -LiteralPath $binDir
                    $acl.SetSecurityDescriptorSddlForm($prior)
                    Set-Acl -LiteralPath $binDir -AclObject $acl
                }
            } else {
                Write-Host 'Skipped an unrecognised ledger entry.'
            }
        } catch {
            Write-Host ('Could not undo one change (' + $e.kind + ' ' + $name + '). It may already be gone.')
        }
    }
}

# 6 Delete data
try { Set-Location -LiteralPath $TempDir } catch { }
if (Test-Path -LiteralPath $dataDir) {
    try {
        Remove-Item -LiteralPath $dataDir -Recurse -Force
    } catch {
        Write-Host ('Could not delete data. Close programs using ' + $dataDir + ' and run Uninstall.cmd again.')
        exit 1
    }
}

# 7 A helper outside the folder removes it (Windows locks the folder of a running script)
$guid = [guid]::NewGuid().ToString('N')
$helper = Join-Path $TempDir ('hm-remove-' + $guid + '.ps1')
$q = $Root.Replace("'", "''")
$lines = @(
    "`$root = '$q'",
    "Write-Host 'Removing the HardwareMonitoR folder...'",
    "for (`$i = 0; `$i -lt 30; `$i++) {",
    "    if (-not (Test-Path -LiteralPath `$root)) { break }",
    "    try { Remove-Item -LiteralPath `$root -Recurse -Force -ErrorAction Stop } catch { Start-Sleep -Seconds 1 }",
    "}",
    "if (Test-Path -LiteralPath `$root) {",
    "    Write-Host ('Could not delete the folder. Delete this folder yourself: ' + `$root)",
    "    Read-Host 'Press Enter to close' | Out-Null",
    "}",
    "Remove-Item -LiteralPath `$PSCommandPath -Force -ErrorAction SilentlyContinue"
)
Set-Content -LiteralPath $helper -Value $lines -Encoding ASCII
$argList = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $helper + '"'))
if ($WaitHelper) {
    Start-Process -FilePath 'powershell.exe' -ArgumentList $argList -WorkingDirectory $TempDir -Wait
} else {
    Start-Process -FilePath 'powershell.exe' -ArgumentList $argList -WorkingDirectory $TempDir
}
Write-Host 'Removing the folder now.'
exit 0
