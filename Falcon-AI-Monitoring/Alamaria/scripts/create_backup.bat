@echo off
chcp 65001 >nul
set PYTHONIOENCODING=utf-8
set PYTHONUTF8=1
title Falcon AI Monitoring - Create Portable Clean Backup
cd /d "%~dp0.."

echo ============================================================================
echo   Falcon AI Monitoring System - Creating Portable Clean Backup
echo ============================================================================
echo.

python "%~dp0create_backup.py"

echo.
pause
