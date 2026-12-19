@echo off
cd /d "%~dp0"
echo Closing any running Desktop Switcher...
taskkill /IM DesktopSwitcher.exe /F >nul 2>&1
echo Building...
dotnet publish -c Release -o dist
if errorlevel 1 (
    echo.
    echo BUILD FAILED. See the errors above.
    pause
    exit /b 1
)
echo.
echo Build OK. Launching...
start "" "%~dp0dist\DesktopSwitcher.exe"
