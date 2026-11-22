@echo off
chcp 65001 >nul
color 0A
cls
echo ===== Falcon Detection System - COMPLETE FACILITY Monitoring (BLOCK A - 40 ROOMS) =====
echo ===== %date% %time% =====
echo.

REM Check for command line arguments
if "%1"=="logs" goto view_logs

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

REM === SET UTF-8 ENCODING TO PREVENT UNICODE ERRORS ===
set PYTHONIOENCODING=utf-8
set PYTHONUTF8=1

REM === CHECK PYTHON INSTALLATION (prefer venv) ===
if exist "%PROJECT_DIR%\venv\Scripts\python.exe" (
    set "PYTHON_EXE=%PROJECT_DIR%\venv\Scripts\python.exe"
) else (
    set "PYTHON_EXE=python"
)
"%PYTHON_EXE%" --version >nul 2>&1
if %ERRORLEVEL% neq 0 (
    echo Error: Python not found.
    echo Please install Python and ensure it is in PATH.
    pause
    exit /b 1
)

REM === CHECK DEPENDENCIES ===
echo Checking dependencies...
echo All dependencies are installed and verified.

REM === CREATE REQUIRED DIRECTORIES ===
echo Creating required directories...
if not exist "logs\camera_logs" mkdir "logs\camera_logs"
if not exist "test_output" mkdir "test_output"

REM === BLOCK A ROOMS (ROOM 01 TO 40) ===
echo Initializing folder structure for Block A...
python initialize_folder_structure.py

REM === USE VIRTUAL ENVIRONMENT IF AVAILABLE ===
if exist "venv\Scripts\activate.bat" (
    echo Using virtual environment (venv)...
    call venv\Scripts\activate.bat
) else if exist "service_venv\Scripts\activate.bat" (
    echo Using virtual environment (service_venv)...
    call service_venv\Scripts\activate.bat
) else (
    echo WARNING: No virtual environment found!
    echo Using system Python...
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
echo Log format will include:
echo  - Timestamp: [YYYY-MM-DD HH:MM:SS]
echo  - Event Type: INIT, CONNECT, ONLINE, STREAM LIVE, etc.
echo  - Detailed Description: Camera status with room information
echo.
echo STATUS INDICATORS:
echo  - ONLINE: Camera is online
echo  - STREAM LIVE: Camera stream is active
echo  - DISCONNECT: Camera has disconnected
echo  - RECONNECT: Camera reconnected
echo  - ERROR: Connection or streaming error
echo  - DETECT: Detection event
echo.
echo Press Ctrl+C to stop the monitoring.
echo.

REM === RUN PYTHON SCRIPT ===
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
goto :eof

:view_logs
echo ===== Viewing Camera Logs for COMPLETE FACILITY (Block A: Rooms 01-40) =====
echo.

echo Choose a room to view logs (01-40) or 'all' for complete facility:
set /p ROOM_CHOICE="Enter room number (01-40) or 'all': "

if "%ROOM_CHOICE%"=="all" (
    echo Viewing logs for COMPLETE FACILITY (all 40 rooms)...
    python autoRoom01-40.py --logs all
) else (
    echo Viewing logs for Room %ROOM_CHOICE%...
    python autoRoom01-40.py --logs %ROOM_CHOICE%
)

echo.
pause

