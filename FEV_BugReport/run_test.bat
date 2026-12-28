@echo off
setlocal
cd /d "%~dp0"
chcp 65001 >nul
dotnet run --project "test\UnitTests\UnitTests.csproj" -c Release
pause
