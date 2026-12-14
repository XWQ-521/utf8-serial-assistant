@echo off
chcp 65001 >nul
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set SM=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\System.Management.dll
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /win32icon:app.ico /r:"%SM%" /out:"COMPad.exe" SerialAssist.cs
if errorlevel 1 (
    echo 编译失败
    pause
    exit /b 1
)
echo 编译完成：COMPad.exe
endlocal
