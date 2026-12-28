@echo off
setlocal
cd /d "%~dp0"

rem Step 1: exit Bug Report if it is running, so the build can replace its files
set "APP=FEV_BugReport.exe"
call :closeapp
dotnet build "src\BugReport\BugReport.csproj" -c Release --nologo
if errorlevel 1 (
  echo.
  echo BUILD FAILED. Close Bug Report if it is running, then see the messages above.
  pause
  exit /b 1
)
echo.
echo OK: src\BugReport\bin\Release\net10.0-windows\FEV_BugReport.exe
exit /b 0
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