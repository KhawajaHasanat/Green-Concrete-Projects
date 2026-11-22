@echo off
REM ========================================
REM CUDA-Enabled Falcon Detection System
REM Installation Script for CUDA Dependencies
REM ========================================

echo.
echo ========================================
echo CUDA-Enabled Falcon Detection System
echo Installation Script
echo ========================================
echo.

REM Check if Python is available
python --version >nul 2>&1
if errorlevel 1 (
    echo ERROR: Python is not installed or not in PATH
    echo Please install Python 3.8 or higher first
    pause
    exit /b 1
)

echo Python found:
python --version
echo.

REM Check CUDA availability
echo Checking for NVIDIA GPU and CUDA...
nvidia-smi >nul 2>&1
if errorlevel 1 (
    echo.
    echo WARNING: nvidia-smi not found!
    echo This means either:
    echo   1. No NVIDIA GPU is installed
    echo   2. NVIDIA drivers are not installed
    echo   3. CUDA toolkit is not installed
    echo.
    echo The system will install CPU-only PyTorch as fallback.
    echo For GPU acceleration, please:
    echo   1. Install NVIDIA GPU drivers from: https://www.nvidia.com/drivers
    echo   2. Install CUDA Toolkit from: https://developer.nvidia.com/cuda-downloads
    echo.
    choice /C YN /M "Continue with CPU-only installation"
    if errorlevel 2 exit /b 1
    set INSTALL_MODE=CPU
) else (
    echo.
    echo NVIDIA GPU detected:
    nvidia-smi --query-gpu=name,driver_version,memory.total --format=csv,noheader
    echo.
    set INSTALL_MODE=CUDA
)

echo.
echo ========================================
echo Installing Dependencies
echo ========================================
echo.

REM Upgrade pip
echo Upgrading pip...
python -m pip install --upgrade pip
echo.

REM Install basic dependencies first
echo Installing basic dependencies...
pip install opencv-python>=4.8.0
pip install numpy>=1.24.0
pip install pillow>=10.0.0
pip install pathlib>=1.0.1
echo.

REM Install PyTorch based on CUDA availability
if "%INSTALL_MODE%"=="CUDA" (
    echo.
    echo ========================================
    echo Installing CUDA-enabled PyTorch
    echo ========================================
    echo.
    echo Detecting CUDA version...
    
    REM Try to detect CUDA version
    nvcc --version | findstr "release" >nul 2>&1
    if errorlevel 1 (
        echo Could not detect CUDA version automatically.
        echo.
        echo Please select your CUDA version:
        echo 1. CUDA 11.8 (Recommended for most systems)
        echo 2. CUDA 12.1 (For newer GPUs)
        echo 3. CPU only (No GPU acceleration)
        echo.
        choice /C 123 /M "Select option"
        
        if errorlevel 3 (
            set CUDA_VERSION=cpu
        ) else if errorlevel 2 (
            set CUDA_VERSION=cu121
        ) else (
            set CUDA_VERSION=cu118
        )
    ) else (
        REM Default to CUDA 11.8 for compatibility
        set CUDA_VERSION=cu118
        echo Defaulting to CUDA 11.8 for maximum compatibility
    )
    
    echo.
    echo Installing PyTorch with CUDA support (%CUDA_VERSION%)...
    if "%CUDA_VERSION%"=="cpu" (
        pip install torch torchvision --index-url https://download.pytorch.org/whl/cpu
    ) else (
        pip install torch torchvision --index-url https://download.pytorch.org/whl/%CUDA_VERSION%
    )
) else (
    echo.
    echo Installing CPU-only PyTorch...
    pip install torch torchvision --index-url https://download.pytorch.org/whl/cpu
)

echo.
echo Installing remaining dependencies...
pip install ultralytics>=8.0.0
pip install ffmpeg-python>=0.2.0
pip install pytesseract>=0.3.10
pip install requests>=2.31.0
pip install matplotlib>=3.7.0
pip install loguru>=0.7.0
pip install psutil>=5.9.0
pip install tqdm>=4.65.0
pip install python-dateutil>=2.8.2
pip install flask>=2.0.0
pip install flask-cors>=3.0.0
pip install waitress>=2.0.0
pip install pywin32>=300

echo.
echo ========================================
echo Verifying Installation
echo ========================================
echo.

REM Create a test script to verify CUDA
echo import torch > test_cuda.py
echo print("PyTorch Version:", torch.__version__) >> test_cuda.py
echo print("CUDA Available:", torch.cuda.is_available()) >> test_cuda.py
echo if torch.cuda.is_available(): >> test_cuda.py
echo     print("CUDA Version:", torch.version.cuda) >> test_cuda.py
echo     print("GPU Device:", torch.cuda.get_device_name(0)) >> test_cuda.py
echo     print("GPU Memory:", round(torch.cuda.get_device_properties(0).total_memory / (1024**3), 2), "GB") >> test_cuda.py
echo else: >> test_cuda.py
echo     print("Running on CPU mode") >> test_cuda.py

echo Running CUDA verification test...
python test_cuda.py
del test_cuda.py

echo.
echo ========================================
echo Installation Complete!
echo ========================================
echo.
echo Your Falcon Detection System is now configured.
echo.
echo To start the system:
echo   - For all rooms (201-205): Run autoRoom201-205.bat
echo   - For simple mode: Run simpleRooms201-205.bat
echo   - For single camera test: Run test_single_camera.py
echo.
echo The system will automatically use GPU if available,
echo or fall back to CPU if no GPU is detected.
echo.
pause
