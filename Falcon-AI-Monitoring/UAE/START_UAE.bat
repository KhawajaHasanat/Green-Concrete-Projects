@echo off
chcp 65001 >nul
color 0B
cls
echo ================================================================
echo   FALCON DETECTION SYSTEM — UAE DEPLOYMENT
echo   Started: %date% %time%
echo ================================================================
echo.

set "PROJECT_DIR=%~dp0"
set "PROJECT_DIR=%PROJECT_DIR:~0,-1%"
cd /d "%PROJECT_DIR%"

set PYTHONIOENCODING=utf-8
set PYTHONUTF8=1

python --version >nul 2>&1
if %ERRORLEVEL% neq 0 (
    echo [ERROR] Python not found in PATH.
    pause
    exit /b 1
)
echo [OK] Python found.

echo Validating site configuration...
python -c "import sys; sys.path.insert(0,'.'); from modules.site_config import ACTIVE_SITE, validate_site_config, get_working_cameras; validate_site_config(); cams=get_working_cameras(); print('[OK] Site:', ACTIVE_SITE['SITE_NAME'], '|', len(cams), 'working cameras')"
if %ERRORLEVEL% neq 0 (
    echo [ERROR] Site config validation failed.
    pause
    exit /b 1
)

if not exist "logs\system"       mkdir "logs\system"
if not exist "logs\camera_logs"  mkdir "logs\camera_logs"
if not exist "test_output"       mkdir "test_output"
if not exist "summary"           mkdir "summary"

mode con: cols=120 lines=40
title Falcon Detection System - UAE Site - %date%

echo ================================================================
echo   Starting monitoring for UAE cameras...
echo   Press Ctrl+C to stop at any time.
echo ================================================================
echo.
python run_site.py %*

if %ERRORLEVEL% neq 0 (
    echo.
    echo [ERROR] run_site.py exited with code %ERRORLEVEL%
    pause
    exit /b %ERRORLEVEL%
)

echo.
echo Monitoring session ended.
pause
