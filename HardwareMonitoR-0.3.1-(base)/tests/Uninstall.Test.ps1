# HardwareMonitoR - test of Uninstall.ps1 with a temp folder and stub programs. Windows PowerShell 5.1.
# Prints PASS, FAIL or SKIP per case. Exit 0 when nothing failed (or on non-Windows), else 1.
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') {
    Write-Host 'SKIP Uninstall tests (not Windows)'
    exit 0
}
$repo = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$script = Join-Path $repo 'Uninstall.ps1'
$failed = 0

function Report([string]$name, [bool]$ok, [string]$detail) {
    if ($ok) { Write-Host ('PASS ' + $name) }
    else { Write-Host ('FAIL ' + $name + ' ' + $detail); $script:failed++ }
}

function Run-Uninstall([string[]]$extra, [string[]]$answers) {
    $a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $script) + $extra
    $ErrorActionPreference = 'Continue'
    if ($answers) { $out = $answers | & powershell.exe @a 2>&1 | Out-String }
    else { $out = & powershell.exe @a 2>&1 | Out-String }
    return @{ Code = $LASTEXITCODE; Out = $out }
}

function New-Fixture {
    $parent = Join-Path ([System.IO.Path]::GetTempPath()) ('hm-un-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $parent | Out-Null
    $desktop = Join-Path $parent 'Desktop'
    $temp = Join-Path $parent 'Temp'
    $stubs = Join-Path $parent 'stubs'
    New-Item -ItemType Directory -Path $desktop, $temp, $stubs | Out-Null
    $log = Join-Path $stubs 'calls.log'
    Set-Content -LiteralPath (Join-Path $stubs 'schtasks-stub.cmd') -Value @('@echo off', ('echo %*>>"' + $log + '"')) -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $stubs 'sc-stub.cmd') -Value @('@echo off', ('echo %*>>"' + $log + '"')) -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $stubs 'winget-stub.cmd') -Value @('@echo off', ('echo %*>>"' + $log + '"')) -Encoding ASCII
    $before = @(Get-ChildItem -LiteralPath $parent | ForEach-Object { $_.Name } | Sort-Object)
    $root = Join-Path $parent 'HardwareMonitoR'
    New-Item -ItemType Directory -Path (Join-Path $root 'data\presets'), (Join-Path $root 'bin') | Out-Null
    Set-Content -LiteralPath (Join-Path $root 'app-root.marker') -Value '' -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $root 'data\settings.json') -Value '{}' -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $root 'data\presets\a.json') -Value '{"version":1}' -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $root 'bin\x.txt') -Value 'x' -Encoding ASCII
    $sddl = (Get-Acl -LiteralPath (Join-Path $root 'bin')).GetSecurityDescriptorSddlForm('Access')
    $ledger = @{ version = 1; entries = @(
        @{ kind = 'acl'; path = 'bin'; name = 'bin'; hadPrior = $true; prior = $sddl },
        @{ kind = 'scheduled-task'; path = '\'; name = 'HardwareMonitoR'; hadPrior = $false; prior = $null },
        @{ kind = 'service'; path = ''; name = 'FakeDrv'; hadPrior = $false; prior = $null },
        @{ kind = 'service'; path = ''; name = '../bad name'; hadPrior = $false; prior = $null },
        @{ kind = 'package'; path = 'winget'; name = 'namazso.PawnIO'; hadPrior = $false; prior = $null },
        @{ kind = 'package'; path = 'winget'; name = 'other.Package'; hadPrior = $false; prior = $null }
    ) }
    Set-Content -LiteralPath (Join-Path $root 'data\footprint-ledger.json') -Value ($ledger | ConvertTo-Json -Depth 6) -Encoding ASCII
    return @{ Parent = $parent; Root = $root; Desktop = $desktop; Temp = $temp; Stubs = $stubs; Log = $log; Before = $before }
}

function Common-Args($f) {
    return @('-Root', $f.Root, '-TempDir', $f.Temp, '-DesktopDir', $f.Desktop, '-ProfileDir', (Join-Path $f.Parent 'profile'),
        '-NoProcessStop', '-NoElevate',
        '-SchtasksExe', (Join-Path $f.Stubs 'schtasks-stub.cmd'), '-ScExe', (Join-Path $f.Stubs 'sc-stub.cmd'),
        '-WingetExe', (Join-Path $f.Stubs 'winget-stub.cmd'))
}

