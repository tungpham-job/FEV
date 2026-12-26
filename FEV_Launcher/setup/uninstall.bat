@echo off
rem Removes what setup.bat put on this PC, for every Windows account:
rem   1. close the running launcher
rem   2. delete the shortcuts in the Start menu, in the Startup folder and on the desktops
rem   3. delete the launcher from C:\tool\FURU_TOOLS\_SysApps\FuruToolLauncher
rem Kept on purpose: the other tools in _SysApps, .NET 11, which other programs may use, and in the
rem profile of each account the hotkey, the favorites, and the drafts and backups of the admin.
rem When FDIS-Update runs at the next start of the PC it copies the launcher files from drive E: again.
rem They do nothing without the shortcuts.
rem For testing: SETUP_TEST=folder works below that folder like setup.bat does, without questions.
setlocal
set "SELF=%~f0"
set "TARGET=C:\tool\FURU_TOOLS\_SysApps\FuruToolLauncher"
set "MENU=%ProgramData%\Microsoft\Windows\Start Menu\Programs"
set "USERS=%SystemDrive%\Users"
rem Empty means the desktop of the account that is signed in
set "DESKTOP="
if defined SETUP_TEST set "TARGET=%SETUP_TEST%\FuruToolLauncher"
if defined SETUP_TEST set "MENU=%SETUP_TEST%\Programs"
if defined SETUP_TEST set "USERS=%SETUP_TEST%\Users"
if defined SETUP_TEST set "DESKTOP=%SETUP_TEST%\Desktop"
set "LINK=FURU Tool Launcher.lnk"
title FURU Tool Launcher uninstall

if defined SETUP_TEST goto :remove
fltmc >nul 2>nul && goto :ask
rem A mapped network drive is not visible any more after switching to admin rights
set "REASON=Copy this folder to drive C: first, then run uninstall.bat there."
net use %~d0 >nul 2>nul && goto :failed
echo Asking for administrator rights...
set "REASON=Administrator rights were not given."
powershell -NoProfile -Command "Start-Process -FilePath $env:SELF -Verb RunAs" 2>nul || goto :failed
exit /b 0

:ask
rem 36 = Yes and No with a question mark; the answer 6 is Yes
set "TEXT=Remove FURU Tool Launcher from this PC, for all accounts? Hotkey and favorites are kept."
call :message 36
if not %errorlevel%==6 (
  echo Nothing was changed.
  exit /b 0
)

:remove
echo [1/3] Closing the launcher
set "REASON=The running launcher could not be closed. Exit it from the tray icon and try again."
if not defined SETUP_TEST call :stop_launcher || goto :failed

echo [2/3] Deleting the shortcuts
set "REASON=A shortcut could not be deleted."
call :delete "%MENU%\%LINK%" || goto :failed
call :delete "%MENU%\StartUp\%LINK%" || goto :failed
for /d %%U in ("%USERS%\*") do call :delete "%%U\Desktop\%LINK%" || goto :failed
rem A desktop kept in OneDrive is not below Users\name\Desktop
set "NOTE="
call :desktop_shortcut || set "NOTE= The shortcut on the desktop could not be deleted, please delete it by hand."

echo [3/3] Deleting the launcher from %TARGET%
set "REASON=The launcher files could not be deleted from %TARGET%"
rem Only files that belong to the launcher; anything else in the folder stays
for %%F in (FuruToolLauncher.exe FuruToolLauncher.exe.old~ FuruToolLauncher.exe.tmp~ catalog.json Manual.html) do call :delete "%TARGET%\%%F" || goto :failed
if exist "%TARGET%\icons\" rmdir /s /q "%TARGET%\icons"
if exist "%TARGET%\icons\" goto :failed
if exist "%TARGET%\" rmdir "%TARGET%" 2>nul

color 2F
echo.
echo UNINSTALL SUCCEEDED
set "TEXT=FURU Tool Launcher was removed from this PC.%NOTE%"
call :message 64
exit /b 0

:failed
color 4F
echo.
echo UNINSTALL FAILED
echo %REASON%
set "TEXT=Uninstall failed. %REASON%"
call :message 16
pause
exit /b 1

:delete
if exist "%~1" del /f /q "%~1"
if exist "%~1" exit /b 1
exit /b 0

rem %1: icon and buttons of the message box; 4096 keeps it in front. Returns the button.
:message
set "ICON=%~1"
set "SECONDS=0"
if defined SETUP_TEST set "SECONDS=2"
powershell -NoProfile -Command "$r=(New-Object -ComObject WScript.Shell).Popup($env:TEXT.Replace('. ',\".`n`n\").Replace('? ',\"?`n`n\"), [int]$env:SECONDS, 'FURU Tool Launcher uninstall', 4096 + [int]$env:ICON); exit $r"
exit /b %errorlevel%

rem Asked from the Explorer of the person who is signed in, as in setup.bat
:desktop_shortcut
powershell -NoProfile -Command "$ErrorActionPreference='Stop'; $f=$env:DESKTOP; if(-not $f){ $h=0; $f=(New-Object -ComObject Shell.Application).Windows().FindWindowSW(0,$null,8,[ref]$h,1).Document.Folder.Self.Path }; $p=Join-Path $f $env:LINK; if(Test-Path -LiteralPath $p){ Remove-Item -LiteralPath $p -Force }" 2>nul
exit /b %errorlevel%

rem Same steps as in setup.bat: the first taskkill lets the settings window save its changes,
rem the launcher itself only hides, so /f is needed to end it.
:stop_launcher
call :is_running || exit /b 0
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
