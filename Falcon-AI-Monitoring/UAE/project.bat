@echo off
chcp 65001 >nul
color 0A
setlocal enabledelayedexpansion

REM === PROJECT ENCODING ===
set PYTHONIOENCODING=utf-8
set PYTHONUTF8=1

cd /d "%~dp0"

if "%1"=="test" (
    echo =====================================================================
    echo Running Automated Test Suite in Test-Dev Sandbox...
    echo =====================================================================
    python Test-Dev\tests\run_tests.py
    exit /b %ERRORLEVEL%
)

if "%1"=="deploy" (
    echo =====================================================================
    echo Initiating 1-Command Production Deployment...
    echo =====================================================================
    python scripts\deploy.py
    exit /b %ERRORLEVEL%
)

if "%1"=="rollback" (
    echo =====================================================================
    echo Initiating 1-Command Production Rollback...
    echo =====================================================================
    python scripts\rollback.py
    exit /b %ERRORLEVEL%
)

if "%1"=="dev" (
    echo =====================================================================
    echo Starting Falcon AI Monitoring in Test-Dev Sandbox...
    echo =====================================================================
    shift
    python Test-Dev\main.py %1 %2 %3 %4 %5
    exit /b %ERRORLEVEL%
)

if "%1"=="check" (
    python scripts\check_gpu.py
    exit /b %ERRORLEVEL%
)

if "%1"=="run" (
    call run.bat
    exit /b %ERRORLEVEL%
)

echo =====================================================================
echo           FALCON AI MONITORING - MANAGEMENT CONSOLE (VCL-1.2)
echo =====================================================================
echo.
echo Usage: project.bat [command]
echo.
echo Commands:
echo   test      : Run automated verifications on hardware, models, & buffer
echo   deploy    : Run tests, create backup, and promote Test-Dev to production
echo   rollback  : Restore production from latest verified backup
echo   dev       : Launch Test-Dev sandbox monitoring environment
echo   run       : Launch live production aviary monitoring
echo   check     : Run GPU, CUDA, and VRAM hardware diagnostics
echo.
echo Example:
echo   project.bat test
echo   project.bat deploy
echo   project.bat run
echo.
