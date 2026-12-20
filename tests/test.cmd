@echo off
rem Tests Core.cs on copies in tests\work (the real DCS file is never touched).
rem Reference files: the HawgSave installer backups (original without block, older block version).
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
cd /d "%~dp0"
set "HB=%~dp0..\..\..\missions\A-10C_Tankbuster_Tuesday\hawgsave\backup_MissionScripting"
if not exist fixtures mkdir fixtures
if not exist fixtures\with_block.lua copy /y "E:\Spiele\DCS World\Scripts\MissionScripting.lua" fixtures\with_block.lua >nul
if not exist fixtures\original.lua copy /y "%HB%\MissionScripting_20261216_150443.lua" fixtures\original.lua >nul
if not exist fixtures\older_block.lua copy /y "%HB%\MissionScripting_20261219_151851.lua" fixtures\older_block.lua >nul
"%CSC%" /nologo /codepage:65001 /out:work_CoreTest.exe ..\src\Core.cs CoreTest.cs || exit /b 1
"%~dp0work_CoreTest.exe" ..\blocks work fixtures\with_block.lua fixtures\original.lua fixtures\older_block.lua
set RC=%errorlevel%
del work_CoreTest.exe
exit /b %RC%
