# HardwareMonitoR - downloads the .NET SDK into <Root>\sdk and shows progress. Windows PowerShell 5.1.
# Called by scripts\setup.cmd. Exit 0 = SDK installed, 1 = failed or timed out. setup.cmd has already pointed TEMP and TMP to <Root>\tmp.
# While it waits it rewrites one line every 2 seconds: the elapsed time and the MB received so far (the size of the files in tmp, apart
# from the installer script and its log). If the installer keeps its download somewhere else, the MB part is simply not shown.
param([Parameter(Mandatory = $true)][string]$Root)
$ErrorActionPreference = 'Stop'

$tmp = Join-Path $Root 'tmp'
$sdk = Join-Path $Root 'sdk'
$installer = Join-Path $tmp 'dotnet-install.ps1'
$outLog = Join-Path $tmp 'sdk-install.out.log'
$errLog = Join-Path $tmp 'sdk-install.err.log'
$skip = @('dotnet-install.ps1', 'sdk-install.out.log', 'sdk-install.err.log')
$limitMinutes = 30

function Get-ReceivedMb {
    $sum = (Get-ChildItem -LiteralPath $tmp -Recurse -File -ErrorAction SilentlyContinue |
        Where-Object { $skip -notcontains $_.Name } | Measure-Object -Property Length -Sum).Sum
    if ($null -eq $sum) { return 0 }
    return [int][Math]::Floor($sum / 1MB)
}

function Show-LogTail {
    foreach ($f in $outLog, $errLog) {
        if (Test-Path -LiteralPath $f) { Get-Content -LiteralPath $f -Tail 5 | ForEach-Object { Write-Host $_ } }
    }
}

try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Write-Host 'Getting the .NET installer script...'
    Invoke-WebRequest -UseBasicParsing -TimeoutSec 60 -Uri 'https://dot.net/v1/dotnet-install.ps1' -OutFile $installer

    $q = [char]34
    $p = Start-Process -FilePath 'powershell.exe' -PassThru -NoNewWindow `
        -RedirectStandardOutput $outLog -RedirectStandardError $errLog `
        -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ($q + $installer + $q), '-Channel', 'LTS', '-InstallDir', ($q + $sdk + $q), '-NoPath'
    $null = $p.Handle

    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (-not $p.WaitForExit(2000)) {
        if ($watch.Elapsed.TotalMinutes -ge $limitMinutes) {
            try { $p.Kill() } catch { }
            [Console]::WriteLine()
            Write-Host 'The download took longer than 30 minutes and was stopped.'
            exit 1
        }
        $text = 'Downloading the .NET SDK... {0:mm\:ss} elapsed' -f $watch.Elapsed
        $mb = Get-ReceivedMb
        if ($mb -gt 0) { $text += ', {0} MB received' -f $mb }
        [Console]::Write("`r" + $text.PadRight(72))
    }
    $p.WaitForExit()
    [Console]::WriteLine()
    if ($p.ExitCode -ne 0) {
        Show-LogTail
        exit 1
    }
    exit 0
}
catch {
    [Console]::WriteLine()
    Write-Host ('Download failed: ' + $_.Exception.Message)
    exit 1
}
