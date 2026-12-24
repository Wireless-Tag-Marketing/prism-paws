@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "APPDATA=%~dp0.local"
set "WEBVIEW2_USER_DATA_FOLDER=%~dp0.local\WebView2"
if not exist "runtime\KuroCat.exe" goto missing
if not exist ".local\kuro-cat-pet" mkdir ".local\kuro-cat-pet"
if not exist ".local\kuro-cat-pet\cats.json" (
    copy /b "runtime\cats.json" ".local\kuro-cat-pet\cats.json" >nul || exit /b 1
)
if not exist ".local\kuro-cat-pet\settings.json" (
    copy /b "runtime\defaults.json" ".local\kuro-cat-pet\settings.json" >nul || exit /b 1
)
start "" "%~dp0runtime\KuroCat.exe"
exit /b %errorlevel%

:missing
echo Missing runtime\KuroCat.exe. See README.md for recovery.
pause
exit /b 1
