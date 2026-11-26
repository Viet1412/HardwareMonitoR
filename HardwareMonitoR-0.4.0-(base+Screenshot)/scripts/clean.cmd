@echo off
rem HardwareMonitoR clean-up. Called by Clean.cmd (asks first). Called by setup.cmd and Check.cmd with the word "leftovers" (quiet, no questions).
rem It deletes only the folders named in the two lists below. It never touches the app folder, your settings, or the source code.
setlocal EnableExtensions
for %%I in ("%~dp0..") do set "R=%%~fI"
if not exist "%R%\app-root.marker" goto :notroot
set "LEFT=src\HardwareMonitoR.App\obj src\HardwareMonitoR.App\bin src\HardwareMonitoR.Core\obj src\HardwareMonitoR.Core\bin tests\HardwareMonitoR.Tests\obj tests\HardwareMonitoR.Tests\bin"
set "TOOLS=sdk tmp"
set "ANY="
if /i "%~1"=="leftovers" goto :quiet

if not exist "%R%\bin\HardwareMonitoR.exe" goto :notbuilt
call :size "." ST
call :size "%LEFT%" S1
call :size "%TOOLS%" S2
echo.
echo HardwareMonitoR clean-up. Folder: %R%
echo Size now: %ST% MB
echo.
echo Always kept: the app, your settings and logs, the remove-everything files and the source code.
echo.
echo 1. Build leftovers: temporary build folders (%S1% MB).
echo    Safe to remove. They are created again when needed.
set "ANS="
set /p ANS=Remove them? (Y/N) 
if /i "%ANS%"=="Y" for %%D in (%LEFT%) do call :rm "%%D"
echo.
echo 2. Build tools: the sdk and tmp folders (%S2% MB).
echo    Only needed to rebuild after a code change, or to run Check.cmd. Start.cmd still starts the app without them.
echo    If you remove them and later change the code, the next build downloads them again (large, needs internet).
set "ANS="
set /p ANS=Remove them? (Y/N) 
if /i "%ANS%"=="Y" for %%D in (%TOOLS%) do call :rm "%%D"
echo.
call :size "." ST
echo Done. Size now: %ST% MB
exit /b 0

:quiet
for %%D in (%LEFT%) do call :rm "%%D"
if exist "%R%\tmp\dotnet-install.ps1" del /f /q "%R%\tmp\dotnet-install.ps1"
if defined ANY echo Removed build leftovers.
exit /b 0

:rm
if not exist "%R%\%~1" exit /b 0
rmdir /s /q "%R%\%~1"
set "ANY=1"
if exist "%R%\%~1" echo Could not remove %~1 completely. Close programs that use it and try again.
exit /b 0

:size
set "NM_LIST=%~1"
set "%~2=?"
for /f "usebackq" %%S in (`powershell -NoProfile -Command "$t=0; foreach($p in ($env:NM_LIST -split ' ')){ $f=Join-Path $env:R $p; if(Test-Path -LiteralPath $f){ Get-ChildItem -LiteralPath $f -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object { $t+=$_.Length } } }; [int]($t/1MB)"`) do set "%~2=%%S"
exit /b 0

:notroot
echo This is not a HardwareMonitoR folder. Nothing was removed.
exit /b 1

:notbuilt
echo The app is not built yet (bin\HardwareMonitoR.exe is missing). Run Start.cmd first. Nothing was removed.
exit /b 1
