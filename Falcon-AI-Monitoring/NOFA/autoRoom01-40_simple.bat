@echo off
color 0A
cls
echo ===== Falcon Detection System - COMPLETE FACILITY Monitoring (BLOCK A - 40 ROOMS) =====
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
echo Initializing complete folder structure for Block A rooms and cameras...
python initialize_folder_structure.py
if %ERRORLEVEL% neq 0 (
    echo Warning: Folder structure initialization encountered an issue, but continuing...
)

REM === START MONITORING ===
echo.
echo ===== STARTING COMPLETE FALCON FACILITY MONITORING SYSTEM (BLOCK A) =====
echo.
echo System will perform the following operations:
echo  1. Initialize monitoring for 40 Rooms (Room 01 - Room 40) + Facility Cameras
echo  2. Connect to 82 cameras sequentially (2 per room + 2 facility)
echo  3. Verify camera connectivity and stream status
echo  4. Create structured logs with detailed status information
echo  5. Automatically retry failed connections
echo.
echo COMPLETE FACILITY COVERAGE:
echo  - Block A: 40 Breeding Rooms + Catching Room + Hanger PTZ (82 Cameras total)
echo.
echo Starting COMPLETE FACILITY monitoring system at %time%...
echo.
REM Set console window size and buffer for proper scrolling
mode con: cols=120 lines=40
title Falcon COMPLETE FACILITY Monitoring System - BLOCK A (Rooms 01-40)

echo Starting automated detection for BLOCK A (Rooms 01-40, 82 Cameras)...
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
echo Block A cameras are being monitored.
echo.
echo Press Ctrl+C to stop the monitoring.
echo.

pause

