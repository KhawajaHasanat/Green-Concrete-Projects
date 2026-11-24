@echo off
setlocal enabledelayedexpansion
title Falcon Central Image Sync - Live Master Log Monitor

set "LOG_FILE=D:\A\sync_master.log"

echo ===============================================================================
echo            FALCON AI - CENTRAL IMAGE SYNC LOG MONITOR
echo ===============================================================================
echo  Target Log: %LOG_FILE%
echo  Target Directories:
echo    - KSA:  D:\A\KSA-A
echo    - UAE:  D:\A\UAE-A
echo    - NOFA: D:\A\NOFA-A
echo ===============================================================================
echo.

if not exist "%LOG_FILE%" (
    echo [WAITING] Log file not created yet. Waiting for first sync event...
    echo (Make sure FalconSync.Downloader is running)
    echo.
)

:WAIT_FOR_LOG
if not exist "%LOG_FILE%" (
    timeout /t 3 /nobreak >nul
    goto WAIT_FOR_LOG
)

echo [ACTIVE] Streaming real-time sync events (Press Ctrl+C to stop):
echo -------------------------------------------------------------------------------
powershell -NoProfile -Command "Get-Content -Path '%LOG_FILE%' -Wait -Tail 30"

pause
