@echo off
cd /d "%~dp0"
call scripts\setup.cmd build || (echo Start failed. & pause & exit /b 1)
set "TEMP=%NM_TEMP_ORIG%"
set "TMP=%NM_TMP_ORIG%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\install-task.ps1" -Root "%~dp0." || (echo Start failed. & pause & exit /b 1)
exit /b 0
