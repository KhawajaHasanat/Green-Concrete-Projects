@echo off
echo ===== Clean Virtual Environment Setup =====
echo.
echo This script creates a fresh Python virtual environment
echo and installs all dependencies correctly.
echo.
echo This is the RECOMMENDED approach to avoid DLL errors.
echo.

REM Set project directory
set "PROJECT_DIR=%~dp0"
set "PROJECT_DIR=%PROJECT_DIR:~0,-1%"

cd /d "%PROJECT_DIR%" || (
    echo Error: Cannot access project directory
    pause
    exit /b 1
)

echo Step 1: Checking Python installation...
python --version
if %ERRORLEVEL% neq 0 (
    echo ERROR: Python not found!
    echo.
    echo SOLUTION:
    echo 1. Uninstall Python from Microsoft Store
    echo 2. Download Python 3.10 or 3.11 from https://www.python.org/downloads/
    echo 3. During installation, check these boxes:
    echo    - Add Python to PATH
    echo    - Install for all users (if admin)
    echo 4. Run this script again
    echo.
    pause
    exit /b 1
)

REM Check Python version
for /f "tokens=2" %%i in ('python --version 2^>^&1') do set PYTHON_VERSION=%%i
echo Detected Python version: %PYTHON_VERSION%
echo.

REM Extract major.minor version
for /f "tokens=1,2 delims=." %%a in ("%PYTHON_VERSION%") do (
    set PYTHON_MAJOR=%%a
    set PYTHON_MINOR=%%b
)

REM Check if Python version is 3.13 or higher
if %PYTHON_MAJOR% GEQ 3 if %PYTHON_MINOR% GEQ 13 (
    echo WARNING: Python 3.13 is NOT compatible with PyTorch!
    echo.
    echo Python 3.13 has known issues with PyTorch installation.
    echo PyTorch does not officially support Python 3.13 yet.
    echo.
    echo RECOMMENDED SOLUTION:
    echo 1. Uninstall Python 3.13 from Microsoft Store
    echo 2. Download Python 3.11 from: https://www.python.org/downloads/release/python-3119/
    echo 3. Install Python 3.11 with these options:
    echo    [X] Add Python to PATH
    echo    [X] Install for all users
    echo 4. Run this script again
    echo.
    echo ALTERNATIVE: Continue anyway (may fail)
    echo.
    set /p CONTINUE="Do you want to continue anyway? (yes/no): "
    if /i not "%CONTINUE%"=="yes" (
        echo.
        echo Installation cancelled.
        echo Please install Python 3.10 or 3.11 and try again.
        pause
        exit /b 1
    )
    echo.
    echo Continuing with Python 3.13 (installation may fail)...
    echo.
)

echo.
echo Step 2: Removing old virtual environment (if exists)...
if exist "venv" (
    echo Removing old venv folder...
    rmdir /s /q venv
)
if exist "service_venv" (
    echo Removing old service_venv folder...
    rmdir /s /q service_venv
)
echo.

echo Step 3: Creating new virtual environment...
python -m venv venv
if %ERRORLEVEL% neq 0 (
    echo ERROR: Failed to create virtual environment!
    echo Your Python installation may be corrupted.
    pause
    exit /b 1
)
echo.

echo Step 4: Activating virtual environment...
call venv\Scripts\activate.bat
if %ERRORLEVEL% neq 0 (
    echo ERROR: Failed to activate virtual environment!
    pause
    exit /b 1
)
echo Virtual environment activated!
echo.

echo Step 5: Upgrading pip in virtual environment...
python -m pip install --upgrade pip
echo.

echo Step 6: Installing PyTorch (CPU version - stable)...
echo This may take 5-10 minutes...
pip install torch torchvision torchaudio --index-url https://download.pytorch.org/whl/cpu
if %ERRORLEVEL% neq 0 (
    echo ERROR: PyTorch installation failed!
    echo Trying alternative version...
    pip install torch==2.1.0 torchvision==0.16.0
)
echo.

echo Step 7: Installing Ultralytics and computer vision packages...
pip install ultralytics opencv-python pillow
echo.

echo Step 8: Installing scientific computing packages...
pip install numpy scipy pyyaml
echo.

echo Step 9: Installing web service packages...
pip install flask flask-cors waitress
echo.

echo Step 10: Installing utility packages...
pip install requests ffmpeg-python pytesseract loguru tqdm python-dateutil psutil
echo.

echo Step 11: Installing Windows service support...
pip install pywin32
echo.

echo Step 12: Testing installation...
echo.
echo Testing PyTorch...
python -c "import torch; print('✓ PyTorch version:', torch.__version__)"
if %ERRORLEVEL% neq 0 (
    echo ✗ PyTorch test failed!
    pause
    exit /b 1
)

echo Testing Ultralytics...
python -c "from ultralytics import YOLO; print('✓ Ultralytics imported successfully')"
if %ERRORLEVEL% neq 0 (
    echo ✗ Ultralytics test failed!
    pause
    exit /b 1
)

echo Testing OpenCV...
python -c "import cv2; print('✓ OpenCV version:', cv2.__version__)"
if %ERRORLEVEL% neq 0 (
    echo ✗ OpenCV test failed!
    pause
    exit /b 1
)

echo Testing Flask...
python -c "import flask; print('✓ Flask version:', flask.__version__)"
if %ERRORLEVEL% neq 0 (
    echo ✗ Flask test failed!
    pause
    exit /b 1
)

echo.
echo ===== Setup Complete! =====
echo.
echo Virtual environment created and all packages installed successfully!
echo.
echo IMPORTANT: To use this environment, you must activate it first:
echo   venv\Scripts\activate.bat
echo.
echo Then you can run:
echo   python run_waitress_server.py    (REST API server)
echo   python autoRoom01-40.py          (Block A Multi-room monitoring)
echo   python test_dual_models.py       (Interactive detection)
echo.
echo Creating a quick-start script for you...

REM Create a quick start script
echo @echo off > start_with_venv.bat
echo echo Activating virtual environment... >> start_with_venv.bat
echo call venv\Scripts\activate.bat >> start_with_venv.bat
echo echo. >> start_with_venv.bat
echo echo Virtual environment activated! >> start_with_venv.bat
echo echo. >> start_with_venv.bat
echo echo Choose what to run: >> start_with_venv.bat
echo echo 1. REST API Server (run_waitress_server.py) >> start_with_venv.bat
echo echo 2. Multi-room monitoring (autoRoom01-40.py) >> start_with_venv.bat
echo echo 3. Interactive detection (test_dual_models.py) >> start_with_venv.bat
echo echo 4. Open Python shell >> start_with_venv.bat
echo echo. >> start_with_venv.bat
echo set /p choice=Enter choice (1-4): >> start_with_venv.bat
echo if "%%choice%%"=="1" python run_waitress_server.py >> start_with_venv.bat
echo if "%%choice%%"=="2" python autoRoom01-40.py >> start_with_venv.bat
echo if "%%choice%%"=="3" python test_dual_models.py >> start_with_venv.bat
echo if "%%choice%%"=="4" cmd /k >> start_with_venv.bat
echo pause >> start_with_venv.bat

echo.
echo Created: start_with_venv.bat
echo Use this script to easily run your project with the virtual environment!
echo.
pause
