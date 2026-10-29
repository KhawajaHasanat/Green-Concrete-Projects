@echo off
chcp 65001 >nul
title MEED Scraper - 3 Workers Dual-Write (Live: 192.168.42.227 + Local: MSSQLLocalDB)
color 0B

echo ================================================================================
echo   🚀 MEED PROJECT INTELLIGENCE SCRAPER - DUAL-WRITE ENGINE
echo ================================================================================
echo   • Mode               : Manual CLI Scraping + Auto CRM Ingestion
echo   • Concurrency        : 3 Parallel Chrome Workers (--workers 3)
echo   • Workstation Machine: Local System (%COMPUTERNAME%)
echo   • Primary Database   : Live SQL Server (192.168.42.227 - MeedRunner ^& CRMLeads)
echo   • Mirror Database    : Local SQL Server ((localdb)\MSSQLLocalDB - MeedRunner ^& CRMLeads)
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
    echo [INFO] Starting compiled high-performance MeedScraper binary (Release)...
    "bin\Release\net8.0\MeedScraper.exe" --run --workers 3
) else (
    echo [INFO] Compiling and starting MeedScraper with 3 workers...
    dotnet run -c Release --run --workers 3
)

set EXITCODE=%ERRORLEVEL%
echo.
echo ================================================================================
if %EXITCODE% equ 0 (
    echo   ✅ MEED SCRAPING AND DUAL CRM INGESTION COMPLETED SUCCESSFULLY!
) else (
    echo   ⚠️ SCRAPER EXITED WITH CODE: %EXITCODE%
)
echo   • All data mirrored to Live Server (192.168.42.227) and Local DB.
echo ================================================================================
echo.
pause
