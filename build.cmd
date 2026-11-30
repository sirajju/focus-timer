@echo off
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist icon.ico (
  "%CSC%" /nologo /target:winexe /platform:x86 /out:FocusTimer.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll src\FocusTimer.cs || exit /b 1
  .\FocusTimer.exe --write-icon icon.ico
)
"%CSC%" /nologo /target:winexe /optimize+ /platform:x86 /win32icon:icon.ico /out:FocusTimer.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll src\FocusTimer.cs || exit /b 1
echo Built FocusTimer.exe
