@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "framework=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "logo="
if exist "wireless-tag.png" set "logo=/resource:wireless-tag.png,PetLink.WirelessTag.png"
"%framework%\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /win32manifest:app.manifest /out:PetLink.exe /reference:System.dll /reference:System.Core.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll %logo% Protocol.cs Transport.cs DisplayMode.cs Discovery.cs Preferences.cs NearbyWifi.cs Controls.cs RateChart.cs Choices.cs PrismUI.cs MainForm.cs
if errorlevel 1 goto failed
start "" /wait "PetLink.exe" --self-test
if errorlevel 1 goto failed
echo PetLink.exe built. Self-tests passed.
popd
exit /b 0
:failed
popd
exit /b 1
