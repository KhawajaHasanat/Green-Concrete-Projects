@echo off
setlocal
title Falcon AI - Publish Self-Contained Server Uploader

echo ===============================================================================
echo        FALCON AI - PUBLISHING SELF-CONTAINED UPLOADER FOR SERVERS
echo ===============================================================================
echo.
echo This publishes a single standalone package for Windows servers (NOFA, UAE, ALAMARIA).
echo No .NET installation will be required on the remote servers.
echo.

cd /d "%~dp0"

echo [1/3] Publishing self-contained win-x64 binary...
dotnet publish FalconSync.Uploader\FalconSync.Uploader.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "%~dp0Publish\Server_Uploader"

if %ERRORLEVEL% EQU 0 (
    echo.
    echo ===============================================================================
    echo [SUCCESS] Package published successfully!
    echo Output folder: %~dp0Publish\Server_Uploader
    echo.
    echo You can copy this folder directly to NOFA, UAE, and Alamaria servers.
    echo ===============================================================================
) else (
    echo [ERROR] Publish failed with error code %ERRORLEVEL%.
)

pause
