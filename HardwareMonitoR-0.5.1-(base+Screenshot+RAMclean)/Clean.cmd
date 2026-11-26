@echo off
cd /d "%~dp0"
call scripts\clean.cmd
pause
exit /b %ERRORLEVEL%
