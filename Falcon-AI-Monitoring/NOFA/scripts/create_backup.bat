@echo off
chcp 65001 >nul
color 0A
cls
echo ==============================================================================
echo       FALCON AI MONITORING - NOFA PRODUCTION BACKUP LAUNCHER
echo ==============================================================================
echo.

cd /d "%~dp0.."
python scripts\create_nofa_backup.py

if %ERRORLEVEL% neq 0 (
    echo.
    echo [ERROR] Backup failed with exit code %ERRORLEVEL%
    echo.
    pause
    exit /b %ERRORLEVEL%
)

echo.
pause
