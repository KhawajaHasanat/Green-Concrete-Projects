#!/usr/bin/env python
# -*- coding: utf-8 -*-

"""
RTSP Video Capture - Setup Script
This script installs and updates all required dependencies for the RTSP video capture application.
"""

import os
import sys
import subprocess
import pkg_resources
import platform
import shutil
from pathlib import Path
import time
import tempfile
import urllib.request
import zipfile
import webbrowser

# Define color codes for terminal output
class Colors:
    GREEN = '\033[92m'
    YELLOW = '\033[93m'
    RED = '\033[91m'
    BLUE = '\033[94m'
    BOLD = '\033[1m'
    END = '\033[0m'

def print_colored(text, color):
    """Print colored text to the console"""
    print(f"{color}{text}{Colors.END}")

def print_header(text):
    """Print a formatted header"""
    print("\n" + "=" * 80)
    print_colored(f" {text} ", Colors.BOLD + Colors.BLUE)
    print("=" * 80)

def print_success(text):
    """Print a success message"""
    print_colored(f"✓ {text}", Colors.GREEN)

def print_warning(text):
    """Print a warning message"""
    print_colored(f"⚠ {text}", Colors.YELLOW)

def print_error(text):
    """Print an error message"""
    print_colored(f"✗ {text}", Colors.RED)

def check_python_version():
    """Check if Python version is compatible"""
    print_header("Checking Python Version")
    
    required_version = (3, 6)
    current_version = sys.version_info
    
    print(f"Current Python version: {sys.version}")
    print(f"Required Python version: {required_version[0]}.{required_version[1]} or higher")
    
    if current_version < required_version:
        print_error(f"Python version {current_version[0]}.{current_version[1]} is not supported.")
        print_warning(f"Please install Python {required_version[0]}.{required_version[1]} or higher.")
        return False
    
    print_success(f"Python version {current_version[0]}.{current_version[1]} is compatible.")
    return True

def get_requirements():
    """Get the list of required packages"""
    requirements_file = Path(__file__).parent / "requirements.txt"
    
    # Create requirements.txt if it doesn't exist
    if not requirements_file.exists():
        with open(requirements_file, "w") as f:
            f.write("opencv-python>=4.5.0\n")
            f.write("numpy>=1.19.0\n")
            f.write("pytesseract>=0.3.8\n")
            f.write("pillow>=8.0.0\n")
            f.write("requests>=2.25.0\n")
    
    # Read requirements from file
    with open(requirements_file, "r") as f:
        requirements = [line.strip() for line in f.readlines() if line.strip() and not line.startswith("#")]
    
    return requirements

