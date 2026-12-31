@echo off
setlocal
cd /d "%~dp0"
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist bin mkdir bin
"%FW%\csc.exe" /nologo /target:winexe /codepage:65001 /out:bin\FEV_FastCopy.exe ^
  /lib:"%FW%\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Xml.dll /r:System.Xml.Linq.dll ^
  /resource:src\MainWindow.xaml,MainWindow.xaml ^
  /resource:src\DuplicateDialog.xaml,DuplicateDialog.xaml ^
  /resource:src\ResultDialog.xaml,ResultDialog.xaml ^
  /resource:src\SettingsDialog.xaml,SettingsDialog.xaml ^
  /resource:src\LogDialog.xaml,LogDialog.xaml ^
  src\*.cs
if errorlevel 1 (
  echo BUILD FAILED
  exit /b 1
)
echo BUILD OK: bin\FEV_FastCopy.exe
