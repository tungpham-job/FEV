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
echo Dang build Release (mot file exe)...
echo.
if exist release rmdir /s /q release
dotnet build src\VbaSync -c Release -nologo -p:DebugType=None -p:DebugSymbols=false -o release
if errorlevel 1 (
    echo.
    echo BUILD LOI. Xem thong bao phia tren.
    echo.
    if /i not "%~1"=="nopause" pause
    exit /b 1
)

if exist release\DiffPlex.dll del release\DiffPlex.dll
if exist release\VbaSync.pdb del release\VbaSync.pdb

REM SHA-256 de Check for Update kiem tra toan ven
powershell -NoProfile -Command "(Get-FileHash 'release\VbaSync.exe' -Algorithm SHA256).Hash.ToLower() | Set-Content -Encoding ascii 'release\VbaSync.exe.sha256'"

echo.
echo Xong. Ban phat hanh: release\VbaSync.exe
dir /b release
echo.
REM Tham so "nopause" (do publish_release.bat goi): khong mo Explorer, khong dung o cuoi
if /i "%~1"=="nopause" exit /b 0
echo Dang mo thu muc release...
explorer /select,"%~dp0release\VbaSync.exe"
pause
