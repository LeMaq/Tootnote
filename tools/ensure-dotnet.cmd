@echo off
rem ---------------------------------------------------------------------------
rem  Shared helper for the build-*.bat scripts.
rem  Makes sure a .NET 10 SDK is reachable on PATH; offers to install it.
rem  Exit code 0 = ready, 1 = not available.
rem ---------------------------------------------------------------------------
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"
set "DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1"

where dotnet >nul 2>&1
if errorlevel 1 if exist "%ProgramFiles%\dotnet\dotnet.exe" set "PATH=%ProgramFiles%\dotnet;%PATH%"

call :has_sdk10
if not errorlevel 1 exit /b 0

echo.
echo   The .NET 10 SDK is needed to build Tootnote and was not found.
where winget >nul 2>&1
if errorlevel 1 goto :manual
choice /c YN /n /m "  Install it now with winget? [Y/N] "
if errorlevel 2 goto :manual
winget install -e --id Microsoft.DotNet.SDK.10 --accept-source-agreements --accept-package-agreements
if exist "%ProgramFiles%\dotnet\dotnet.exe" set "PATH=%ProgramFiles%\dotnet;%PATH%"
call :has_sdk10
if not errorlevel 1 exit /b 0

:manual
echo.
echo   Install the .NET 10 SDK (x64) from https://dotnet.microsoft.com/download/dotnet/10.0
echo   then double-click this script again.
exit /b 1

:has_sdk10
dotnet --list-sdks 2>nul | findstr /b /c:"10." >nul
exit /b %errorlevel%
