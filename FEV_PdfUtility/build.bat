@echo off
setlocal
cd /d "%~dp0"

rem Tao mot file duy nhat: setup\FEV_PdfUtility.exe
rem Chay duoc tren may khac ma khong can cai .NET. Can .NET SDK va (lan dau) mang de tai nuget.org.

set "APP=FEV_PdfUtility.exe"
set "WORK=%~dp0src\PdfUtility\obj\release_publish"
call :closeapp
if exist "%WORK%" rmdir /s /q "%WORK%"

dotnet publish "src\PdfUtility\PdfUtility.csproj" -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true ^
  -p:SatelliteResourceLanguages=en ^
  -p:DebugType=none ^
  -o "%WORK%" --nologo
if errorlevel 1 goto failed
if not exist "%WORK%\%APP%" goto failed

if not exist "setup" mkdir "setup"
copy /y "%WORK%\%APP%" "setup\%APP%" >nul
if errorlevel 1 goto locked
rmdir /s /q "%WORK%"

echo.
echo OK: %~dp0setup\%APP%
if /i not "%~1"=="nopause" pause
exit /b 0

:locked
echo.
echo COPY FAILED. Close PDF Utility (setup\%APP%) if it is running, then run this file again.
if /i not "%~1"=="nopause" pause
exit /b 1

:failed
echo.
echo BUILD FAILED. See the messages above.
if /i not "%~1"=="nopause" pause
exit /b 1
rem ---------------------------------------------------------------------------
rem PDF Utility dang chay thi file exe bi khoa nen phai dong truoc.
rem Dong nhe truoc: neu con thay doi chua luu, ung dung se hoi Luu / Khong luu (cho toi 20 giay).
rem Het thoi gian ma van chua dong thi buoc dong (phan chua luu se mat).
:closeapp
tasklist /FI "IMAGENAME eq %APP%" /FI "USERNAME eq %USERNAME%" /NH 2>nul | find /i "%APP%" >nul
if errorlevel 1 exit /b 0
echo Closing PDF Utility... (answer its "save changes?" question if it asks)
taskkill /IM "%APP%" /FI "USERNAME eq %USERNAME%" >nul 2>&1
for /l %%i in (1,1,20) do (
  tasklist /FI "IMAGENAME eq %APP%" /FI "USERNAME eq %USERNAME%" /NH 2>nul | find /i "%APP%" >nul || exit /b 0
  ping -n 2 127.0.0.1 >nul
)
echo PDF Utility did not close in time. Forcing it to close.
taskkill /F /IM "%APP%" /FI "USERNAME eq %USERNAME%" >nul 2>&1
for /l %%i in (1,1,5) do (
  tasklist /FI "IMAGENAME eq %APP%" /FI "USERNAME eq %USERNAME%" /NH 2>nul | find /i "%APP%" >nul || exit /b 0
  ping -n 2 127.0.0.1 >nul
)
echo PDF Utility is still running. Close it yourself if the next step fails.
exit /b 0
