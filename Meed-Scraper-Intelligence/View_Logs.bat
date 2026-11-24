@echo off
chcp 65001 >nul
title MEED Scraper - Live Log Viewer
color 0A

echo ================================================================================
echo   📄 MEED SCRAPER LIVE LOG STREAM (tail -f)
echo ================================================================================
echo.

powershell -NoProfile -ExecutionPolicy Bypass -Command "
`$candidates = @(
    '%~dp0MeedScraper\bin\Release\net8.0\Logs\scraper.log',
    '%~dp0MeedScraper\bin\Debug\net8.0\Logs\scraper.log',
    '%~dp0MeedScraper\Logs\scraper.log',
    '%~dp0MeedScraper\scraper.log',
    'd:\ERP\Multi Soruce Lead\MeedScraper\Logs\scraper.log'
)
`$activeLog = `$candidates | Where-Object { Test-Path `$_ } | ForEach-Object { Get-Item `$_ } | Sort-Object LastWriteTime -Descending | Select-Object -First 1

if (-not `$activeLog) {
    Write-Host '[ERROR] No scraper.log found yet. Start the scraper first.' -ForegroundColor Red
    exit 1
}

Write-Host ('  Watching: ' + `$activeLog.FullName) -ForegroundColor Cyan
Write-Host ('  Last Modified: ' + `$activeLog.LastWriteTime) -ForegroundColor DarkGray
Write-Host '  Press Ctrl+C to stop viewing' -ForegroundColor Yellow
Write-Host '================================================================================'
Write-Host ''

Get-Content -Path `$activeLog.FullName -Tail 40 -Wait
"
pause
