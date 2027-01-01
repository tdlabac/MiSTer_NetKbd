@echo off
rem Builds everything: MiSTer daemon (WSL) + Windows client (csc from .NET Framework).
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set RESULT=0

echo [1/2] MiSTer daemon (WSL)
wsl.exe -e make --no-print-directory
if errorlevel 1 goto fail

echo [2/2] Windows client
"%CSC%" /nologo /target:winexe /optimize+ /warn:4 /codepage:65001 ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
  /resource:build\netkbdd,netkbdd /out:build\NetKbd.exe src\client\*.cs
if errorlevel 1 goto fail

echo.
echo OK: %CD%\build\NetKbd.exe
goto end

:fail
set RESULT=1
echo.
echo BUILD FAILED. If NetKbd.exe could not be written, close the running NetKbd first.

:end
rem Keep the window open when started by a double click.
if /i not "%~1"=="nopause" echo %CMDCMDLINE% | "%WINDIR%\System32\find.exe" /i "%~nx0" >nul && pause
exit /b %RESULT%
