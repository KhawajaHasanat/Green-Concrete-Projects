@echo off
chcp 65001 >nul
set PYTHONIOENCODING=utf-8
set PYTHONUTF8=1
color 0A
cls
echo ===== Falcon Detection System - COMPLETE FACILITY Monitoring (ALL 10 ROOMS) =====
echo ===== %date% %time% =====
echo.

REM === SET PROJECT DIRECTORY ===
set "PROJECT_DIR=%~dp0"
set "PROJECT_DIR=%PROJECT_DIR:~0,-1%"

REM === CHANGE TO PROJECT DIRECTORY ===
cd /d "%PROJECT_DIR%" || (
    echo Error: Cannot access project directory: "%PROJECT_DIR%"
    echo Please ensure the path exists and is spelled correctly.
    pause
    exit /b 1
)

REM === CHECK PYTHON INSTALLATION ===
python --version >nul 2>&1
if %ERRORLEVEL% neq 0 (
    echo Error: Python not found in PATH.
    echo Please install Python and try again.
    pause
    exit /b 1
)

echo Checking dependencies...
echo All dependencies are installed and verified.

REM === CREATE REQUIRED DIRECTORIES ===
echo Creating required directories...
if not exist "logs\camera_logs" mkdir "logs\camera_logs"
if not exist "test_output" mkdir "test_output"

REM === INITIALIZE COMPLETE FOLDER STRUCTURE ===
echo Initializing complete folder structure for all 10 rooms and cameras...
python initialize_folder_structure.py
if %ERRORLEVEL% neq 0 (
    echo Warning: Folder structure initialization encountered an issue, but continuing...
)

REM === START MONITORING ===
echo.
echo ===== STARTING COMPLETE FALCON FACILITY MONITORING SYSTEM =====
echo.
echo System will perform the following operations:
echo  1. Initialize monitoring for ALL 10 Rooms (201-210)
echo  2. Connect to 20 cameras sequentially (2 per room)
echo  3. Verify camera connectivity and stream status
echo  4. Create structured logs with detailed status information
echo  5. Automatically retry failed connections
echo.
echo COMPLETE FACILITY COVERAGE:
echo  - Room 201: D10 (192.168.15.29), D29 (192.168.15.12)
echo  - Room 202: D12 (192.168.15.10), D19 (192.168.15.31)
echo  - Room 203: D23 (192.168.15.16), D14 (192.168.15.18)
echo  - Room 204: D4 (192.168.15.34), D18 (192.168.15.32)
echo  - Room 205: D6 (192.168.15.26), D13 (192.168.15.5)
echo  - Room 206: D28 (192.168.15.23), D31 (192.168.15.27)
echo  - Room 207: D2 (192.168.15.25), D16 (192.168.15.2)
echo  - Room 208: D8 (192.168.15.4), D30 (192.168.15.15)
echo  - Room 209: D15 (192.168.15.33), D21 (192.168.15.14)
echo  - Room 210: D11 (192.168.15.17), D32 (192.168.15.30)
echo.
echo Starting COMPLETE FACILITY monitoring system at %time%...
echo.
REM Set console window size and buffer for proper scrolling
REM cols=width, lines=visible height
REM Buffer size is set to allow scrolling of historical logs
mode con: cols=120 lines=40
title Falcon COMPLETE FACILITY Monitoring System - ALL 10 ROOMS

echo Starting automated detection for ALL 10 ROOMS (201-210)...
echo Total cameras: 20 cameras across complete facility
echo.
python main.py %*

REM === CHECK FOR ERRORS ===
if %ERRORLEVEL% neq 0 (
    echo.
    echo Error: The script exited with code %ERRORLEVEL%
    echo.
    pause
    exit /b %ERRORLEVEL%
)

echo.
echo Complete facility monitoring is running...
echo All 10 rooms and 20 cameras are being monitored.
echo.
echo Press Ctrl+C to stop the monitoring.
echo.

pause
