@echo off
setlocal EnableExtensions EnableDelayedExpansion
title Tootnote - build Android app
cd /d "%~dp0"
set "NOPAUSE="
if /i "%~1"=="nopause" set "NOPAUSE=1"

echo.
echo  ============================================
echo   Tootnote - Android build  (Tootnote.apk)
echo  ============================================
echo.

call "%~dp0tools\ensure-dotnet.cmd"
if errorlevel 1 goto :fail

rem Where this script installs Java / Android SDK if the PC has none.
set "TOOLCHAIN=%LOCALAPPDATA%\Tonnetz\toolchain"
set "PROJ=src\Tonnetz.Android\Tonnetz.Android.csproj"
set "STAMP=%TOOLCHAIN%\android-deps-ok.txt"

rem ---- 1. .NET Android workload -----------------------------------------
echo  [1/5] Checking the .NET Android workload...
call :has_workload
if errorlevel 1 (
  echo        Not installed - installing it now ^(one time, a few minutes^)...
  dotnet workload install android
  call :has_workload
  if errorlevel 1 (
    echo        That needs administrator rights - Windows will ask for permission.
    powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath dotnet -ArgumentList 'workload','install','android' -Verb RunAs -Wait"
    call :has_workload
    if errorlevel 1 (
      echo.
      echo  Could not install the Android workload. Open a terminal as administrator and run:
      echo      dotnet workload install android
      goto :fail
    )
  )
)

rem ---- 2. Java (JDK 17-21) and the Android SDK ---------------------------
echo  [2/5] Looking for Java and the Android SDK...
call :find_jdk
call :find_sdk
set "DEPS_DONE="
if not defined JDK goto :deps
if not defined SDK goto :deps
if not exist "%STAMP%" goto :deps
goto :deps_ok

:deps
if not defined JDK set "JDK=%TOOLCHAIN%\jdk"
if not defined SDK set "SDK=%TOOLCHAIN%\android-sdk"
call :install_deps
if errorlevel 1 goto :fail

:deps_ok
call :trim_paths
echo        Java:        %JDK%
echo        Android SDK: %SDK%

rem ---- 3. Signing key ----------------------------------------------------
rem  The same key must sign every build, otherwise the phone refuses to update
rem  the installed app. It is created once and kept in .\signing (git-ignored).
echo  [3/5] Signing key...
set "KS=%~dp0signing\tonnetz.keystore"
set "KSPASSFILE=%~dp0signing\password.txt"
if not exist "%KS%" (
  if not exist "%~dp0signing" mkdir "%~dp0signing"
  rem 32 characters from the OS cryptographic generator (%%RANDOM%% is time-seeded and guessable).
  set "KSPASS="
  for /f "usebackq delims=" %%p in (`powershell -NoProfile -Command "[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)).Replace('+','x').Replace('/','y')"`) do set "KSPASS=%%p"
  if not defined KSPASS (
    echo        Could not generate a password for the signing key.
    goto :fail
  )
  "%JDK%\bin\keytool.exe" -genkeypair -keystore "%KS%" -storetype PKCS12 -alias tonnetz -keyalg RSA -keysize 2048 -validity 10000 -storepass:env KSPASS -keypass:env KSPASS -dname "CN=Tootnote, O=Tootnote, C=PT" >nul 2>&1
  if errorlevel 1 (
    echo        Could not create the signing key with keytool.
    goto :fail
  )
  >"%KSPASSFILE%" echo !KSPASS!
  echo        Created signing\tonnetz.keystore - BACK UP the signing folder.
  echo        Without it, future builds cannot update the app already on the phone.
) else (
  echo        Using signing\tonnetz.keystore
)
if not exist "%KSPASSFILE%" (
  echo        signing\password.txt is missing - cannot use the existing key.
  goto :fail
)
set /p KSPASS=<"%KSPASSFILE%"

rem Version code rises with every build (minutes since 2026-01-01), so the
rem phone always accepts the new APK as an update.
set "VERCODE="
for /f %%v in ('powershell -NoProfile -Command "[int][math]::Floor(((Get-Date).ToUniversalTime() - [datetime]'2026-01-01').TotalMinutes)" 2^>nul') do set "VERCODE=%%v"
set "VERPROP="
if defined VERCODE set "VERPROP=-p:ApplicationVersion=!VERCODE!"

rem ---- 4. Build ----------------------------------------------------------
echo  [4/5] Compiling the APK (2-5 minutes)...
set "STAGE=%~dp0publish\_build\android"
call :publish
if errorlevel 1 (
  if defined DEPS_DONE goto :build_failed
  echo        Build failed - updating the Android SDK components and trying once more...
  call :install_deps
  if errorlevel 1 goto :fail
  call :publish
  if errorlevel 1 goto :build_failed
)

rem ---- 5. Copy -----------------------------------------------------------
echo  [5/5] Copying to the publish folder...
set "OUT=%~dp0publish"
if not exist "%OUT%" mkdir "%OUT%"
copy /y "%STAGE%\com.tootnote.app-Signed.apk" "%OUT%\Tootnote.apk" >nul
if errorlevel 1 (
  echo        Could not find the signed APK in !STAGE!
  goto :fail
)
rmdir /s /q "%STAGE%" 2>nul

