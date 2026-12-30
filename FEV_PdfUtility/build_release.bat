@echo off
setlocal
cd /d "%~dp0"

rem Phat hanh FEV_PdfUtility:
rem   1. build.bat: tu dong PDF Utility neu dang mo, roi tao setup\FEV_PdfUtility.exe
rem   2. Chep FEV_PdfUtility.exe vao thu muc dung chung RELEASE ben duoi, noi nguoi dung lay ve
rem   3. Chep setup\Manual.html (huong dan su dung) vao cung thu muc do
rem Tham so: nopause = khong dung cho bam phim o cuoi.

set "APP=FEV_PdfUtility.exe"
set "MANUAL=Manual.html"
set "RELEASE=E:\FDIS\__realsync_FDIS\FURU_TOOLS\_SysApps\FEV_PdfUtility"

if not exist "setup\%MANUAL%" goto nomanual

call "%~dp0build.bat" nopause
if errorlevel 1 goto failed
if not exist "setup\%APP%" goto failed

if not exist "%RELEASE%\" mkdir "%RELEASE%"
if errorlevel 1 goto notcopied
copy /y "setup\%APP%" "%RELEASE%\%APP%" >nul
if errorlevel 1 goto notcopied
copy /y "setup\%MANUAL%" "%RELEASE%\%MANUAL%" >nul
if errorlevel 1 goto notcopied

echo.
echo OK: copied %APP% and %MANUAL% to %RELEASE%
if /i not "%~1"=="nopause" pause
exit /b 0

:notcopied
echo.
echo BUILT, BUT NOT COPIED to %RELEASE%
echo Check that drive E: is connected and nobody is running that copy of %APP%, then run this file again.
if /i not "%~1"=="nopause" pause
exit /b 1

:nomanual
echo.
echo MISSING setup\%MANUAL% - nothing was built or copied.
if /i not "%~1"=="nopause" pause
exit /b 1

:failed
echo.
echo BUILD FAILED. See the messages above.
if /i not "%~1"=="nopause" pause
exit /b 1
