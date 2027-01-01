@echo off
setlocal
cd /d "%~dp0"

rem Step 1: exit FEV_FastCopy if it is running, so the build and copy can replace the exe
set "APP=FEV_FastCopy.exe"
call :closeapp

rem Step 2: build, step 3: setup\, step 4: the synced folder users get it from
set "RELEASE=E:\FDIS\__realsync_FDIS\FURU_TOOLS\_SysApps\FEV_FastCopy"

call "%~dp0build.cmd"
if errorlevel 1 goto failed
if not exist "bin\%APP%" goto failed

if not exist "setup" mkdir "setup"
copy /y "bin\%APP%" "setup\%APP%" >nul
if errorlevel 1 goto locked
echo.
echo OK: %~dp0setup\%APP%

rem The parent folder must already exist, so a wrong or missing drive is reported
if not exist "%RELEASE%\..\" goto notcopied
if not exist "%RELEASE%\" mkdir "%RELEASE%"
if errorlevel 1 goto notcopied
copy /y "setup\%APP%" "%RELEASE%\%APP%" >nul
if errorlevel 1 goto notcopied
echo OK: copied %APP% to %RELEASE%
if /i not "%~1"=="nopause" pause
exit /b 0

:locked
echo.
echo COPY FAILED. Close FEV_FastCopy, then run this file again.
if /i not "%~1"=="nopause" pause
exit /b 1

:notcopied
echo.
echo BUILT, BUT NOT COPIED to %RELEASE%
echo Check that drive E: is connected and nobody is running that copy, then run this file again.
if /i not "%~1"=="nopause" pause
exit /b 1

:failed
echo.
echo BUILD FAILED. See the messages above.
if /i not "%~1"=="nopause" pause
exit /b 1

rem ---------------------------------------------------------------------------
rem Closes FEV_FastCopy for this Windows user. First asks the window to close; if it
rem is still there after 3 seconds (it is copying and shows a question), ends it.
rem The copy session is saved and can be continued from the log window.
:closeapp
call :running
if errorlevel 1 exit /b 0
echo Closing FEV_FastCopy...
taskkill /IM "%APP%" /FI "USERNAME eq %USERNAME%" >nul 2>&1
for /l %%i in (1,1,3) do (
  ping -n 2 127.0.0.1 >nul
  call :running || exit /b 0
)
taskkill /F /IM "%APP%" /FI "USERNAME eq %USERNAME%" >nul 2>&1
for /l %%i in (1,1,10) do (
  ping -n 2 127.0.0.1 >nul
  call :running || exit /b 0
)
echo FEV_FastCopy is still running. Close it if the next step fails.
exit /b 0

rem errorlevel 0 while the app is running
:running
tasklist /FI "IMAGENAME eq %APP%" /FI "USERNAME eq %USERNAME%" /NH 2>nul | find /i "%APP%" >nul
exit /b %errorlevel%
