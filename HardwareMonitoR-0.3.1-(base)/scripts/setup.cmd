@echo off
rem HardwareMonitoR setup. Called by Start.cmd and Check.cmd. Argument: sdk or build.
rem No setlocal on purpose: the NM_ variables must reach the caller. Nothing here needs administrator rights.
for %%I in ("%~dp0..") do set "NM_ROOT=%%~fI"
set "NM_TEMP_ORIG=%TEMP%"
set "NM_TMP_ORIG=%TMP%"
set "NM_MODE=%~1"

rem Build mode: if bin\HardwareMonitoR.exe already matches the source, start it without needing the SDK at all.
if /i not "%NM_MODE%"=="build" goto :sdkprompt
powershell -NoProfile -ExecutionPolicy Bypass -File "%NM_ROOT%\scripts\needs-build.ps1" -Root "%NM_ROOT%"
if not errorlevel 1 exit /b 0

:sdkprompt
if exist "%NM_ROOT%\sdk\dotnet.exe" goto :env
echo This will download the .NET SDK from Microsoft into this folder. The download is large and needs internet. Continue? (Y/N)
set "NM_ANS="
set /p NM_ANS=
if /i not "%NM_ANS%"=="Y" exit /b 1

:env
set "DOTNET_CLI_HOME=%NM_ROOT%\tmp\home"
set "NUGET_PACKAGES=%NM_ROOT%\tmp\nuget\packages"
set "NUGET_HTTP_CACHE_PATH=%NM_ROOT%\tmp\nuget\http"
set "DOTNET_ROOT=%NM_ROOT%\sdk"
set "TEMP=%NM_ROOT%\tmp"
set "TMP=%NM_ROOT%\tmp"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1"
set "MSBUILDDISABLENODEREUSE=1"
mkdir "%NM_ROOT%\tmp\home" 2>nul
mkdir "%NM_ROOT%\tmp\nuget\packages" 2>nul
mkdir "%NM_ROOT%\tmp\nuget\http" 2>nul

if exist "%NM_ROOT%\sdk\dotnet.exe" goto :version
echo Downloading the .NET SDK. This can take several minutes...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12; $q=[char]34; $r=$env:NM_ROOT; $f=Join-Path $r 'tmp\dotnet-install.ps1'; Invoke-WebRequest -UseBasicParsing -TimeoutSec 60 -Uri 'https://dot.net/v1/dotnet-install.ps1' -OutFile $f; $p=Start-Process -FilePath 'powershell.exe' -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File',($q+$f+$q),'-Channel','LTS','-InstallDir',($q+(Join-Path $r 'sdk')+$q),'-NoPath' -PassThru -NoNewWindow; if(-not $p.WaitForExit(1800000)){ try{$p.Kill()}catch{}; exit 1 }; exit $p.ExitCode"
if errorlevel 1 goto :fail
if not exist "%NM_ROOT%\sdk\dotnet.exe" goto :fail

:version
cd /d "%NM_ROOT%"
powershell -NoProfile -Command "$w=[version](((Get-Content -Raw -LiteralPath (Join-Path $env:NM_ROOT 'global.json') | ConvertFrom-Json).sdk.version) -split '-')[0]; $h=[version]((& (Join-Path $env:NM_ROOT 'sdk\dotnet.exe') --version) -split '-')[0]; if ($h -ge $w) { exit 0 } else { exit 1 }"
if errorlevel 1 goto :mismatch
if /i not "%NM_MODE%"=="build" exit /b 0

echo Building HardwareMonitoR. This can take a few minutes the first time...
"%NM_ROOT%\sdk\dotnet.exe" publish "%NM_ROOT%\src\HardwareMonitoR.App" -c Release -r win-x64 --self-contained true -o "%NM_ROOT%\tmp\publish" -p:UseSharedCompilation=false
if errorlevel 1 goto :buildfail
powershell -NoProfile -ExecutionPolicy Bypass -File "%NM_ROOT%\scripts\deploy-bin.ps1" -Root "%NM_ROOT%"
if errorlevel 1 goto :buildfail
call "%NM_ROOT%\scripts\clean.cmd" leftovers
exit /b 0

:fail
set "TEMP=%NM_TEMP_ORIG%"
set "TMP=%NM_TMP_ORIG%"
cd /d "%NM_ROOT%"
rmdir /s /q "%NM_ROOT%\sdk" 2>nul
rmdir /s /q "%NM_ROOT%\tmp" 2>nul
echo Setup failed. Nothing was kept. Check the internet connection and run this again.
exit /b 1

:mismatch
echo The SDK in the sdk folder is older than global.json asks for. Delete the sdk folder and run this again.
exit /b 1

:buildfail
echo Build failed. See the messages above.
exit /b 1
