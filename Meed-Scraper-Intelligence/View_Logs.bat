@echo off
chcp 65001 >nul
title MEED Scraper - Live Log Viewer
color 0A

echo ================================================================================
echo   📄 MEED SCRAPER LIVE LOG STREAM (tail -f)
echo   Target: %~dp0MeedScraper\Logs\scraper.log
echo   Press Ctrl+C to stop viewing
echo ================================================================================
echo.

if not exist "%~dp0MeedScraper\Logs\scraper.log" (
    echo [INFO] No log file found yet at %~dp0MeedScraper\Logs\scraper.log
    echo Run Start_MeedScraper_3Workers.bat first to generate logs.
    pause
    exit /b 0
)

powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-Content -Path '%~dp0MeedScraper\Logs\scraper.log' -Tail 50 -Wait"
pause
