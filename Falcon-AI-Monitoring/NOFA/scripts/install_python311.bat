@echo off
echo ===== Python 3.11 Installation Helper =====
echo.
echo This script will help you install Python 3.11 (compatible with PyTorch)
echo.

REM Check current Python version
python --version >nul 2>&1
if %ERRORLEVEL% equ 0 (
    for /f "tokens=2" %%i in ('python --version 2^>^&1') do set CURRENT_VERSION=%%i
    echo Current Python version: %CURRENT_VERSION%
    echo.
    
    REM Check if it's 3.13
    echo %CURRENT_VERSION% | findstr /C:"3.13" >nul
    if %ERRORLEVEL% equ 0 (
        echo ⚠️  WARNING: You have Python 3.13 installed!
        echo This version is NOT compatible with PyTorch.
        echo.
    )
)

echo ========================================
echo STEP 1: Uninstall Python 3.13
echo ========================================
echo.
echo Please uninstall Python 3.13 first:
echo.
echo METHOD 1 - Microsoft Store Python:
echo   1. Open Settings (Win + I)
echo   2. Go to Apps ^> Apps ^& Features
echo   3. Search for "Python 3.13"
echo   4. Click Uninstall
echo.
echo METHOD 2 - Regular Python:
echo   1. Open Control Panel
echo   2. Programs ^> Uninstall a program
echo   3. Find "Python 3.13"
echo   4. Right-click ^> Uninstall
echo.
echo After uninstalling, restart your computer!
echo.
pause
echo.

echo ========================================
echo STEP 2: Download Python 3.11
echo ========================================
echo.
echo Opening download page in your browser...
echo.
echo Download: python-3.11.9-amd64.exe (64-bit Windows)
echo.
echo Direct link:
echo https://www.python.org/ftp/python/3.11.9/python-3.11.9-amd64.exe
echo.

REM Try to open the download page
start https://www.python.org/downloads/release/python-3119/

echo.
echo Browser opened. Please download the installer.
echo.
echo Look for: "Windows installer (64-bit)"
echo File: python-3.11.9-amd64.exe
echo.
pause
echo.

echo ========================================
echo STEP 3: Install Python 3.11
echo ========================================
echo.
echo IMPORTANT: During installation, make sure to:
echo.
echo ✅ CHECK "Add python.exe to PATH"
echo ✅ CHECK "Install for all users"
echo ✅ Click "Customize installation"
echo ✅ Check all optional features
echo ✅ At the end, click "Disable path length limit"
echo.
echo This is CRITICAL for PyTorch to work!
echo.
pause
echo.

echo ========================================
echo STEP 4: Verify Installation
echo ========================================
echo.
echo After installing Python 3.11 and restarting your computer,
echo run this script again to verify the installation.
echo.
echo Checking if Python 3.11 is installed...
echo.

python --version >nul 2>&1
if %ERRORLEVEL% neq 0 (
    echo ✗ Python not found in PATH
    echo.
    echo Please:
    echo 1. Install Python 3.11
    echo 2. Restart your computer
    echo 3. Run this script again
    echo.
    pause
    exit /b 1
)

for /f "tokens=2" %%i in ('python --version 2^>^&1') do set INSTALLED_VERSION=%%i
echo Detected: Python %INSTALLED_VERSION%
echo.

echo %INSTALLED_VERSION% | findstr /C:"3.11" >nul
if %ERRORLEVEL% equ 0 (
    echo ✅ SUCCESS! Python 3.11 is installed correctly!
    echo.
    echo ========================================
    echo NEXT STEP: Install Dependencies
    echo ========================================
    echo.
    echo Now run: setup_clean_environment.bat
    echo.
    echo This will install PyTorch and all other packages.
    echo.
    pause
    exit /b 0
) else (
    echo ⚠️  WARNING: Python %INSTALLED_VERSION% detected
    echo.
    echo You need Python 3.11 for PyTorch compatibility.
    echo.
    echo Please:
    echo 1. Uninstall current Python version
    echo 2. Install Python 3.11
    echo 3. Restart computer
    echo 4. Run this script again
    echo.
    pause
    exit /b 1
)
