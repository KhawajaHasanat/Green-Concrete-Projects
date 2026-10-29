@echo off
chcp 65001 >nul
title MEED Scraper - Smart 6-Worker Engine (Hourly + Historical + Enrichment)
color 0B

echo ================================================================================
echo   MEED PROJECT INTELLIGENCE SCRAPER - SMART 6-WORKER ENGINE
echo ================================================================================
echo   WORKER GROUPS:
echo   [Hourly x2]    Wake every 60 min  ^|  Scrape today + yesterday data
echo                  If no new data found - sleep until next hour
echo   [Historical x2] Continuous         ^|  Resume past uncrawled pages
echo                  PAUSES when Hourly Workers are active
echo   [Enrichment x2] Continuous         ^|  Find + fill missing Phone/Email
echo                  Runs forever - never paused
echo ================================================================================
echo   Primary DB    : Live SQL Server (192.168.42.227 - MeedRunner + CRMLeads)
echo   Mirror DB     : Local SQL Server ((localdb)\MSSQLLocalDB)
echo   Log File      : %~dp0MeedScraper\Logs\scraper.log
echo   Press Ctrl+C  : Graceful shutdown of all 6 workers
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
    echo [INFO] Launching Smart 6-Worker Engine (Release binary)...
    echo.
    "bin\Release\net8.0\MeedScraper.exe" --smart
) else if exist "bin\Debug\net8.0\MeedScraper.exe" (
    echo [INFO] Launching Smart 6-Worker Engine (Debug binary)...
    echo.
    "bin\Debug\net8.0\MeedScraper.exe" --smart
) else (
    echo [INFO] Building and launching Smart 6-Worker Engine...
    echo.
    dotnet run -c Release --smart
)

set EXITCODE=%ERRORLEVEL%
echo.
echo ================================================================================
if %EXITCODE% equ 0 (
    echo   Smart Engine exited cleanly.
) else (
    echo   Smart Engine exited with code: %EXITCODE%
)
echo   Check log: %~dp0MeedScraper\Logs\scraper.log
echo ================================================================================
echo.
pause
