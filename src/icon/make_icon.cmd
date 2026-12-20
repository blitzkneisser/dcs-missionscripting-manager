@echo off
rem Redraws ..\..\app.ico (and icon_preview.png). Only needed when the icon should change.
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
cd /d "%~dp0"
"%CSC%" /nologo /out:"%~dp0MakeIcon.exe" /r:System.Drawing.dll MakeIcon.cs || exit /b 1
"%~dp0MakeIcon.exe" "%~dp0..\..\app.ico" "%~dp0icon_preview.png"
del "%~dp0MakeIcon.exe"
