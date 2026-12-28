@echo off
setlocal
cd /d "%~dp0"

rem Step 1: exit Bug Report if it is running, so the build can replace its files
set "APP=FEV_BugReport.exe"
call :closeapp

rem Creates one self-contained file: setup\FEV_BugReport.exe
rem The last step copies it and setup\Manual.html to RELEASE below, the synced folder users get it from.
rem Users need nothing else installed. Needs the .NET SDK and, the first time, access to nuget.org.

set "RELEASE=E:\FDIS\__realsync_FDIS\FURU_TOOLS\_SysApps\FEV_BugReport"
set "WORK=%~dp0src\BugReport\obj\release_publish"
if exist "%WORK%" rmdir /s /q "%WORK%"

dotnet publish "src\BugReport\BugReport.csproj" -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true ^
  -p:SatelliteResourceLanguages=en ^
  -p:DebugType=none ^
  -o "%WORK%" --nologo
if errorlevel 1 goto failed
if not exist "%WORK%\FEV_BugReport.exe" goto failed

if not exist "setup" mkdir "setup"
copy /y "%WORK%\FEV_BugReport.exe" "setup\FEV_BugReport.exe" >nul
if errorlevel 1 goto locked
rmdir /s /q "%WORK%"

echo.
echo OK: %~dp0setup\FEV_BugReport.exe

if not exist "setup\Manual.html" goto notcopied
if not exist "%RELEASE%\" mkdir "%RELEASE%"
if errorlevel 1 goto notcopied
copy /y "setup\FEV_BugReport.exe" "%RELEASE%\FEV_BugReport.exe" >nul
if errorlevel 1 goto notcopied
copy /y "setup\Manual.html" "%RELEASE%\Manual.html" >nul
if errorlevel 1 goto notcopied
echo OK: copied FEV_BugReport.exe and Manual.html to %RELEASE%
if /i not "%~1"=="nopause" pause
exit /b 0

:locked
echo.
echo COPY FAILED. Exit Bug Report from the system tray, then run this file again.
if /i not "%~1"=="nopause" pause
exit /b 1

:notcopied
echo.
echo BUILT, BUT NOT COPIED to %RELEASE%
echo Check that setup\Manual.html exists, drive E: is connected and nobody is running that copy, then run this file again.
if /i not "%~1"=="nopause" pause
exit /b 1

:failed
echo.
echo BUILD FAILED. See the messages above.
if /i not "%~1"=="nopause" pause
exit /b 1
rem ---------------------------------------------------------------------------
rem Exits Bug Report if it is running for this Windows user (it keeps running in
rem the system tray), so its files are not locked. Edits are auto-saved about
rem every second, so at most the last second of typing can be lost.
:closeapp
tasklist /FI "IMAGENAME eq %APP%" /FI "USERNAME eq %USERNAME%" /NH 2>nul | find /i "%APP%" >nul
if errorlevel 1 exit /b 0
echo Closing Bug Report...
taskkill /F /IM "%APP%" /FI "USERNAME eq %USERNAME%" >nul 2>&1
for /l %%i in (1,1,10) do (
  tasklist /FI "IMAGENAME eq %APP%" /FI "USERNAME eq %USERNAME%" /NH 2>nul | find /i "%APP%" >nul || exit /b 0
  ping -n 2 127.0.0.1 >nul
)
echo Bug Report is still running. Exit it from the system tray if the next step fails.
exit /b 0