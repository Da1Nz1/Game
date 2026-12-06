@echo off
chcp 65001 >nul
rem Claude review: build + full acceptance run + UI screenshots. Logs go to scripts\logs.
cd /d "%~dp0\.."
if not exist "scripts\logs" mkdir "scripts\logs"
echo [%date% %time%] start > "scripts\logs\status.txt"
powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\test.ps1" -Configuration Release > "scripts\logs\build_and_test.log" 2>&1
echo test-exit=%errorlevel% >> "scripts\logs\status.txt"
if exist "tests\DaoModManager.UiCapture\bin\Release\net9.0-windows\DaoModManager.UiCapture.exe" (
  "tests\DaoModManager.UiCapture\bin\Release\net9.0-windows\DaoModManager.UiCapture.exe" > "scripts\logs\uicapture.log" 2>&1
  echo uicapture-exit=%errorlevel% >> "scripts\logs\status.txt"
)
echo [%date% %time%] done >> "scripts\logs\status.txt"
