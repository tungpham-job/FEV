@echo off
setlocal
cd /d "%~dp0"
call :stop_launcher
dotnet build "src\FuruToolLauncher\FuruToolLauncher.csproj" -c Release --nologo
if errorlevel 1 (
  echo.
  echo BUILD FAILED. See the messages above.
  pause
  exit /b 1
)
echo.
echo OK: src\FuruToolLauncher\bin\Release\net11.0-windows\FuruToolLauncher.exe
pause
exit /b 0

rem A running launcher locks the exe. The first taskkill closes the settings window so that
rem pending changes are saved; the launcher itself only hides, so /f is needed to end it.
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
