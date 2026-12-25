@echo off
rem Builds the installer. Needs Inno Setup 7. The first run downloads the .NET runtime
rem packages from nuget.org, because staff PCs do not have .NET installed.
rem Output: dist\update\FuruToolLauncher-Setup.exe and dist\update\version.json
rem   First install: run FuruToolLauncher-Setup.exe in the Windows account of each user.
rem   Release: copy both files to _launcher\update in the source folder, the exe first.
setlocal
cd /d "%~dp0"
set "ISCC="
for %%D in ("%ProgramFiles%\Inno Setup 7" "%LocalAppData%\Programs\Inno Setup 7") do (
  if not defined ISCC if exist "%%~D\ISCC.exe" set "ISCC=%%~D\ISCC.exe"
)
if not defined ISCC (
  echo Inno Setup 7 was not found. Install it from https://jrsoftware.org/isdl.php
  goto :failed
)
if exist "dist" rmdir /s /q "dist"
dotnet publish "src\FuruToolLauncher\FuruToolLauncher.csproj" -c Release -r win-x64 --self-contained true --source https://api.nuget.org/v3/index.json -p:DebugType=none -o "dist\app" --nologo
if errorlevel 1 goto :failed
"%ISCC%" --quiet "-dAppFiles=%~dp0dist\app" "-o%~dp0dist\update" "installer\FuruToolLauncher.iss"
if errorlevel 1 goto :failed
powershell -NoProfile -ExecutionPolicy Bypass -File "installer\write_version.ps1" "dist\app\FuruToolLauncher.exe" "dist\update"
if errorlevel 1 goto :failed
rmdir /s /q "dist\app"
echo.
echo OK: dist\update
type "dist\update\version.json"
exit /b 0

:failed
echo.
echo BUILD FAILED. See the messages above.
pause
exit /b 1