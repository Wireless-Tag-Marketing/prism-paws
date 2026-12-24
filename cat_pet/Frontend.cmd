@echo off
setlocal
cd /d "%~dp0KuroCat" || exit /b 1
where.exe node.exe >nul 2>nul || goto missing
where.exe npm.cmd >nul 2>nul || goto missing
if /i "%~1"=="ci" goto install
if /i "%~1"=="build" goto build
if /i "%~1"=="dev" goto dev
if "%~1"=="" goto dev
echo Usage: Frontend.cmd [ci ^| build ^| dev]
exit /b 1

:install
call npm.cmd ci --ignore-scripts --no-audit --no-fund
exit /b %errorlevel%

:build
call npm.cmd run build
exit /b %errorlevel%

:dev
call npm.cmd run dev -- --host 127.0.0.1
exit /b %errorlevel%

:missing
echo Install Node.js and npm and reopen the terminal.
exit /b 1