# U001_FullRun
$f = New-Fixture
$r = Run-Uninstall ((Common-Args $f) + @('-Yes', '-SaveBackup', '-WaitHelper')) $null
$ok = ($r.Code -eq 0) -and -not (Test-Path -LiteralPath $f.Root)
$detail = 'exit=' + $r.Code + ' rootExists=' + (Test-Path -LiteralPath $f.Root)
$calls = @()
if (Test-Path -LiteralPath $f.Log) { $calls = @(Get-Content -LiteralPath $f.Log | ForEach-Object { $_.Trim() }) }
$want = @('uninstall --id namazso.PawnIO --exact --source winget --silent --accept-source-agreements', 'stop FakeDrv', 'delete FakeDrv', '/delete /tn HardwareMonitoR /f')
if (($calls -join '|') -ne ($want -join '|')) { $ok = $false; $detail += ' calls=' + ($calls -join '|') }
$zipPath = Join-Path $f.Desktop 'HardwareMonitoR-data-backup.zip'
if (-not (Test-Path -LiteralPath $zipPath)) { $ok = $false; $detail += ' no-zip' }
else {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
    $names = @($z.Entries | ForEach-Object { $_.FullName } | Sort-Object)
    $z.Dispose()
    if (($names -join '|') -ne 'presets/a.json|settings.json') { $ok = $false; $detail += ' zip=' + ($names -join '|') }
}
if (@(Get-ChildItem -LiteralPath $f.Temp -Filter 'hm-remove-*.ps1' -ErrorAction SilentlyContinue).Count -gt 0) { $ok = $false; $detail += ' helper-left' }
$after = @(Get-ChildItem -LiteralPath $f.Parent | ForEach-Object { $_.Name } | Sort-Object)
if (($after -join '|') -ne ($f.Before -join '|')) { $ok = $false; $detail += ' listing=' + ($after -join '|') }
Report 'U001_FullRun' $ok $detail
$parentFull = $f.Parent
$rootFull = $f.Root

# U001_SecondRun
$g = @{ Root = $rootFull; Temp = $f.Temp; Desktop = $f.Desktop; Parent = $parentFull; Stubs = $f.Stubs }
$r2 = Run-Uninstall (Common-Args $g) $null
Report 'U001_SecondRun' (($r2.Code -eq 0) -and ($r2.Out -like '*Nothing remains.*')) ('exit=' + $r2.Code + ' out=' + $r2.Out)
Remove-Item -LiteralPath $parentFull -Recurse -Force -ErrorAction SilentlyContinue

# U001_Refusals
$f2 = New-Fixture
$driveRoot = [System.IO.Path]::GetPathRoot($f2.Parent)
$r3 = Run-Uninstall @('-Root', $driveRoot, '-TempDir', $f2.Temp, '-DesktopDir', $f2.Desktop, '-NoProcessStop', '-NoElevate', '-Yes') $null
$noMarker = Join-Path $f2.Parent 'nomarker'
New-Item -ItemType Directory -Path $noMarker | Out-Null
$r4 = Run-Uninstall @('-Root', $noMarker, '-TempDir', $f2.Temp, '-DesktopDir', $f2.Desktop, '-NoProcessStop', '-NoElevate', '-Yes') $null
Report 'U001_Refusals' (($r3.Code -eq 2) -and ($r4.Code -eq 2) -and (Test-Path -LiteralPath $noMarker)) ('drive=' + $r3.Code + ' nomarker=' + $r4.Code)

# U001_Cancel (first answer: backup question, second: remove question)
$r5 = Run-Uninstall (Common-Args $f2) @('n', 'n')
Report 'U001_Cancel' (($r5.Code -eq 1) -and (Test-Path -LiteralPath $f2.Root)) ('exit=' + $r5.Code)
Remove-Item -LiteralPath $f2.Parent -Recurse -Force -ErrorAction SilentlyContinue

if ($failed -gt 0) { exit 1 }
exit 0
