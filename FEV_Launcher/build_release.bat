@echo off
rem Double-click to release a new launcher version:
rem   1. close the running launcher
rem   2. build the installer (build_setup.bat)
rem   3. copy dist\update to _launcher\update in the source folder, from where
rem      FDIS-Update brings it to every PC
rem Raise Version in src\FuruToolLauncher\FuruToolLauncher.csproj first.
rem Set RELEASE_DIR to copy to another folder when testing this file.
setlocal
if not defined RELEASE_DIR set "RELEASE_DIR=E:\FDIS\__realsync_FDIS\FURU_TOOLS\_SysApps\_launcher\update"
set "BUILT=%~dp0dist\update"

rem Check the destination first, so that a missing drive does not cost a whole build
if not exist "%RELEASE_DIR%\..\" (
  echo Cannot open the source folder: %RELEASE_DIR%
  goto :failed
)
call :stop_launcher || goto :failed
call "%~dp0build_setup.bat"
if errorlevel 1 exit /b 1

if not exist "%RELEASE_DIR%\" mkdir "%RELEASE_DIR%" || goto :failed
echo.
echo Copying to %RELEASE_DIR%
rem version.json goes last: launchers install only when it matches the installer
copy /b /y "%BUILT%\FuruToolLauncher-Setup.exe" "%RELEASE_DIR%\" || goto :failed
copy /b /y "%BUILT%\version.json" "%RELEASE_DIR%\" || goto :failed
start "" explorer "%RELEASE_DIR%"
exit /b 0

:failed
echo.
echo RELEASE FAILED. See the messages above.
pause
exit /b 1

rem Same steps as in build.bat: the first taskkill lets the settings window save its changes,
rem the launcher itself only hides, so /f is needed to end it.
:stop_launcher
call :is_running || exit /b 0
echo Closing the running launcher...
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
