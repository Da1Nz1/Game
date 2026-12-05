@echo off
setlocal
cd /d "%~dp0"
set "PY=py"
py --version >nul 2>&1
if not errorlevel 1 goto python_ok
set "PY=python"
python --version >nul 2>&1
if not errorlevel 1 goto python_ok
echo Python 3 not found. Install from https://www.python.org/downloads/windows/
goto failed
:python_ok
for %%F in (guiexport.erf fonts_en-us.gfx LXGWWenKai-Medium.ttf dao_hybrid_font_builder.py) do (
    if not exist "%%F" (
        echo Missing file: %%F
        goto failed
    )
)
if exist "hybrid_output\fonts_en-us.gfx" (
    echo Output already exists. Rename or back up hybrid_output first.
    goto failed
)
%PY% -c "import fontTools" >nul 2>&1
if not errorlevel 1 goto build
choice /C YN /M "Install fonttools from PyPI using pip"
if errorlevel 2 goto failed
%PY% -m pip install fonttools
if errorlevel 1 goto failed
:build
%PY% dao_hybrid_font_builder.py guiexport.erf fonts_en-us.gfx LXGWWenKai-Medium.ttf
if errorlevel 1 goto failed
echo.
echo Success. See hybrid_output\fonts_en-us.gfx
echo Back up your installed 3DM font before replacing it. No game files were changed.
pause
exit /b 0
:failed
echo.
echo Build not completed. See README.md for help.
pause
exit /b 1
