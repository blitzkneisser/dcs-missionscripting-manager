@echo off
rem Tests Core.cs and Updater.cs on copies in tests\work (the real DCS file is never written).
rem Run 1 always: synthetic MissionScripting.lua (works on any machine and on GitHub Actions).
rem Run 2 only if present: real reference files in tests\fixtures (local copies, not in the repo).
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
cd /d "%~dp0"
"%CSC%" /nologo /codepage:65001 /out:work_CoreTest.exe /r:System.Web.Extensions.dll ..\src\Version.cs ..\src\Core.cs ..\src\Updater.cs CoreTest.cs || exit /b 1
"%~dp0work_CoreTest.exe" ..\blocks work
set RC=%errorlevel%
if exist fixtures\with_block.lua if exist fixtures\original.lua (
  "%~dp0work_CoreTest.exe" ..\blocks work_real fixtures\with_block.lua fixtures\original.lua fixtures\older_block.lua
  if errorlevel 1 set RC=1
)
del work_CoreTest.exe
exit /b %RC%
