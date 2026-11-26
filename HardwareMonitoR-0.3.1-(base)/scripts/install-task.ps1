# HardwareMonitoR - starts the app through its scheduled task, creating the task on first start. Windows PowerShell 5.1.
# The task runs the app with administrator rights without a prompt, which the hardware sensors need.
# It also checks for the PawnIO driver, which the CPU temperature, power and clock sensors need, and offers to install it.
param([Parameter(Mandatory = $true)][string]$Root)
$ErrorActionPreference = 'Stop'

function Test-Task {
    # schtasks writes an error text when the task does not exist. Under 'Stop', Windows PowerShell 5.1 turns that
    # text into a script error, so the check runs with 'Continue' and only the exit code is used.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & schtasks.exe /query /tn HardwareMonitoR 2>&1 | Out-Null
        return ($LASTEXITCODE -eq 0)
    }
    finally {
        $ErrorActionPreference = $previous
    }
}

function Test-PawnIO {
    # The PawnIO installer writes this uninstall entry. The 64-bit registry view is read on purpose, whatever the bitness
    # of this PowerShell. The app checks the same entry (DriverPackageStore).
    $hklm = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::LocalMachine, [Microsoft.Win32.RegistryView]::Registry64)
    try {
        $key = $hklm.OpenSubKey('SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO')
        if ($null -eq $key) { return $false }
        $key.Close()
        return $true
    }
    finally {
        $hklm.Close()
    }
}

try {
    $base = [System.IO.Path]::GetFullPath($Root).TrimEnd('\')
    $exe = Join-Path $base 'bin\HardwareMonitoR.exe'
    if (-not (Test-Path -LiteralPath $exe)) { throw 'The app is not built yet.' }

    # One elevated run does everything that needs administrator rights: the start task and the PawnIO driver.
    $setup = @()
    if (-not (Test-Task)) {
        Write-Host 'First start: Windows asks once for permission to create the start task.'
        $setup += '--install-task'
    }
    if (-not (Test-PawnIO)) {
        Write-Host 'The PawnIO driver is not installed. CPU temperature, power and clock sensors need it (pawnio.eu).'
        Write-Host 'It is installed with winget (package namazso.PawnIO). Uninstall.cmd removes it again.'
        $answer = ''
        try { $answer = Read-Host 'Install it now? (Y/N)' } catch { $answer = '' }
        if ($answer -ieq 'y') {
            $setup += '--install-driver'
        }
        else {
            Write-Host 'Skipped. CPU temperature will show no reading. Run Start.cmd again to install it.'
        }
    }
    if ($setup.Count -gt 0) {
        if ($setup -contains '--install-driver') { Write-Host 'Installing PawnIO. This can take a minute...' }
        try {
            Start-Process -FilePath $exe -ArgumentList $setup -Verb RunAs -Wait
        }
        catch {
            # The prompt was declined; nothing was set up. The checks below report what is still missing.
        }
        if ($setup -contains '--install-driver') {
            if (Test-PawnIO) {
                Write-Host 'PawnIO is installed. If CPU temperature still shows no reading, restart Windows once.'
            }
            else {
                Write-Host 'PawnIO was not installed. To install it yourself, run this in a terminal opened as administrator:'
                Write-Host '    winget install namazso.PawnIO'
            }
            try { Read-Host 'Press Enter to continue' | Out-Null } catch { }
        }
    }
    if (Test-Task) {
        & schtasks.exe /run /tn HardwareMonitoR | Out-Null
        exit 0
    }
    Write-Host 'Starting without administrator rights. Hardware sensors will be unavailable.'
    Start-Process -FilePath $exe
    exit 0
}
catch {
    Write-Host $_.Exception.Message
    exit 1
}
