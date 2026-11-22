@echo off
echo ===== Python Installation Diagnostic Tool =====
echo.
echo This script will check your Python installation and identify issues.
echo.

REM Set project directory
set "PROJECT_DIR=%~dp0"
set "PROJECT_DIR=%PROJECT_DIR:~0,-1%"

cd /d "%PROJECT_DIR%"

echo ========================================
echo 1. CHECKING PYTHON INSTALLATION
echo ========================================
echo.

python --version 2>nul
if %ERRORLEVEL% neq 0 (
    echo ✗ Python not found in PATH
    echo.
    echo Trying alternative command...
    py --version 2>nul
    if %ERRORLEVEL% neq 0 (
        echo ✗ Python is not installed or not in PATH
        echo.
        echo SOLUTION: Install Python from https://www.python.org/downloads/
        goto :end
    ) else (
        echo ✓ Python found using 'py' command
        set "PYTHON_CMD=py"
    )
) else (
    echo ✓ Python found
    set "PYTHON_CMD=python"
)

echo.
echo Python location:
where python 2>nul
if %ERRORLEVEL% neq 0 (
    where py 2>nul
)

echo.
echo ========================================
echo 2. CHECKING PIP
echo ========================================
echo.

%PYTHON_CMD% -m pip --version 2>nul
if %ERRORLEVEL% neq 0 (
    echo ✗ pip not found
    echo SOLUTION: Run: python -m ensurepip --upgrade
) else (
    echo ✓ pip is installed
)

echo.
echo ========================================
echo 3. CHECKING INSTALLED PACKAGES
echo ========================================
echo.

echo Checking PyTorch...
%PYTHON_CMD% -c "import torch; print('✓ PyTorch version:', torch.__version__)" 2>nul
if %ERRORLEVEL% neq 0 (
    echo ✗ PyTorch not installed or has DLL errors
    echo   This is the main cause of your error!
) else (
    echo.
    echo Checking CUDA availability...
    %PYTHON_CMD% -c "import torch; print('  CUDA available:', torch.cuda.is_available())" 2>nul
)

echo.
echo Checking Ultralytics...
%PYTHON_CMD% -c "from ultralytics import YOLO; print('✓ Ultralytics installed')" 2>nul
if %ERRORLEVEL% neq 0 (
    echo ✗ Ultralytics not installed
)

echo.
echo Checking OpenCV...
%PYTHON_CMD% -c "import cv2; print('✓ OpenCV version:', cv2.__version__)" 2>nul
if %ERRORLEVEL% neq 0 (
    echo ✗ OpenCV not installed
)

echo.
echo Checking NumPy...
%PYTHON_CMD% -c "import numpy; print('✓ NumPy version:', numpy.__version__)" 2>nul
if %ERRORLEVEL% neq 0 (
    echo ✗ NumPy not installed
)

echo.
echo Checking Flask...
%PYTHON_CMD% -c "import flask; print('✓ Flask version:', flask.__version__)" 2>nul
if %ERRORLEVEL% neq 0 (
    echo ✗ Flask not installed
)

echo.
echo Checking Waitress...
%PYTHON_CMD% -c "import waitress; print('✓ Waitress installed')" 2>nul
if %ERRORLEVEL% neq 0 (
    echo ✗ Waitress not installed
)

echo.
echo ========================================
echo 4. CHECKING VIRTUAL ENVIRONMENTS
echo ========================================
echo.

if exist "venv\Scripts\activate.bat" (
    echo ✓ Virtual environment found: venv\
) else (
    echo ✗ No 'venv' folder found
)

if exist "service_venv\Scripts\activate.bat" (
    echo ✓ Virtual environment found: service_venv\
) else (
    echo ✗ No 'service_venv' folder found
)

echo.
echo ========================================
echo 5. CHECKING MODEL FILES
echo ========================================
echo.

if exist "yolo26n.pt" (
    echo ✓ Main model: yolo26n.pt
) else (
    echo ✗ Missing: yolo26n.pt
)

if exist "best100.pt" (
    echo ✓ Egg model: best100.pt
) else (
    echo ✗ Missing: best100.pt
)

if exist "couple100best.pt" (
    echo ✓ Mating model: couple100best.pt
) else (
    echo ✗ Missing: couple100best.pt
)

if exist "Eatingbest100.pt" (
    echo ✓ Eating model: Eatingbest100.pt
) else (
    echo ✗ Missing: Eatingbest100.pt
)

echo.
echo ========================================
echo 6. CHECKING DISK SPACE
echo ========================================
echo.

wmic logicaldisk get caption,freespace,size 2>nul | findstr "C:"

echo.
echo ========================================
echo 7. SYSTEM INFORMATION
echo ========================================
echo.

echo Windows Version:
ver

echo.
echo Processor:
wmic cpu get name 2>nul | findstr /v "Name"

echo.
echo RAM:
wmic computersystem get totalphysicalmemory 2>nul | findstr /v "TotalPhysicalMemory"

echo.
echo ========================================
echo DIAGNOSTIC SUMMARY
echo ========================================
echo.

%PYTHON_CMD% -c "import torch" 2>nul
if %ERRORLEVEL% neq 0 (
    echo ⚠️  MAIN ISSUE: PyTorch DLL Error
    echo.
    echo RECOMMENDED SOLUTION:
    echo 1. Run: setup_clean_environment.bat
    echo    This creates a clean virtual environment with all packages
    echo.
    echo 2. OR install proper Python from python.org
    echo    Then run: setup_clean_environment.bat
    echo.
) else (
    echo ✓ All core packages appear to be working!
    echo.
    echo You should be able to run your project.
    echo Try: autoRoom201-205.bat
)

:end
echo.
echo ========================================
echo Diagnostic complete!
echo ========================================
echo.
pause