echo.
echo  Done:  %OUT%\Tootnote.apk
echo  Copy it to the phone and open it (allow "install unknown apps" once),
echo  or connect the phone with USB debugging on and let this script install it.

rem Optional: install straight to a phone connected over USB.
set "ADB=%SDK%\platform-tools\adb.exe"
if not defined NOPAUSE if exist "%ADB%" (
  "%ADB%" devices 2>nul | findstr /r /c:"device$" >nul
  if not errorlevel 1 (
    echo.
    choice /c YN /n /t 20 /d N /m "  A phone is connected over USB. Install Tootnote on it now? [Y/N] "
    if not errorlevel 2 (
      "%ADB%" install -r "%OUT%\Tootnote.apk"
    )
  )
)

if not defined NOPAUSE (
  start "" explorer /select,"%OUT%\Tootnote.apk"
  echo.
  pause
)
exit /b 0

:build_failed
echo.
echo  The build failed - the messages above say why.
goto :fail

:fail
if not defined NOPAUSE (
  echo.
  pause
)
exit /b 1

rem =======================================================================
rem  Subroutines
rem =======================================================================
:publish
call :trim_paths
if exist "%STAGE%" rmdir /s /q "%STAGE%"
dotnet publish "%PROJ%" -c Release -f net10.0-android -o "%STAGE%" -v:minimal -nologo -p:AndroidSdkDirectory="%SDK%" -p:JavaSdkDirectory="%JDK%" -p:AndroidKeyStore=true -p:AndroidSigningKeyStore="%KS%" -p:AndroidSigningKeyAlias=tonnetz -p:AndroidSigningStorePass=env:KSPASS -p:AndroidSigningKeyPass=env:KSPASS !VERPROP!
exit /b %errorlevel%

:install_deps
call :trim_paths
echo        Downloading what is missing (Java 17 and/or Android SDK parts).
echo        One time only; can take 5-15 minutes...
if not exist "%TOOLCHAIN%" mkdir "%TOOLCHAIN%"
dotnet build "%PROJ%" -t:InstallAndroidDependencies -f net10.0-android -p:AndroidSdkDirectory="%SDK%" -p:JavaSdkDirectory="%JDK%" -p:AcceptAndroidSDKLicenses=True -v:minimal -nologo
if errorlevel 1 (
  echo.
  echo  Installing the Android build tools failed - see the messages above.
  exit /b 1
)
if not exist "%JDK%\bin\keytool.exe" (
  echo.
  echo  Java was not installed into !JDK!
  exit /b 1
)
>"%STAMP%" echo ok
set "DEPS_DONE=1"
exit /b 0

:trim_paths
rem No trailing backslash: it would escape the closing quote in the dotnet arguments.
if "%JDK:~-1%"=="\" set "JDK=%JDK:~0,-1%"
if "%SDK:~-1%"=="\" set "SDK=%SDK:~0,-1%"
exit /b 0

:has_workload
dotnet workload list 2>nul | findstr /r /i /c:"^android " >nul
exit /b %errorlevel%

:find_jdk
set "JDK="
if defined JAVA_HOME call :try_jdk "%JAVA_HOME%"
if defined JDK exit /b 0
call :try_jdk "%TOOLCHAIN%\jdk"
if defined JDK exit /b 0
for /d %%d in ("%ProgramFiles%\Microsoft\jdk-21*" "%ProgramFiles%\Microsoft\jdk-17*" "%USERPROFILE%\.jdks\*" "%ProgramFiles%\Eclipse Adoptium\*" "%ProgramFiles%\Java\*" "%ProgramFiles%\Zulu\*" "%ProgramFiles%\Amazon Corretto\*") do (
  if not defined JDK call :try_jdk "%%~d"
)
if defined JDK exit /b 0
call :try_jdk "%ProgramFiles%\Android\Android Studio\jbr"
exit /b 0

:try_jdk
rem A usable JDK has javac + keytool and is version 17-21 (newer ones are rejected by the Android build).
if not exist "%~1\bin\javac.exe" exit /b 0
if not exist "%~1\bin\keytool.exe" exit /b 0
if not exist "%~1\release" exit /b 0
findstr /r /c:"^JAVA_VERSION=.1[789]" /c:"^JAVA_VERSION=.2[01]" "%~1\release" >nul
if errorlevel 1 exit /b 0
set "JDK=%~1"
exit /b 0

:find_sdk
set "SDK="
for %%s in ("%ANDROID_HOME%" "%ANDROID_SDK_ROOT%" "%LOCALAPPDATA%\Android\Sdk" "%TOOLCHAIN%\android-sdk" "%ProgramFiles(x86)%\Android\android-sdk") do (
  if not defined SDK if not "%%~s"=="" if exist "%%~s\platform-tools\adb.exe" set "SDK=%%~s"
)
exit /b 0
