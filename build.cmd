@echo off
rem Builds MissionScriptingManager.exe with the C# compiler of .NET Framework 4.x (part of Windows, nothing to install).
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" ( echo csc.exe not found & exit /b 1 )
cd /d "%~dp0"
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /out:MissionScriptingManager.exe /win32icon:app.ico /resource:app.ico,app.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll src\Core.cs src\Controls.cs src\ImportDialog.cs src\MainForm.cs
if errorlevel 1 ( echo BUILD FAILED & if "%~1"=="" pause & exit /b 1 )
echo built: %~dp0MissionScriptingManager.exe
if "%~1"=="" pause
