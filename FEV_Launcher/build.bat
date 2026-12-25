@echo off
setlocal
cd /d "%~dp0"
dotnet build "src\FuruToolLauncher\FuruToolLauncher.csproj" -c Release --nologo
if errorlevel 1 (
  echo.
  echo BUILD FAILED. If the launcher is running, exit it from the tray icon and try again.
  pause
  exit /b 1
)
echo.
echo OK: src\FuruToolLauncher\bin\Release\net11.0-windows\FuruToolLauncher.exe
pause
