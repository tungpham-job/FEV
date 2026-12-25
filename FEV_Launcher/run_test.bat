@echo off
rem Runs the launcher with copies of the sample tools. Nothing outside test\run is changed:
rem   test\run\_SysApps  staff PC folder      test\run\_Source  publish target (instead of E:)
rem   test\run\data      drafts, backups, log test\run\user.json personal settings
rem Delete the folder test\run to start over.
rem Exit the running launcher from its tray icon first.
setlocal
cd /d "%~dp0"
set "EXE=src\FuruToolLauncher\bin\Release\net11.0-windows\FuruToolLauncher.exe"
if not exist "%EXE%" (
  echo Run build.bat first.
  pause
  exit /b 1
)
tasklist /fi "imagename eq FuruToolLauncher.exe" 2>nul | find /i "FuruToolLauncher.exe" >nul
if not errorlevel 1 (
  echo The launcher is already running. Exit it from the tray icon, then try again.
  pause
  exit /b 1
)
set "RUN=%~dp0test\run"
if not exist "%RUN%\_SysApps" call :setup
start "" "%EXE%" --app-folder "%RUN%\_SysApps" --source-folder "%RUN%\_Source" --user-file "%RUN%\user.json" --data-folder "%RUN%\data"
exit /b 0

:setup
xcopy "test\_SysApps" "%RUN%\_SysApps\" /e /i /q /y >nul
mkdir "%RUN%\_SysApps\SampleExe" 2>nul
copy /y "%SystemRoot%\System32\charmap.exe" "%RUN%\_SysApps\SampleExe\" >nul
for /d %%D in ("%SystemRoot%\System32\??-??") do if exist "%%D\charmap.exe.mui" (
  mkdir "%RUN%\_SysApps\SampleExe\%%~nxD" 2>nul
  copy /y "%%D\charmap.exe.mui" "%RUN%\_SysApps\SampleExe\%%~nxD\" >nul
)
xcopy "%RUN%\_SysApps" "%RUN%\_Source\" /e /i /q /y >nul
exit /b 0