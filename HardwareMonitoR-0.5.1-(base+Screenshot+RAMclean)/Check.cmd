@echo off
cd /d "%~dp0"
call scripts\setup.cmd sdk || (echo FAIL & pause & exit /b 1)
sdk\dotnet.exe run --project tests\HardwareMonitoR.Tests -c Release || (echo FAIL & pause & exit /b 1)
powershell -NoProfile -ExecutionPolicy Bypass -File tests\Uninstall.Test.ps1 || (echo FAIL & pause & exit /b 1)
call scripts\clean.cmd leftovers
echo PASS
pause
exit /b 0
