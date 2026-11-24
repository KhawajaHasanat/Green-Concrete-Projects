@echo off
setlocal
title Falcon AI - Remove Automatic Startup (Laptop Downloader)

echo Removing task 'FalconCentralImageDownloader'...
schtasks /delete /tn "FalconCentralImageDownloader" /f

if %ERRORLEVEL% EQU 0 (
    echo [SUCCESS] Auto-start task removed successfully.
) else (
    echo [NOTE] Task was not found or already removed.
)

pause
