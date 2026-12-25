@echo off
rem Double-click to build the folder "setup" that is given to staff:
rem   1. close the running launcher
rem   2. build FuruToolLauncher.exe as one file; the PC needs .NET 11, which setup.bat installs
rem   3. put it in the folder "setup"
rem   4. copy it to the source folder on drive E:, from where FDIS-Update brings it to every PC
rem Raise Version in src\FuruToolLauncher\FuruToolLauncher.csproj first.
rem Set RELEASE_DIR to copy to another folder when testing this file.
setlocal
set "ROOT=%~dp0"
set "OUT=%ROOT%dist\single"
if not defined RELEASE_DIR set "RELEASE_DIR=E:\FDIS\__realsync_FDIS\FURU_TOOLS\_SysApps\FuruToolLauncher"

rem Check the destination first; only the last folder is created when it is missing
for %%F in ("%RELEASE_DIR%") do if not exist "%%~dpF" (
  echo Cannot open the source folder: %%~dpF
  goto :failed
)
call :stop_launcher || goto :failed
if exist "%OUT%" rmdir /s /q "%OUT%"
dotnet publish "%ROOT%src\FuruToolLauncher\FuruToolLauncher.csproj" -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -p:DebugType=none -o "%OUT%" --nologo
if errorlevel 1 goto :failed
copy /b /y "%OUT%\FuruToolLauncher.exe" "%ROOT%setup\" || goto :failed
rmdir /s /q "%OUT%"

if not exist "%ROOT%setup\windowsdesktop-runtime-11.*-win-x64.exe" (
  echo The .NET 11 Desktop Runtime installer is missing in the folder "setup".
  echo Download "Desktop Runtime x64" from https://dotnet.microsoft.com/download/dotnet/11.0
  goto :failed
)

echo.
echo Copying to %RELEASE_DIR%
if not exist "%RELEASE_DIR%\" mkdir "%RELEASE_DIR%" || goto :failed
copy /b /y "%ROOT%setup\FuruToolLauncher.exe" "%RELEASE_DIR%\" || goto :failed
start "" explorer "%RELEASE_DIR%"
exit /b 0

:failed
echo.
echo BUILD FAILED. See the messages above.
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
