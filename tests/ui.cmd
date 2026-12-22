@echo off
rem UI test of the main window (opens it for a few seconds). Works only in tests\work_ui, offline; DCS must be closed.
rem Screenshots: tests\work_ui\local_file.png and after_delete.png. Not part of the release workflow (needs a desktop).
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
cd /d "%~dp0"
if exist work_ui rmdir /s /q work_ui
mkdir work_ui
"%CSC%" /nologo /codepage:65001 /main:UiTest /out:work_ui\UiTest.exe /resource:..\app.ico,app.ico ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll ^
  ..\src\Version.cs ..\src\Core.cs ..\src\Updater.cs ..\src\Controls.cs ..\src\ImportDialog.cs ..\src\MainForm.cs UiTest.cs || exit /b 1
work_ui\UiTest.exe
exit /b %errorlevel%
