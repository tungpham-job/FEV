@echo off
rem Sets up FURU Tool Launcher on this PC, for every Windows account:
rem   1. install the .NET 11 Desktop Runtime if it is missing
rem   2. copy FuruToolLauncher.exe and catalog.json, the list of tools, to C:\tool\FURU_TOOLS\_SysApps\FuruToolLauncher
rem   3. put a shortcut in the Start menu and in the Startup folder shared by all accounts
rem   4. put a shortcut on the desktop of the account that is signed in now, and start the launcher
rem A message box tells whether it worked.
rem Double-click it or use "Run as administrator"; both work. Copy the folder to drive C: first.
rem For testing: SETUP_TEST=folder writes everything below that folder, skips steps that need
rem admin rights and closes the message box after 2 seconds.
setlocal
set "SELF=%~f0"
set "SOURCE=%~dp0FuruToolLauncher.exe"
set "CATALOG=%~dp0catalog.json"
rem Updating deletes files that are not in the source folder, so both files must also be in
rem E:\FDIS\__realsync_FDIS\FURU_TOOLS\_SysApps\FuruToolLauncher
set "TARGET=C:\tool\FURU_TOOLS\_SysApps\FuruToolLauncher"
set "MENU=%ProgramData%\Microsoft\Windows\Start Menu\Programs"
if defined SETUP_TEST set "TARGET=%SETUP_TEST%\FuruToolLauncher"
if defined SETUP_TEST set "MENU=%SETUP_TEST%\Programs"
rem Empty means the desktop of the account that is signed in
set "DESKTOP="
if defined SETUP_TEST set "DESKTOP=%SETUP_TEST%\Desktop"
set "EXE=%TARGET%\FuruToolLauncher.exe"
title FURU Tool Launcher setup

rem REASON is what the message box shows when the next step fails
set "REASON=FuruToolLauncher.exe was not found next to setup.bat."
if not exist "%SOURCE%" goto :failed
rem The exe made by build.bat is only a small starter that needs other files next to it
set "REASON=This FuruToolLauncher.exe cannot run on its own. Use the one made by build_release.bat."
for %%F in ("%SOURCE%") do if %%~zF LSS 200000 goto :failed
set "REASON=catalog.json was not found next to setup.bat. Run build_release.bat to create it."
if not exist "%CATALOG%" goto :failed

if defined SETUP_TEST goto :admin
fltmc >nul 2>nul && goto :admin
rem A mapped network drive is not visible any more after switching to admin rights
set "REASON=Copy this folder to drive C: first, then run setup.bat there."
net use %~d0 >nul 2>nul && goto :failed
echo Asking for administrator rights...
set "REASON=Administrator rights were not given."
powershell -NoProfile -Command "Start-Process -FilePath $env:SELF -Verb RunAs" 2>nul || goto :failed
exit /b 0

:admin
echo [1/5] .NET 11 Desktop Runtime
call :has_runtime && (
  echo       Already installed.
  goto :copy
)
set "RUNTIME="
for %%F in ("%~dp0windowsdesktop-runtime-11.*-win-x64.exe") do set "RUNTIME=%%~fF"
set "REASON=The .NET 11 installer was not found next to setup.bat."
if not defined RUNTIME goto :failed
if defined SETUP_TEST (
  echo       Test: would install "%RUNTIME%"
  goto :copy
)
echo       Installing, please wait...
start "" /wait "%RUNTIME%" /install /passive /norestart
set "REASON=.NET 11 could not be installed."
call :has_runtime || goto :failed

:copy
echo [2/5] Copying to %TARGET%
set "REASON=The running launcher could not be closed. Exit it from the tray icon and try again."
if not defined SETUP_TEST call :stop_launcher || goto :failed
set "REASON=FuruToolLauncher.exe could not be copied to %TARGET%"
if not exist "%TARGET%\" mkdir "%TARGET%" || goto :failed
copy /b /y "%SOURCE%" "%EXE%" >nul || goto :failed
rem /d keeps a newer list of tools that this PC already received from the source folder
set "REASON=catalog.json could not be copied to %TARGET%"
xcopy "%CATALOG%" "%TARGET%\" /d /y /r /q >nul || goto :failed
rem The user manual is optional here: Check for Update also brings it from the source folder
if exist "%~dp0Manual.html" xcopy "%~dp0Manual.html" "%TARGET%\" /d /y /r /q >nul

