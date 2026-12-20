@echo off
rem Builds MissionScriptingManager.exe with the C# compiler of .NET Framework 4.x (part of Windows, nothing to install).
rem   build.cmd            build the exe (pauses at the end when double-clicked)
rem   build.cmd nopause    build without pause (scripts, CI)
rem   build.cmd setup      build the exe and package dist\ (installer needs Inno Setup 6)
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" ( echo csc.exe not found & exit /b 1 )
cd /d "%~dp0"
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /out:MissionScriptingManager.exe /win32icon:app.ico /resource:app.ico,app.ico ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll ^
  src\Version.cs src\Core.cs src\Updater.cs src\Controls.cs src\ImportDialog.cs src\MainForm.cs
if errorlevel 1 ( echo BUILD FAILED & if "%~1"=="" pause & exit /b 1 )
echo built: %~dp0MissionScriptingManager.exe
if /i "%~1"=="setup" call :setup || exit /b 1
if "%~1"=="" pause
exit /b 0

:setup
rem exe, portable zip, installer and manifest.json in dist\ (see tools\package.ps1)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\package.ps1" || exit /b 1
exit /b 0
