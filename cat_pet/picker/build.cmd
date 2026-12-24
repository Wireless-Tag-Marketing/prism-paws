@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
"%fx%\csc.exe" /nologo /lib:"%fx%\WPF" /codepage:65001 @build.rsp
set "rc=%errorlevel%"
popd
exit /b %rc%