echo [3/5] Creating the shortcuts
set "REASON=The shortcuts could not be created."
call :shortcut "%MENU%" || goto :failed
call :shortcut "%MENU%\StartUp" || goto :failed
rem The launcher works without this one, so a problem here is only mentioned at the end
set "NOTE="
call :desktop_shortcut || set "NOTE= The shortcut on the desktop could not be created."

echo [4/5] Checking that antivirus software does not remove the file
set "REASON=FuruToolLauncher.exe was removed after copying, probably by antivirus software. Please contact the IT department."
for /l %%I in (20,-5,5) do (
  echo       Please wait %%I seconds...
  ping -n 6 127.0.0.1 >nul
  if not exist "%EXE%" goto :failed
)

set "OPEN=FURU Tool Launcher is running now, press its hotkey (Ctrl+Shift+Z unless you changed it) to open it."
echo [5/5] Starting the launcher
if defined SETUP_TEST (
  echo       Test: would start the launcher
) else (
  call :start_launcher || set "OPEN=To use it now, open FURU Tool Launcher from the Start menu."
)

color 2F
echo.
echo SETUP SUCCEEDED
set "TEXT=Setup succeeded. %OPEN% It starts by itself at every sign-in to Windows.%NOTE%"
call :message 64 || pause
exit /b 0

:failed
color 4F
echo.
echo SETUP FAILED
echo %REASON%
set "TEXT=Setup failed. %REASON%"
call :message 16
pause
exit /b 1

rem %1: icon of the message box, 64 = information, 16 = error; 4096 keeps it in front
:message
set "ICON=%~1"
set "SECONDS=0"
if defined SETUP_TEST set "SECONDS=2"
powershell -NoProfile -Command "$ErrorActionPreference='Stop'; $null=(New-Object -ComObject WScript.Shell).Popup($env:TEXT.Replace('. ',\".`n`n\"), [int]$env:SECONDS, 'FURU Tool Launcher setup', 4096 + [int]$env:ICON)"
exit /b %errorlevel%

:has_runtime
dir /b /ad "%ProgramFiles%\dotnet\shared\Microsoft.WindowsDesktop.App\11.*" >nul 2>nul
exit /b %errorlevel%

:shortcut
set "FOLDER=%~1"
if not exist "%FOLDER%\" mkdir "%FOLDER%" || exit /b 1
powershell -NoProfile -Command "$ErrorActionPreference='Stop'; $l=(New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $env:FOLDER 'FURU Tool Launcher.lnk')); $l.TargetPath=$env:EXE; $l.WorkingDirectory=$env:TARGET; $l.Save()"
exit /b %errorlevel%

rem setup.bat may run with the admin account of the IT department, so the desktop folder is asked
rem from the Explorer of the person who is signed in. This also works for a desktop kept in OneDrive.
:desktop_shortcut
if defined DESKTOP if not exist "%DESKTOP%\" mkdir "%DESKTOP%"
powershell -NoProfile -Command "$ErrorActionPreference='Stop'; $f=$env:DESKTOP; if(-not $f){ $h=0; $f=(New-Object -ComObject Shell.Application).Windows().FindWindowSW(0,$null,8,[ref]$h,1).Document.Folder.Self.Path }; $l=(New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $f 'FURU Tool Launcher.lnk')); $l.TargetPath=$env:EXE; $l.WorkingDirectory=$env:TARGET; $l.Save()" 2>nul
exit /b %errorlevel%

rem Started by that same Explorer, so the launcher and the tools opened from it belong to the person
rem who is signed in and do not get the admin rights of this window.
:start_launcher
powershell -NoProfile -Command "$ErrorActionPreference='Stop'; $h=0; (New-Object -ComObject Shell.Application).Windows().FindWindowSW(0,$null,8,[ref]$h,1).Document.Application.ShellExecute($env:EXE,'',$env:TARGET,'open',1)" 2>nul || exit /b 1
ping -n 4 127.0.0.1 >nul
call :is_running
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
exit /b 1

:is_running
tasklist /fi "imagename eq FuruToolLauncher.exe" 2>nul | find /i "FuruToolLauncher.exe" >nul
exit /b %errorlevel%
