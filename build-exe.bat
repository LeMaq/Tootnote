@echo off
setlocal EnableExtensions
title Tootnote - build Windows app
cd /d "%~dp0"
set "NOPAUSE="
if /i "%~1"=="nopause" set "NOPAUSE=1"

echo.
echo  ============================================
echo   Tootnote - Windows build  (Tootnote.exe)
echo  ============================================
echo.

call "%~dp0tools\ensure-dotnet.cmd"
if errorlevel 1 goto :fail

set "STAGE=%~dp0publish\_build\windows"
set "OUT=%~dp0publish"
if exist "%STAGE%" rmdir /s /q "%STAGE%"

echo  [1/2] Compiling a single self-contained Tootnote.exe (1-3 minutes the first time)...
dotnet publish "src\Tonnetz.Desktop\Tonnetz.Desktop.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o "%STAGE%" -v:minimal -nologo
if errorlevel 1 (
  echo.
  echo  The build failed - the messages above say why.
  goto :fail
)

echo  [2/2] Copying to the publish folder...
if not exist "%OUT%" mkdir "%OUT%"
copy /y "%STAGE%\Tootnote.exe" "%OUT%\Tootnote.exe" >nul
if errorlevel 1 (
  echo.
  echo  Could not replace publish\Tootnote.exe - is Tootnote open? Close it and run this again.
  goto :fail
)
rmdir /s /q "%STAGE%" 2>nul

echo.
echo  Done:  %OUT%\Tootnote.exe
echo  It runs on any 64-bit Windows 10/11 PC; nothing else needs to be installed.
if not defined NOPAUSE (
  start "" explorer /select,"%OUT%\Tootnote.exe"
  echo.
  pause
)
exit /b 0

:fail
if not defined NOPAUSE (
  echo.
  pause
)
exit /b 1
