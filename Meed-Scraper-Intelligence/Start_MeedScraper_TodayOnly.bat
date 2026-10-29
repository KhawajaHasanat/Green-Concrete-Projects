@echo off
chcp 65001 >nul
title MEED Scraper - 1 Worker Manual (Today-Only Smart Pre-Check)
color 0A

echo ================================================================================
echo   🎯 MEED SCRAPER - SINGLE WORKER (TODAY-ONLY MANUAL ENGINE)
echo ================================================================================
echo   • Mode               : Manual Trigger - Strictly Today's Current Date
echo   • Concurrency        : 1 Single Worker (Sequential / Dedicated)
echo   • Pre-Check Policy   : Smart-Skip (ZERO tab visits if project exists in DB)
echo   • Target Search URL  : MEED Projects (pageSize=100, pageNumber=1)
echo   • Live Server DB     : 192.168.42.227 (MeedRunner ^& CRMLeads)
echo   • Ingestion Pipeline : Auto-Sync to CRMLeads upon scrape completion
echo   • Log File Location  : %~dp0MeedScraper\Logs\scraper.log
echo ================================================================================
echo.

cd /d "%~dp0MeedScraper"

:: Check for dotnet runtime
where dotnet >nul 2>&1
if %ERRORLEVEL% neq 0 (
    echo [ERROR] .NET 8 SDK or Runtime not found in PATH!
    echo Please install .NET 8 or add it to system PATH.
    pause
    exit /b 1
)

:: Run compiled Release executable if present, else fallback to dotnet run
if exist "bin\Release\net8.0\MeedScraper.exe" (
    echo [INFO] Launching compiled Release MeedScraper binary...
    "bin\Release\net8.0\MeedScraper.exe" --today %*
) else (
    echo [INFO] Running MeedScraper with 1 worker...
    dotnet run -c Release --today %*
)

set EXITCODE=%ERRORLEVEL%
echo.
echo ================================================================================
if %EXITCODE% equ 0 (
    echo   ✅ MEED TODAY-ONLY SCRAPE AND DUAL CRM INGESTION FINISHED!
) else (
    echo   ⚠️ SCRAPER EXITED WITH CODE: %EXITCODE%
)
echo   • All data mirrored to Live Server (192.168.42.227) and Local DB.
echo   • View full log at: %~dp0MeedScraper\Logs\scraper.log
echo ================================================================================
echo.
pause
