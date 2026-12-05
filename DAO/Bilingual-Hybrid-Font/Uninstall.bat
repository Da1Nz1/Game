@echo off
setlocal
chcp 65001 >nul
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Run.ps1" -Action uninstall
set "RESULT=%ERRORLEVEL%"
echo.
pause
exit /b %RESULT%
