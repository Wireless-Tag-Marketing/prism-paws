@echo off
setlocal
cd /d "%~dp0" || exit /b 1
powershell.exe -NoProfile -Command "$session = [Diagnostics.Process]::GetCurrentProcess().SessionId; if (Get-Process -Name KuroCat -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session }) { exit 1 }; exit 0"
if errorlevel 1 (
    echo Exit the currently running KuroCat from its tray menu, then run Start-P4.cmd again.
    if not defined KUROCAT_PICKER_START pause
    exit /b 1
)
set "APPDATA=%~dp0.local"
set "WEBVIEW2_USER_DATA_FOLDER=%~dp0.local\WebView2"
if not exist ".local\kuro-cat-pet" mkdir ".local\kuro-cat-pet"
if not exist ".local\kuro-cat-pet\cats.json" copy /b "runtime\cats.json" ".local\kuro-cat-pet\" >nul || exit /b 1
if not exist ".local\kuro-cat-pet\settings.json" copy /b "runtime\defaults.json" ".local\kuro-cat-pet\settings.json" >nul || exit /b 1
start "" "%~dp0runtime\KuroCat.exe" --p4
exit /b %errorlevel%
