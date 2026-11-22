@echo off
echo ===== Falcon Detection Service Installer =====
echo.

REM Check for admin privileges
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Error: This script requires administrator privileges.
    echo Please right-click on the script and select "Run as administrator".
    pause
    exit /b 1
)

REM Set paths
set "SCRIPT_DIR=%~dp0"
set "PYTHON_PATH=python.exe"
set "SERVICE_SCRIPT=%SCRIPT_DIR%run_waitress_server.py"
set "SERVICE_NAME=FalconDetectionService"
set "NSSM_PATH=%SCRIPT_DIR%nssm\nssm.exe"
set "LOG_PATH=%SCRIPT_DIR%service_logs"

REM Check if NSSM exists
if not exist "%NSSM_PATH%" (
    echo NSSM not found at %NSSM_PATH%
    echo.
    echo Please download NSSM from https://nssm.cc/download
    echo Extract nssm.exe to a folder named 'nssm' in the same directory as this script.
    pause
    exit /b 1
)

REM Create log directory
if not exist "%LOG_PATH%" mkdir "%LOG_PATH%"

REM Check if service already exists
"%NSSM_PATH%" status "%SERVICE_NAME%" >nul 2>&1
if %errorLevel% equ 0 (
    echo Service %SERVICE_NAME% already exists.
    echo.
    
    choice /C YN /M "Do you want to remove the existing service and reinstall it?"
    if errorlevel 2 goto :EOF
    if errorlevel 1 (
        echo Removing existing service...
        "%NSSM_PATH%" stop "%SERVICE_NAME%" >nul 2>&1
        "%NSSM_PATH%" remove "%SERVICE_NAME%" confirm >nul 2>&1
    )
)

echo Installing %SERVICE_NAME%...

REM Install the service
"%NSSM_PATH%" install "%SERVICE_NAME%" "%PYTHON_PATH%"
"%NSSM_PATH%" set "%SERVICE_NAME%" AppParameters "%SERVICE_SCRIPT%"
"%NSSM_PATH%" set "%SERVICE_NAME%" AppDirectory "%SCRIPT_DIR%"
"%NSSM_PATH%" set "%SERVICE_NAME%" DisplayName "Falcon Detection Service"
"%NSSM_PATH%" set "%SERVICE_NAME%" Description "Falcon detection service for processing video files and RTSP streams"
"%NSSM_PATH%" set "%SERVICE_NAME%" Start SERVICE_AUTO_START
"%NSSM_PATH%" set "%SERVICE_NAME%" AppStdout "%LOG_PATH%\stdout.log"
"%NSSM_PATH%" set "%SERVICE_NAME%" AppStderr "%LOG_PATH%\stderr.log"
"%NSSM_PATH%" set "%SERVICE_NAME%" AppRotateFiles 1
"%NSSM_PATH%" set "%SERVICE_NAME%" AppRotateSeconds 86400
"%NSSM_PATH%" set "%SERVICE_NAME%" AppRotateBytes 1048576

REM Set environment variables
"%NSSM_PATH%" set "%SERVICE_NAME%" AppEnvironmentExtra "PORT=5001" "PYTHONPATH=%SCRIPT_DIR%"

REM Set dependencies (optional)
REM "%NSSM_PATH%" set "%SERVICE_NAME%" DependOnService Tcpip

echo.
echo Service installation complete!
echo.

choice /C YN /M "Do you want to start the service now?"
if errorlevel 2 goto :EOF
if errorlevel 1 (
    echo Starting service...
    "%NSSM_PATH%" start "%SERVICE_NAME%"
    
    REM Check if service started successfully
    timeout /t 2 /nobreak >nul
    "%NSSM_PATH%" status "%SERVICE_NAME%" >nul 2>&1
    if %errorLevel% equ 0 (
        echo Service started successfully!
        echo.
        echo You can access the service at:
        echo http://localhost:5001/health
        echo.
        echo To process a video file, send a POST request to:
        echo http://localhost:5001/process/video
        echo with JSON body: {"video_path": "path/to/video.mp4"}
        echo.
        echo To process an RTSP stream, send a POST request to:
        echo http://localhost:5001/process/rtsp
        echo with JSON body: {"rtsp_url": "rtsp://example.com/stream"}
    ) else (
        echo Failed to start service. Check the logs at %LOG_PATH%
    )
)

echo.
echo Press any key to exit...
pause >nul
