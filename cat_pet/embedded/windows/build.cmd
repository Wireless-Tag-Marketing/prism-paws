@echo off
setlocal
powershell.exe -NoProfile -File "%~dp0Build-Connection.ps1"
exit /b %errorlevel%
