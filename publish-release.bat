@echo off
setlocal EnableExtensions EnableDelayedExpansion
title Tootnote - publish a GitHub release
cd /d "%~dp0"

rem Publishes publish\release-<version>\ as the GitHub release v<version> (the version comes from
rem src\Tonnetz.Desktop\Tonnetz.Desktop.csproj). Uses the GitHub CLI: installs it with winget the first time and
rem asks you to sign in once in the browser. Safe to run again: an existing release just gets its files replaced.

set "REPO=LeMaq/Tootnote"
set "VER="
for /f "tokens=3 delims=<>" %%v in ('findstr /c:"<Version>" src\Tonnetz.Desktop\Tonnetz.Desktop.csproj') do set "VER=%%v"
if not defined VER ( echo  Could not read the version from Tonnetz.Desktop.csproj. & goto :fail )
set "DIR=publish\release-%VER%"
set "TAG=v%VER%"

echo.
echo  ============================================
echo   Tootnote - publish %TAG% on GitHub
echo  ============================================
echo.
if not exist "%DIR%\RELEASE-NOTES.md" ( echo  %DIR%\RELEASE-NOTES.md is missing. & goto :fail )
if not exist "%DIR%\SHA256SUMS.txt" ( echo  %DIR%\SHA256SUMS.txt is missing. & goto :fail )

rem ---- 1. GitHub CLI --------------------------------------------------------
set "GH=gh"
where gh >nul 2>&1
if errorlevel 1 (
  if exist "%ProgramFiles%\GitHub CLI\gh.exe" (
    set "GH=%ProgramFiles%\GitHub CLI\gh.exe"
  ) else (
    echo  [1/4] Installing the GitHub CLI ^(one time^)...
    winget install --id GitHub.cli -e --silent --accept-source-agreements --accept-package-agreements
    if not exist "%ProgramFiles%\GitHub CLI\gh.exe" ( echo  Could not install it. Get it from https://cli.github.com and run this again. & goto :fail )
    set "GH=%ProgramFiles%\GitHub CLI\gh.exe"
  )
)
echo  [1/4] GitHub CLI ready.

rem ---- 2. Signed in? -------------------------------------------------------
"%GH%" auth status >nul 2>&1
if errorlevel 1 (
  echo  [2/4] Sign in to GitHub in the browser window that opens...
  "%GH%" auth login --hostname github.com --git-protocol https --web
  "%GH%" auth status >nul 2>&1
  if errorlevel 1 ( echo  Not signed in. & goto :fail )
)
echo  [2/4] Signed in.

rem ---- 3. Check the files against their checksums --------------------------
echo  [3/4] Checking the files against SHA256SUMS.txt...
set "FILES="
set "COUNT=0"
for /f "usebackq tokens=1,2" %%a in ("%DIR%\SHA256SUMS.txt") do (
  if not exist "%DIR%\%%b" ( echo         missing: %%b & goto :fail )
  set "HASH="
  for /f "skip=1 delims=" %%h in ('certutil -hashfile "%DIR%\%%b" SHA256') do if not defined HASH set "HASH=%%h"
  set "HASH=!HASH: =!"
  if /i not "!HASH!"=="%%a" ( echo         checksum does not match: %%b & goto :fail )
  echo         ok  %%b
  set "FILES=!FILES! "%DIR%\%%b""
  set /a COUNT+=1
)
if %COUNT%==0 ( echo  SHA256SUMS.txt lists no files. & goto :fail )

rem ---- 4. Create the release, or replace the files of an existing one -------
"%GH%" release view %TAG% --repo %REPO% >nul 2>&1
if errorlevel 1 (
  echo  [4/4] Creating release %TAG% with %COUNT% files ^(uploading, takes a while^)...
  "%GH%" release create %TAG% --repo %REPO% --target main --title "Tootnote %VER%" --notes-file "%DIR%\RELEASE-NOTES.md" --latest !FILES! "%DIR%\SHA256SUMS.txt"
) else (
  echo  [4/4] %TAG% exists - replacing its files...
  "%GH%" release upload %TAG% --repo %REPO% --clobber !FILES! "%DIR%\SHA256SUMS.txt"
)
if errorlevel 1 ( echo  GitHub refused the release - see the message above. & goto :fail )

rem the repo's About box (harmless to repeat)
"%GH%" repo edit %REPO% --description "See, hear and understand chords. A free chord, scale and harmony workstation for guitar, bass and piano, with a drummer and a song sheet. Windows, Android, Linux, macOS." --add-topic music-theory,chords,guitar,piano,bass,jazz,harmony,ear-training,drums,chordpro,avalonia,dotnet,csharp,android,gpl3 >nul 2>&1

echo.
echo  Done: https://github.com/%REPO%/releases/tag/%TAG%
echo  (The social preview image can only be set by hand: Settings ^> Social preview ^> docs\brand\social-preview.png)
start "" "https://github.com/%REPO%/releases/tag/%TAG%"
if not defined NOPAUSE pause
exit /b 0

:fail
echo.
echo  Release NOT published.
pause
exit /b 1
