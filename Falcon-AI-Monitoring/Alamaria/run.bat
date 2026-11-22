@echo off
chcp 65001 >nul
color 0A
cls
title Falcon AI Aviary Monitoring System (VCL-1.2 KSA)

REM === PROJECT ENCODING ===
set PYTHONIOENCODING=utf-8
set PYTHONUTF8=1

REM === MOVE TO PROJECT DIR ===
cd /d "%~dp0"

echo =====================================================================
echo           FALCON AI AVIARY MONITORING SYSTEM (VCL-1.2 KSA)
echo =====================================================================
echo.

python main.py %*

if %ERRORLEVEL% neq 0 (
    echo.
    echo [ERROR] Process exited with error code %ERRORLEVEL%
    echo.
    pause
    exit /b %ERRORLEVEL%
)

pause
