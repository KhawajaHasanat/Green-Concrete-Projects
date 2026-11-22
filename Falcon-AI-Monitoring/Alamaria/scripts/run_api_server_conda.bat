@echo off
color 0A
cls
echo ===== Falcon Detection REST API Server =====
echo ===== Using Conda Environment =====
echo.
echo Starting Waitress server on port 5000...
echo.
echo API Endpoints:
echo   - http://localhost:5000/health
echo   - http://localhost:5000/process_video
echo   - http://localhost:5000/process_rtsp
echo.
echo Press Ctrl+C to stop the server
echo.
echo ========================================
echo.

REM Change to project directory
cd /d "%~dp0"

REM Run the API server using conda environment
C:\ProgramData\miniconda3\Scripts\conda.exe run -n falcon python run_waitress_server.py

echo.
echo ========================================
echo Server stopped.
echo.
pause
