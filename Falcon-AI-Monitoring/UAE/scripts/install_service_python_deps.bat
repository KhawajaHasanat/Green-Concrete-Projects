@echo off
echo ===== Installing Dependencies for Service Python =====
echo.

REM Check for admin privileges
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Error: This script requires administrator privileges.
    echo Please right-click on the script and select "Run as administrator".
    pause
    exit /b 1
)

REM Use the specific Python that the service is using
set "PYTHON_PATH=C:\Python313\python.exe"

if not exist "%PYTHON_PATH%" (
    echo ERROR: Could not find Python at %PYTHON_PATH%
    echo Please check the path and try again.
    pause
    exit /b 1
)

echo Using Python at: %PYTHON_PATH%
echo.

REM Install dependencies
echo Installing required packages for service Python...

echo Upgrading pip...
"%PYTHON_PATH%" -m pip install --upgrade pip

echo Installing OpenCV...
"%PYTHON_PATH%" -m pip install opencv-python --no-cache-dir

echo Installing NumPy...
"%PYTHON_PATH%" -m pip install numpy --no-cache-dir

echo Installing Ultralytics...
"%PYTHON_PATH%" -m pip install ultralytics --no-cache-dir

echo Installing Flask...
"%PYTHON_PATH%" -m pip install flask flask-cors --no-cache-dir

echo Installing Waitress...
"%PYTHON_PATH%" -m pip install waitress --no-cache-dir

echo.
echo Dependencies installed successfully!
echo.

echo Now you can run install_service_direct.bat to reinstall the service.
echo.

pause
