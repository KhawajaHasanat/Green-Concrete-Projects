@echo off
echo ===== Installing Python Dependencies for Falcon Detection Service =====
echo.

REM Check for admin privileges
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Warning: This script may require administrator privileges for some packages.
    echo Consider running as administrator if you encounter permission errors.
    echo.
    pause
)

REM Check if Python is installed
python --version >nul 2>&1
if %errorLevel% neq 0 (
    echo Error: Python is not installed or not in PATH.
    echo Please install Python and try again.
    pause
    exit /b 1
)

echo Installing required packages from requirements.txt...
python -m pip install -r requirements.txt

echo.
echo Installing additional packages for the web service...
python -m pip install flask waitress

echo.
echo Checking pywin32 installation (required for Windows service)...
python -m pip install pywin32

echo.
echo All dependencies installed successfully!
echo.
echo Next steps:
echo 1. Download NSSM from https://nssm.cc/download
echo 2. Extract nssm.exe to a folder named 'nssm' in this directory
echo 3. Run install_service.bat to install the Windows service
echo.
pause
