@echo off
cd /d "%TEMP%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Uninstall.ps1" -Root "%~dp0."
pause
exit /b %ERRORLEVEL%
