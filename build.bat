@echo off
chcp 65001 >nul
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
echo 正在编译...
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /win32icon:app.ico ^
  /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\System.Management.dll" ^
  /out:"串口调试助手.exe" SerialAssist.cs
if errorlevel 1 (echo 编译失败 & pause & exit /b 1)
echo 编译完成: 串口调试助手.exe
pause
