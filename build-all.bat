@echo off
setlocal EnableExtensions
title Tootnote - build everything
cd /d "%~dp0"
set "EXE=failed"
set "APK=failed"

call "%~dp0build-exe.bat" nopause
if not errorlevel 1 set "EXE=ok"

call "%~dp0build-apk.bat" nopause
if not errorlevel 1 set "APK=ok"

echo.
echo  ============================================
echo   Windows  Tootnote.exe : %EXE%
echo   Android  Tootnote.apk : %APK%
echo  ============================================
if exist "%~dp0publish" start "" explorer "%~dp0publish"
echo.
pause
