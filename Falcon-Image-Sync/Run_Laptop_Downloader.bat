@echo off
setlocal
title Falcon Central Image Sync - Laptop Downloader

echo ===============================================================================
echo            FALCON AI - CENTRAL IMAGE SYNC DOWNLOADER (LAPTOP)
echo ===============================================================================
echo.

cd /d "%~dp0FalconSync.Downloader\bin\Release\net8.0"

if not exist "FalconSync.Downloader.exe" (
    echo [ERROR] FalconSync.Downloader.exe not found!
    echo Building project now...
    cd /d "%~dp0"
    dotnet build FalconImageSync.sln -c Release
    cd /d "%~dp0FalconSync.Downloader\bin\Release\net8.0"
)

echo [STARTING] Starting Central Downloader...
FalconSync.Downloader.exe

pause
