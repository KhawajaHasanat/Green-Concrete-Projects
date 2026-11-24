@echo off
setlocal
title Falcon AI - Setup Automatic Startup (Laptop Downloader)

echo ===============================================================================
echo        FALCON AI - INSTALL AUTO-START FOR LAPTOP DOWNLOADER
echo ===============================================================================
echo.
echo This registers FalconSync.Downloader in Windows Task Scheduler.
echo It will start automatically in the background whenever you log in to Windows.
echo.

set "TASK_NAME=FalconCentralImageDownloader"
set "EXE_PATH=%~dp0FalconSync.Downloader\bin\Release\net8.0\FalconSync.Downloader.exe"

if not exist "%EXE_PATH%" (
    echo [ERROR] %EXE_PATH% not found!
    echo Please build the project first.
    pause
    exit /b 1
)

echo Registering scheduled task '%TASK_NAME%'...
schtasks /create /tn "%TASK_NAME%" /tr "\"%EXE_PATH%\"" /sc onlogon /rl highest /f

if %ERRORLEVEL% EQU 0 (
    echo.
    echo ===============================================================================
    echo [SUCCESS] Auto-start installed successfully!
    echo The downloader will now automatically launch every time Windows boots/logs in.
    echo.
    echo You can check the live sync at any time by opening:
    echo   %~dp0View_Sync_Logs.bat
    echo ===============================================================================
) else (
    echo [ERROR] Failed to register task. Please run this script as Administrator.
)

pause
