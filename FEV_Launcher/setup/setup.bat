@echo off
rem Sets up FURU Tool Launcher on this PC, for every Windows account:
rem   1. install the .NET 11 Desktop Runtime if it is missing
rem   2. copy FuruToolLauncher.exe to C:\tool\FURU_TOOLS\_SysApps\FuruToolLauncher
rem   3. put a shortcut in the Start menu and in the Startup folder shared by all accounts
rem Double-click it or use "Run as administrator"; both work. Copy the folder to drive C: first.
rem For testing: SETUP_TEST=folder writes everything below that folder and skips steps that need admin rights.
setlocal
set "SELF=%~f0"
set "SOURCE=%~dp0FuruToolLauncher.exe"
rem FDIS-Update deletes files that are not in the source folder, so the same exe must also be in
rem E:\FDIS\__realsync_FDIS\FURU_TOOLS\_SysApps\FuruToolLauncher
set "TARGET=C:\tool\FURU_TOOLS\_SysApps\FuruToolLauncher"
set "MENU=%ProgramData%\Microsoft\Windows\Start Menu\Programs"
if defined SETUP_TEST set "TARGET=%SETUP_TEST%\FuruToolLauncher"
if defined SETUP_TEST set "MENU=%SETUP_TEST%\Programs"
set "EXE=%TARGET%\FuruToolLauncher.exe"
title FURU Tool Launcher setup

if not exist "%SOURCE%" (
  echo FuruToolLauncher.exe was not found next to setup.bat.
  goto :failed
)
rem The exe made by build.bat is only a small starter that needs other files next to it
for %%F in ("%SOURCE%") do if %%~zF LSS 200000 (
  echo This FuruToolLauncher.exe cannot run on its own. Use the single-file build.
  goto :failed
)

if defined SETUP_TEST goto :admin
fltmc >nul 2>nul && goto :admin
rem A mapped network drive is not visible any more after switching to admin rights
net use %~d0 >nul 2>nul && (
  echo Copy this folder to drive C: first, then run setup.bat there.
  goto :failed
)
echo Asking for administrator rights...
powershell -NoProfile -Command "Start-Process -FilePath $env:SELF -Verb RunAs" || goto :failed
exit /b 0

:admin
echo [1/4] .NET 11 Desktop Runtime
call :has_runtime && (
  echo       Already installed.
  goto :copy
)
set "RUNTIME="
for %%F in ("%~dp0windowsdesktop-runtime-11.*-win-x64.exe") do set "RUNTIME=%%~fF"
if not defined RUNTIME (
  echo The .NET 11 installer was not found next to setup.bat.
  goto :failed
)
if defined SETUP_TEST (
  echo       Test: would install "%RUNTIME%"
  goto :copy
)
echo       Installing, please wait...
start "" /wait "%RUNTIME%" /install /passive /norestart
call :has_runtime || (
  echo .NET 11 could not be installed.
  goto :failed
)

:copy
echo [2/4] Copying to %TARGET%
if not defined SETUP_TEST call :stop_launcher || goto :failed
if not exist "%TARGET%\" mkdir "%TARGET%" || goto :failed
copy /b /y "%SOURCE%" "%EXE%" >nul || goto :failed

echo [3/4] Creating the shortcuts
call :shortcut "%MENU%" || goto :failed
call :shortcut "%MENU%\StartUp" || goto :failed

echo [4/4] Checking that the file is not removed by antivirus software...
ping -n 21 127.0.0.1 >nul
if not exist "%EXE%" (
  echo FuruToolLauncher.exe was removed after copying, probably by antivirus software.
  echo Please contact the IT department.
  goto :failed
)

echo.
echo DONE. The launcher starts at every sign-in to Windows.
echo To use it now, open "FURU Tool Launcher" from the Start menu.
echo To pin it, right-click it there and choose Pin to Start.
echo.
pause
exit /b 0

:failed
echo.
echo SETUP FAILED. See the messages above.
pause
exit /b 1

:has_runtime
dir /b /ad "%ProgramFiles%\dotnet\shared\Microsoft.WindowsDesktop.App\11.*" >nul 2>nul
exit /b %errorlevel%

:shortcut
set "FOLDER=%~1"
if not exist "%FOLDER%\" mkdir "%FOLDER%" || exit /b 1
powershell -NoProfile -Command "$ErrorActionPreference='Stop'; $l=(New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $env:FOLDER 'FURU Tool Launcher.lnk')); $l.TargetPath=$env:EXE; $l.WorkingDirectory=$env:TARGET; $l.Save()"
exit /b %errorlevel%

rem Same steps as in build.bat: the first taskkill lets the settings window save its changes,
rem the launcher itself only hides, so /f is needed to end it.
:stop_launcher
call :is_running || exit /b 0
echo       Closing the running launcher...
taskkill /im FuruToolLauncher.exe >nul 2>nul
ping -n 2 127.0.0.1 >nul
taskkill /f /im FuruToolLauncher.exe >nul 2>nul
for /l %%I in (1,1,5) do (
  call :is_running || exit /b 0
  ping -n 2 127.0.0.1 >nul
)
echo Could not close the launcher. Exit it from the tray icon.
exit /b 1

:is_running
tasklist /fi "imagename eq FuruToolLauncher.exe" 2>nul | find /i "FuruToolLauncher.exe" >nul
exit /b %errorlevel%
