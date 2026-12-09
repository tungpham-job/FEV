@echo off
chcp 65001 >nul
cd /d "%~dp0"

tasklist /FI "IMAGENAME eq VbaSync.exe" 2>nul | find /I "VbaSync.exe" >nul
if not errorlevel 1 (
    echo VbaSync.exe dang chay. Hay dong ung dung roi chay lai file nay.
    echo.
    pause
    exit /b 1
)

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
