@echo off
setlocal
cd /d "%~dp0"
chcp 65001 >nul
rem Tham so: keep = giu anh PNG cac trang ket qua; ui = chup anh cac man hinh (cua so se hien vai giay)
dotnet run --project "test\UnitTests\UnitTests.csproj" -c Release -- %*
pause
