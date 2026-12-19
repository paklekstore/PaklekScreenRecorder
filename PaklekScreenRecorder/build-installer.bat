@echo off
setlocal
title Build Installer Paklek Screen Recorder

echo ========================================================
echo   Membuat Installer Windows - Paklek Screen Recorder
echo ========================================================
echo.

echo [1/3] Memeriksa .NET 8 SDK...
where dotnet >nul 2>nul
if errorlevel 1 (
    echo [GAGAL] .NET 8 SDK belum terpasang. Unduh di https://dotnet.microsoft.com/download/dotnet/8.0
    pause
    exit /b 1
)

echo [2/3] Mem-publish aplikasi (win-x64 self-contained)...
if exist "publish\win-x64" rmdir /s /q "publish\win-x64"
dotnet publish PaklekScreenRecorder.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o publish\win-x64
if errorlevel 1 (
    echo [GAGAL] Proses dotnet publish gagal.
    pause
    exit /b 1
)

if exist "ffmpeg.exe" (
    copy /Y "ffmpeg.exe" "publish\win-x64\ffmpeg.exe" >nul
    echo   + ffmpeg.exe ikut dibundel ke installer.
) else (
    echo   ! Catatan: ffmpeg.exe tidak ditemukan di folder ini.
    echo     Letakkan ffmpeg.exe di folder proyek sebelum build agar ikut terpasang otomatis.
)

echo [3/3] Mengompilasi Setup (.exe) dengan Inno Setup 6...
set "ISCC="
if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"

if "%ISCC%"=="" (
    echo [INFO] Inno Setup 6 belum terpasang.
    echo Unduh gratis di: https://jrsoftware.org/isdl.php
    echo Setelah terpasang, jalankan ulang file build-installer.bat ini.
    pause
    exit /b 1
)

"%ISCC%" "installer\PaklekScreenRecorder.iss"
if errorlevel 1 (
    echo [GAGAL] Kompilasi Inno Setup gagal.
    pause
    exit /b 1
)

echo.
echo [SUKSES] Installer siap di folder: dist-installer\PaklekScreenRecorder-Setup-v1.0.0.exe
echo.
pause