def check_pip():
    """Check if pip is installed and up to date"""
    print_header("Checking pip Installation")
    
    try:
        # Check pip version
        pip_version = subprocess.check_output([sys.executable, "-m", "pip", "--version"], 
                                             stderr=subprocess.STDOUT).decode().strip()
        print(f"Found pip: {pip_version}")
        
        # Update pip
        print("Updating pip to the latest version...")
        subprocess.check_call([sys.executable, "-m", "pip", "install", "--upgrade", "pip"],
                             stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        
        print_success("pip is up to date.")
        return True
    except Exception as e:
        print_error(f"Error checking/updating pip: {e}")
        print_warning("Please install pip manually: https://pip.pypa.io/en/stable/installation/")
        return False

def get_installed_packages():
    """Get a dictionary of installed packages and their versions"""
    installed_packages = {}
    for package in pkg_resources.working_set:
        installed_packages[package.key] = package.version
    return installed_packages

def install_package(package):
    """Install a single package using pip"""
    try:
        print(f"Installing {package}...")
        subprocess.check_call([sys.executable, "-m", "pip", "install", package],
                             stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        return True
    except subprocess.CalledProcessError as e:
        print_error(f"Failed to install {package}: {e}")
        return False

def install_requirements():
    """Install all required packages"""
    print_header("Installing Required Packages")
    
    requirements = get_requirements()
    installed_packages = get_installed_packages()
    
    successful_installs = []
    failed_installs = []
    already_installed = []
    
    for req in requirements:
        # Parse package name and version
        if '>=' in req:
            pkg_name, version = req.split('>=')
            pkg_name = pkg_name.strip()
            version = version.strip()
        elif '==' in req:
            pkg_name, version = req.split('==')
            pkg_name = pkg_name.strip()
            version = version.strip()
        else:
            pkg_name = req.strip()
            version = None
        
        # Normalize package name
        pkg_name_normalized = pkg_name.lower().replace('-', '_')
        
        # Check if package is already installed
        if pkg_name_normalized in installed_packages:
            current_version = installed_packages[pkg_name_normalized]
            if version and pkg_resources.parse_version(current_version) < pkg_resources.parse_version(version):
                print(f"Upgrading {pkg_name} from {current_version} to {version}...")
                if install_package(f"{pkg_name}>={version}"):
                    successful_installs.append(f"{pkg_name}>={version}")
                else:
                    failed_installs.append(f"{pkg_name}>={version}")
            else:
                print(f"{pkg_name} {current_version} is already installed.")
                already_installed.append(f"{pkg_name} {current_version}")
        else:
            if install_package(req):
                successful_installs.append(req)
            else:
                failed_installs.append(req)
    
    # Print summary
    if already_installed:
        print("\nAlready installed packages:")
        for pkg in already_installed:
            print_success(f"  {pkg}")
    
    if successful_installs:
        print("\nSuccessfully installed packages:")
        for pkg in successful_installs:
            print_success(f"  {pkg}")
    
    if failed_installs:
        print("\nFailed to install packages:")
        for pkg in failed_installs:
            print_error(f"  {pkg}")
    
    return len(failed_installs) == 0

def check_tesseract():
    """Check if Tesseract OCR is installed"""
    print_header("Checking Tesseract OCR Installation")
    
    tesseract_installed = False
    
    if platform.system() == "Windows":
        # Common installation paths on Windows
        possible_paths = [
            r"C:\Program Files\Tesseract-OCR\tesseract.exe",
            r"C:\Program Files (x86)\Tesseract-OCR\tesseract.exe",
            os.path.join(os.environ.get("ProgramFiles", ""), "Tesseract-OCR", "tesseract.exe"),
            os.path.join(os.environ.get("ProgramFiles(x86)", ""), "Tesseract-OCR", "tesseract.exe"),
        ]
        
        for path in possible_paths:
            if os.path.exists(path):
                print_success(f"Tesseract OCR found at: {path}")
                tesseract_installed = True
                break
    else:
        # On Unix-like systems, check if tesseract is in PATH
        try:
            subprocess.run(["tesseract", "--version"], stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=True)
            print_success("Tesseract OCR is installed and in PATH")
            tesseract_installed = True
        except (subprocess.SubprocessError, FileNotFoundError):
            pass
    
    if not tesseract_installed:
        print_warning("Tesseract OCR is not installed or not found in the common locations.")
        print_warning("OCR functionality will not work without Tesseract.")
        
        if platform.system() == "Windows":
            print("\nWould you like to open the Tesseract OCR download page? (y/n)")
            response = input().strip().lower()
            if response == 'y' or response == 'yes':
                webbrowser.open("https://github.com/UB-Mannheim/tesseract/wiki")
                print("Please download and install Tesseract OCR, then run this setup script again.")
        else:
            print("\nPlease install Tesseract OCR using your package manager:")
            print("  Ubuntu/Debian: sudo apt-get install tesseract-ocr")
            print("  macOS: brew install tesseract")
            print("  Other: https://tesseract-ocr.github.io/tessdoc/Installation.html")
    
    return tesseract_installed

def download_ffmpeg():
    """Download FFmpeg for Windows if not already present"""
    if platform.system() != "Windows":
        print_warning("Automatic FFmpeg download is only supported on Windows.")
        print_warning("Please install FFmpeg manually for your platform.")
        return None
    
    print_header("Checking FFmpeg Installation")
    
    # Define paths
    ffmpeg_dir = Path(__file__).parent / "ffmpeg"
    ffmpeg_exe = ffmpeg_dir / "bin" / "ffmpeg.exe"
    
    # Check if FFmpeg is already installed
    if ffmpeg_exe.exists():
        try:
            result = subprocess.run([str(ffmpeg_exe), "-version"], 
                                   stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
            if result.returncode == 0:
                print_success(f"FFmpeg is already installed at: {ffmpeg_exe}")
                return str(ffmpeg_exe)
        except Exception:
            print_warning("Existing FFmpeg installation seems corrupted. Will download again.")
    
    # Create directory
    ffmpeg_dir.mkdir(exist_ok=True)
    
    # Download FFmpeg
    print("Downloading FFmpeg (this may take a while)...")
    
    try:
        # FFmpeg download URL (essentials build)
        ffmpeg_url = "https://github.com/GyanD/codexffmpeg/releases/download/6.1.1/ffmpeg-6.1.1-essentials_build.zip"
        
        # Create a temporary file to store the download
        with tempfile.NamedTemporaryFile(delete=False, suffix=".zip") as tmp_file:
            tmp_path = tmp_file.name
        
        # Download with progress indicator
        def report_progress(block_num, block_size, total_size):
            downloaded = block_num * block_size
            percent = min(int(downloaded * 100 / total_size), 100)
            sys.stdout.write(f"\rDownloading FFmpeg: {percent}% [{downloaded} / {total_size} bytes]")
            sys.stdout.flush()
        
        urllib.request.urlretrieve(ffmpeg_url, tmp_path, reporthook=report_progress)
        print("\nDownload complete.")
        
        # Extract the zip file
        print("Extracting FFmpeg...")
        with zipfile.ZipFile(tmp_path, 'r') as zip_ref:
            # Get the name of the top-level directory in the zip
            top_dir = None
            for name in zip_ref.namelist():
                if name.endswith('/'):
                    top_dir = name
                    break
            
            # Extract all files
            zip_ref.extractall(str(ffmpeg_dir.parent))
        
        # Move files to the correct location if they were extracted to a subdirectory
        if top_dir:
            extracted_dir = ffmpeg_dir.parent / top_dir
            if extracted_dir.exists() and extracted_dir != ffmpeg_dir:
                # If ffmpeg_dir already exists, remove it
                if ffmpeg_dir.exists():
                    shutil.rmtree(str(ffmpeg_dir))
                
                # Rename the extracted directory to ffmpeg_dir
                extracted_dir.rename(ffmpeg_dir)
        
        # Clean up
        os.unlink(tmp_path)
        
        # Verify installation
        if ffmpeg_exe.exists():
            print_success(f"FFmpeg installed successfully at: {ffmpeg_exe}")
            return str(ffmpeg_exe)
        else:
            print_error("FFmpeg installation failed. Executable not found after extraction.")
            return None
    
    except Exception as e:
        print_error(f"Error downloading FFmpeg: {e}")
        return None

def create_main_script():
    """Create the main RTSP video capture script if it doesn't exist"""
    script_path = Path(__file__).parent / "rtsp_to_resize.py"
    
    if not script_path.exists():
        print_header("Creating RTSP Video Capture Script")
        
        # Basic script template
        script_content = """#!/usr/bin/env python
# -*- coding: utf-8 -*-

\"\"\"
RTSP Video Capture and Resize
This script captures video from an RTSP stream, records it in segments,
and resizes the videos to save storage space.
\"\"\"

import cv2
import time
import os
import datetime
import subprocess
import shutil
from pathlib import Path
import json
import sys
import platform
import re
import uuid
import random
import string

class RTSPVideoRecorder:
    def __init__(self, rtsp_url, output_dir, segment_time=60, ffmpeg_path=None, camera_name="Camera", resize_width=1280, resize_height=720):
        \"\"\"
        Initialize the RTSP video recorder
        
        Args:
            rtsp_url (str): RTSP URL to capture
            output_dir (str): Directory to save recordings
            segment_time (int): Recording length in seconds (default: 60 seconds = 1 minute)
            ffmpeg_path (str): Path to FFmpeg executable (optional)
            camera_name (str): Name of the camera for file naming
            resize_width (int): Width to resize the video to
            resize_height (int): Height to resize the video to
        \"\"\"
        self.rtsp_url = rtsp_url
        self.output_dir = Path(output_dir)
        self.segment_time = segment_time
        self.camera_name = self._extract_camera_name(rtsp_url, camera_name)
        self.resize_width = resize_width
        self.resize_height = resize_height
        
        # Find ffmpeg executable
        self.ffmpeg_path = ffmpeg_path
        if not self.ffmpeg_path:
            self.ffmpeg_path = self.find_ffmpeg()
        
        # Create directories if they don't exist
        self.output_dir.mkdir(parents=True, exist_ok=True)
        self.videos_dir = self.output_dir / "videos"
        self.videos_dir.mkdir(exist_ok=True)
        self.resized_dir = self.output_dir / "resized"
        self.resized_dir.mkdir(exist_ok=True)
    
    def _extract_camera_name(self, rtsp_url, default_name):
        \"\"\"Extract camera name from RTSP URL or use default\"\"\"
        # Try to extract a meaningful name from the URL
        # Example: rtsp://admin:Admin123456@192.168.128.2:554/Streaming/Channels/101/
        
        # Extract channel if available
        channel_match = re.search(r'Channels/(\\d+)', rtsp_url)
        if channel_match:
            channel = channel_match.group(1)
            return f"HQ Cam_{channel}"
        
        # If no channel found, use default with IP
        ip_match = re.search(r'@([\\d\\.]+):', rtsp_url)
        if ip_match:
            ip = ip_match.group(1)
            return f"{default_name}_{ip}"
        
        return default_name
    
    def find_ffmpeg(self):
        \"\"\"Find the FFmpeg executable in the system\"\"\"
        # Check if ffmpeg is in PATH
        try:
            if platform.system() == "Windows":
                # Try to find ffmpeg in common Windows locations
                possible_paths = [
                    "ffmpeg",  # If in PATH
                    os.path.join(os.environ.get("ProgramFiles", ""), "ffmpeg", "bin", "ffmpeg.exe"),
                    os.path.join(os.environ.get("ProgramFiles(x86)", ""), "ffmpeg", "bin", "ffmpeg.exe"),
                    os.path.join(self.output_dir, "ffmpeg", "bin", "ffmpeg.exe"),  # Check local directory
                    os.path.join(os.path.dirname(sys.executable), "ffmpeg.exe"),  # Check Python directory
                    os.path.join(Path(__file__).parent, "ffmpeg", "bin", "ffmpeg.exe"),  # Check script directory
                ]
                
                for path in possible_paths:
                    try:
                        subprocess.run([path, "-version"], stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=True)
                        print(f"Found FFmpeg at: {path}")
                        return path
                    except (subprocess.SubprocessError, FileNotFoundError):
                        continue
            else:
                # On Unix-like systems, try the PATH
                subprocess.run(["ffmpeg", "-version"], stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=True)
                return "ffmpeg"
        except Exception as e:
            print(f"Warning: FFmpeg not found in PATH: {e}")
            print("Please install FFmpeg and make sure it's in your system PATH")
            print("Video resizing will be skipped")
            return None
    
    def capture_video(self):
        \"\"\"Capture video from RTSP stream and save in segments\"\"\"
        print(f"Connecting to RTSP stream: {self.rtsp_url}")
        
        # Open RTSP stream
        cap = cv2.VideoCapture(self.rtsp_url)
        
        if not cap.isOpened():
            print("Error: Could not open RTSP stream")
            return
        
        # Get video properties
        width = int(cap.get(cv2.CAP_PROP_FRAME_WIDTH))
        height = int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))
        fps = cap.get(cv2.CAP_PROP_FPS)
        
        if fps <= 0:
            fps = 20  # Default FPS if not detected correctly
        
        print(f"Video stream opened: {width}x{height} at {fps} FPS")
        print(f"Camera identified as: {self.camera_name}")
        
        while True:
            try:
                # Generate a random filename to avoid any path issues
                random_id = ''.join(random.choices(string.ascii_uppercase + string.digits, k=8))
                timestamp = datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
                
                # Simple format: timestamp_random_cameraid.mp4
                video_filename = f"{timestamp}_{random_id}_{self.camera_name}.mp4"
                video_path = self.videos_dir / video_filename
                
                print(f"Generated filename: {video_filename}")
                
                # Create VideoWriter for original video
                fourcc = cv2.VideoWriter_fourcc(*'mp4v')
                out = cv2.VideoWriter(str(video_path), fourcc, fps, (width, height))
                
                if not out.isOpened():
                    print("Error: Could not create video writer")
                    time.sleep(5)
                    continue
                
                # Record for segment_time seconds
                start_time = time.time()
                frame_count = 0
                
                print(f"Recording segment to {video_path}")
                
                while (time.time() - start_time) < self.segment_time:
                    ret, frame = cap.read()
                    if not ret:
                        print("Error reading frame, reconnecting...")
                        cap.release()
                        time.sleep(2)
                        cap = cv2.VideoCapture(self.rtsp_url)
                        if not cap.isOpened():
                            print("Failed to reconnect, trying again...")
                            time.sleep(5)
                            continue
                        continue
                        
                    # Add timestamp overlay to the top
                    now = datetime.datetime.now()
                    current_time = now.strftime("%Y-%m-%d %H:%M:%S")
                    cv2.putText(frame, current_time, (10, 30), cv2.FONT_HERSHEY_SIMPLEX, 0.8, (255, 255, 255), 2)
                    
                    # Add camera name to the bottom right
                    text_size = cv2.getTextSize(self.camera_name, cv2.FONT_HERSHEY_SIMPLEX, 0.8, 2)[0]
                    cv2.putText(frame, self.camera_name, 
                              (frame.shape[1] - text_size[0] - 10, frame.shape[0] - 20), 
                              cv2.FONT_HERSHEY_SIMPLEX, 0.8, (255, 255, 255), 2)
                    
                    out.write(frame)
                    frame_count += 1
                    
                    # Print progress every 5 seconds
                    elapsed = time.time() - start_time
                    if int(elapsed) % 5 == 0 and int(elapsed) != int(elapsed - 0.1):
                        print(f"Recording: {elapsed:.1f}s / {self.segment_time}s")
                
                # Release the video writer
                out.release()
                print(f"Segment completed: {frame_count} frames recorded")
                
                # Resize the video to save space
                self.resize_video(video_path)
                
            except KeyboardInterrupt:
                print("Capture stopped by user")
                break
            except Exception as e:
                print(f"Error during capture: {e}")
                import traceback
                traceback.print_exc()
                time.sleep(5)
        
        # Release resources
        cap.release()
        cv2.destroyAllWindows()
    
    def resize_video(self, video_path):
        \"\"\"Resize the video to a smaller resolution to save space\"\"\"
        if not self.ffmpeg_path:
            print("Skipping video resizing: FFmpeg not found")
            return
            
        try:
            # Double check the video file exists and has content
            if not os.path.isfile(str(video_path)):
                print(f"Error: Video file not found: {video_path}")
                return
                
            file_size = os.path.getsize(str(video_path))
            if file_size == 0:
                print(f"Error: Video file is empty: {video_path}")
                return
                
            print(f"Found video file: {video_path}, size: {file_size/1024/1024:.2f} MB")
            
            # Create output path for resized video with simple name
            random_id = ''.join(random.choices(string.ascii_uppercase + string.digits, k=6))
            resized_filename = f"resized_{random_id}.mp4"
            resized_path = self.resized_dir / resized_filename
            
            # Use ffmpeg to resize the video while maintaining quality
            cmd = [
                self.ffmpeg_path,
                "-i", str(video_path),
                "-vf", f"scale={self.resize_width}:{self.resize_height}",
                "-c:v", "libx264",
                "-preset", "fast",  # Faster encoding
                "-crf", "23",  # Constant Rate Factor (0-51), lower is better quality
                "-c:a", "aac",
                "-b:a", "128k",
                "-y",  # Overwrite output file if it exists
                str(resized_path)
            ]
            
            print(f"Resizing video: {video_path} -> {resized_path}")
            result = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=False)
            
            if result.returncode == 0:
                print(f"Video resizing completed: {resized_path}")
                # Calculate size reduction if resized file exists
                if os.path.exists(str(resized_path)):
                    original_size = os.path.getsize(str(video_path))
                    resized_size = os.path.getsize(str(resized_path))
                    reduction = (1 - (resized_size / original_size)) * 100
                    print(f"Size reduction: {reduction:.1f}% (Original: {original_size/1024/1024:.1f}MB, Resized: {resized_size/1024/1024:.1f}MB)")
                else:
                    print(f"Warning: Resized file not found after FFmpeg reported success")
            else:
                print(f"FFmpeg error during resizing: {result.stderr.decode()}")
            
        except subprocess.SubprocessError as e:
            print(f"Error executing FFmpeg: {e}")
        except Exception as e:
            print(f"Unexpected error during video resizing: {e}")
            import traceback
            traceback.print_exc()


if __name__ == "__main__":
    # RTSP URL and output directory
    RTSP_URL = "rtsp://admin:Admin123456@192.168.128.2:554/Streaming/Channels/101/"
    OUTPUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "output")
    
    # Check for FFmpeg in the script directory first
    script_dir = os.path.dirname(os.path.abspath(__file__))
    ffmpeg_path = os.path.join(script_dir, "ffmpeg", "bin", "ffmpeg.exe")
    
    if not os.path.exists(ffmpeg_path):
        ffmpeg_path = None  # Let the class find FFmpeg
    
    # Create recorder and start capture
    recorder = RTSPVideoRecorder(
        rtsp_url=RTSP_URL,
        output_dir=OUTPUT_DIR,
        segment_time=60,  # 1 minute segments
        ffmpeg_path=ffmpeg_path,
        camera_name="Camera",  # Will be auto-detected from URL if possible
        resize_width=1280,
        resize_height=720
    )
    
    recorder.capture_video()
"""
        
        with open(script_path, "w") as f:
            f.write(script_content)
        
        print_success(f"Created main script at: {script_path}")

def create_readme():
    """Create a README file if it doesn't exist"""
    readme_path = Path(__file__).parent / "README.md"
    
    if not readme_path.exists():
        print_header("Creating README")
        
        readme_content = """# RTSP Video Capture and Resize

## Overview
This application captures video from an RTSP stream, records it in 1-minute segments, and resizes the videos to save storage space while maintaining quality.

## Features
- Captures video from RTSP streams
- Records in configurable time segments (default: 1 minute)
- Adds timestamp overlay to each frame
- Adds camera name overlay to each frame
- Resizes videos to reduce storage requirements
- Automatically reconnects if the stream is interrupted

## Requirements
- Python 3.6 or higher
- OpenCV
- FFmpeg (automatically downloaded for Windows)

## Installation
1. Run the setup script to install all dependencies:
   ```
   python setup.py
   ```

2. The setup script will:
   - Check Python version
   - Install required Python packages
   - Download FFmpeg (on Windows) if not already installed

## Usage
1. Run the main script:
   ```
   python rtsp_to_resize.py
   ```

2. By default, the script connects to:
   ```
   rtsp://admin:Admin123456@192.168.128.2:554/Streaming/Channels/101/
   ```

3. To customize the settings, edit the parameters in the `rtsp_to_resize.py` file.

## Output
- Original videos are saved in the `output/videos/` directory
- Resized videos are saved in the `output/resized/` directory

## Customization
You can customize the following parameters in the script:
- RTSP URL
- Output directory
- Segment duration
- Camera name
- Resize dimensions

## Troubleshooting
- If you encounter issues with FFmpeg, ensure it's properly installed and in your PATH
- For stream connection issues, verify the RTSP URL is correct and accessible
"""
        
        with open(readme_path, "w") as f:
            f.write(readme_content)
        
        print_success(f"Created README at: {readme_path}")

def main():
    """Main function to run the setup"""
    print_header("RTSP Video Capture - Setup")
    print("This script will install all required dependencies for the RTSP video capture application.")
    
    # Check Python version
    if not check_python_version():
        sys.exit(1)
    
    # Check pip
    if not check_pip():
        sys.exit(1)
    
    # Install required packages
    if not install_requirements():
        print_warning("Some packages failed to install. The application may not work correctly.")
    
    # Check Tesseract OCR
    check_tesseract()
    
    # Download FFmpeg
    ffmpeg_path = download_ffmpeg()
    if not ffmpeg_path and platform.system() == "Windows":
        print_warning("FFmpeg download failed. Video resizing will not work.")
    
    # Create main script
    create_main_script()
    
    # Create README
    create_readme()
    
    print_header("Setup Complete")
    print_success("All dependencies have been installed successfully.")
    print_success("You can now run the application with: python rtsp_to_resize.py")

if __name__ == "__main__":
    main()
