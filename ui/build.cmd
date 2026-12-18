@echo off
setlocal
pushd "%~dp0" || exit /b 1
if not exist "%LITE_CSC%" (echo Set LITE_CSC to Roslyn net472 csc.exe & exit /b 1)
"%LITE_CSC%" /nologo /target:winexe /optimize+ /deterministic+ /utf8output /codepage:65001 /win32icon:Lite.ico /out:DotAbyssLite.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll Lite.cs
if errorlevel 1 exit /b 1
DotAbyssLite.exe --self-test
exit /b %errorlevel%
