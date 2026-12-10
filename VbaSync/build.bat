@echo off
chcp 65001 >nul
cd /d "%~dp0"
setlocal enabledelayedexpansion

tasklist /FI "IMAGENAME eq VbaSync.exe" 2>nul | find /I "VbaSync.exe" >nul
if errorlevel 1 goto build

echo VbaSync.exe dang chay. Dang dong ung dung...
taskkill /IM VbaSync.exe >nul 2>&1
set WAITED=0

:waitclose
tasklist /FI "IMAGENAME eq VbaSync.exe" 2>nul | find /I "VbaSync.exe" >nul
if errorlevel 1 goto closed
if !WAITED! GEQ 10 goto stillrunning
timeout /t 1 /nobreak >nul
set /a WAITED+=1
goto waitclose

:stillrunning
echo.
echo VbaSync.exe chua dong sau 10 giay. Co the dang Export/Import hoac dang hien hop thoai.
choice /C YN /N /M "Buoc dong VbaSync.exe? (Y/N): "
if errorlevel 2 goto cancelled
taskkill /F /IM VbaSync.exe >nul 2>&1
timeout /t 1 /nobreak >nul

:closed
echo Da dong VbaSync.exe.
echo.
goto build

:cancelled
echo Da huy. Hay dong VbaSync roi chay lai file nay.
echo.
pause
exit /b 1

:build
echo Dang build VbaSync...
echo.
dotnet build src\VbaSync -nologo
if errorlevel 1 (
    echo.
    echo BUILD LOI. Xem thong bao phia tren.
    echo.
    pause
    exit /b 1
)

echo.
echo Build thanh cong: src\VbaSync\bin\Debug\net48\VbaSync.exe
echo.
choice /C YN /N /M "Mo ung dung ngay? (Y/N): "
if errorlevel 2 exit /b 0
start "" "src\VbaSync\bin\Debug\net48\VbaSync.exe"
