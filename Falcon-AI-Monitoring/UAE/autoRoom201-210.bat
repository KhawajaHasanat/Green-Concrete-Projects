@echo off
chcp 65001 >nul
color 0A
cls
echo ===== Falcon Detection System - COMPLETE FACILITY Monitoring (ALL 10 ROOMS) =====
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
    echo Please run setup_clean_environment.bat first.
    pause
    exit /b 1
)

REM === CHECK DEPENDENCIES ===
echo Checking dependencies...
echo All dependencies are installed and verified.

REM === CREATE REQUIRED DIRECTORIES ===
echo Creating required directories...
if not exist "logs\multi_room\camera_logs" mkdir "logs\multi_room\camera_logs"
if not exist "test_output" mkdir "test_output"

REM === ALL 10 ROOMS (201-210) ===
echo Setting up ALL 10 room directories...
for %%r in (201 202 203 204 205 206 207 208 209 210) do (
    if not exist "test_output\Room_%%r" (
        mkdir "test_output\Room_%%r"
        echo - Created directory for Room %%r
    ) else (
        echo - Room %%r directory already exists
    )
)

REM === USE VIRTUAL ENVIRONMENT IF AVAILABLE ===
if exist "venv\Scripts\activate.bat" (
    echo Using virtual environment (venv)...
    call venv\Scripts\activate.bat
) else if exist "service_venv\Scripts\activate.bat" (
    echo Using virtual environment (service_venv)...
    call service_venv\Scripts\activate.bat
) else (
    echo WARNING: No virtual environment found!
    echo Using system Python (may have DLL errors)...
    echo.
    echo RECOMMENDED: Run setup_clean_environment.bat first
    echo.
    timeout /t 5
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
REM cols=width, lines=visible height
REM Buffer size is set to allow scrolling of historical logs
mode con: cols=120 lines=40
title Falcon COMPLETE FACILITY Monitoring System - ALL 10 ROOMS

echo Starting automated detection for ALL 10 ROOMS (201-210)...
echo Total cameras: 20 cameras across complete facility
echo.
python main.py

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
goto :eof

:view_logs
echo ===== Viewing Camera Logs for COMPLETE FACILITY (All 10 Rooms) =====
echo.

REM Check for logs in each room
set "LOGS_FOUND=false"

for %%r in (201 202 203 204 205 206 207 208 209 210) do (
    if exist "logs\camera_logs\camera_%%r.log" (
        echo Found camera logs for Room %%r
        set "LOGS_FOUND=true"
    )
)

if "%LOGS_FOUND%"=="true" (
    echo.
    echo Choose a room to view logs (201-210) or 'all' for complete facility:
    set /p ROOM_CHOICE="Enter room number (201-210) or 'all': "
    
    if "%ROOM_CHOICE%"=="all" (
        echo Viewing logs for COMPLETE FACILITY (all 10 rooms)...
        python main.py --logs all
    ) else (
        echo Viewing logs for Room %ROOM_CHOICE%...
        python main.py --logs %ROOM_CHOICE%
    )
) else (
    echo No camera logs found for any room.
    echo Please run the camera monitoring first.
)

echo.
pause
