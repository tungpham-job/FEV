@echo off
rem Runs the launcher with the sample tools in test\_SysApps (nothing is saved).
rem Exit the running launcher from its tray icon first.
setlocal
cd /d "%~dp0"
set "EXE=src\FuruToolLauncher\bin\Release\net11.0-windows\FuruToolLauncher.exe"
if not exist "%EXE%" (
  echo Run build.bat first.
  pause
  exit /b 1
)
set "DST=test\_SysApps\SampleExe"
if not exist "%DST%\charmap.exe" (
  mkdir "%DST%" 2>nul
  copy /y "%SystemRoot%\System32\charmap.exe" "%DST%\" >nul
  for /d %%D in ("%SystemRoot%\System32\??-??") do if exist "%%D\charmap.exe.mui" (
    mkdir "%DST%\%%~nxD" 2>nul
    copy /y "%%D\charmap.exe.mui" "%DST%\%%~nxD\" >nul
  )
)
start "" "%EXE%" --app-folder "%~dp0test\_SysApps"
