@echo off
chcp 65001 >nul
title MEED Scraper - Enrich Missing Contacts (Phone & Email)
color 0B

echo ================================================================================
echo   🔍 MEED SCRAPER - DEDICATED CONTACT ENRICHMENT PASS
echo ================================================================================
echo   • Mode               : Enrich Existing Projects Missing Contacts (Phone/Email)
echo   • Concurrency        : 1 Single Dedicated Worker (Sequential)
echo   • Policy             : Open Projects that currently have 0 Phone / 0 Email in DB
echo   • Extraction Engine  : New Table + Contact Person + Phone/Email Direct Parser
echo   • Live Server DB     : 192.168.42.227 (MeedRunner ^& CRMLeads)
echo   • Auto-Sync to CRM   : Pushes enriched contacts directly to CRMLeads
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

set LIMIT=100
if not "%~1"=="" set LIMIT=%~1

:: Run compiled Release executable if present, else fallback to dotnet run
if exist "bin\Release\net8.0\MeedScraper.exe" (
    echo [INFO] Launching compiled Release MeedScraper binary (--enrich-missing %LIMIT%)...
    "bin\Release\net8.0\MeedScraper.exe" --enrich-missing %LIMIT%
) else (
    echo [INFO] Running MeedScraper with 1 worker (--enrich-missing %LIMIT%)...
    dotnet run -c Release --enrich-missing %LIMIT%
)

set EXITCODE=%ERRORLEVEL%
echo.
echo ================================================================================
if %EXITCODE% equ 0 (
    echo   ✅ MEED CONTACT ENRICHMENT AND CRM SYNC FINISHED!
) else (
    echo   ⚠️ ENRICHMENT EXITED WITH CODE: %EXITCODE%
)
echo   • All data mirrored to Live Server (192.168.42.227) and Local DB.
echo   • View full log at: %~dp0MeedScraper\Logs\scraper.log
echo ================================================================================
echo.
pause
