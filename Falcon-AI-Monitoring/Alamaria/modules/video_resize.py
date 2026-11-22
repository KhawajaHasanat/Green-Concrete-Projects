import subprocess
import logging
import os
import platform
import sys
from pathlib import Path
import time
import shutil
import cv2
import math

# Configure logging
logger = logging.getLogger(__name__)

class VideoResizer:
    """
    Class to handle video resizing using FFmpeg
    """
    def __init__(self, ffmpeg_path=None, resize_width=1280, resize_height=720):
        """
        Initialize the video resizer
        
        Args:
            ffmpeg_path (str): Path to FFmpeg executable (optional)
            resize_width (int): Width to resize the video to
            resize_height (int): Height to resize the video to
        """
        self.resize_width = resize_width
        self.resize_height = resize_height
        
        # Find ffmpeg executable
        self.ffmpeg_path = ffmpeg_path
        if not self.ffmpeg_path:
            self.ffmpeg_path = self.find_ffmpeg()
    
    def get_video_duration(self, input_path):
        """
        Get the duration of a video file using FFmpeg
        
        Args:
            input_path (str): Path to the video file
            
        Returns:
            str: Duration of the video in format HH:MM:SS.ms or "unknown" if failed
        """
        if not self.ffmpeg_path:
            logger.error("FFmpeg not found, cannot get video duration")
            return "unknown"
        
        try:
            input_path = Path(input_path)
            if not input_path.exists():
                logger.error(f"Video file not found: {input_path}")
                return "unknown"
            
            # Use FFmpeg to get the duration
            cmd = [
                self.ffmpeg_path,
                "-i", str(input_path),
                "-v", "quiet",
                "-show_entries", "format=duration",
                "-of", "csv=p=0",
                "-sexagesimal"
            ]
            
            process = subprocess.run(
                cmd,
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                text=True,
                check=False
            )
            
            if process.returncode == 0 and process.stdout.strip():
                duration = process.stdout.strip()
                logger.info(f"Video duration for {input_path.name}: {duration}")
                return duration
            else:
                logger.warning(f"Could not determine duration for {input_path}")
                return "unknown"
                
        except Exception as e:
            logger.error(f"Error getting video duration: {e}")
            return "unknown"
            
    def find_ffmpeg(self):
        """
        Find FFmpeg executable in the system
        
        Returns:
            str: Path to FFmpeg executable or None if not found
        """
        # Check if ffmpeg is in the path
        try:
            if platform.system() == "Windows":
                # On Windows, check if ffmpeg is in the path
                result = subprocess.run(["where", "ffmpeg"], capture_output=True, text=True)
                if result.returncode == 0:
                    return result.stdout.strip().split("\n")[0]
                
                # Check common installation locations
                common_paths = [
                    "ffmpeg\\bin\\ffmpeg.exe",
                    "D:\\FALCONS\\Falcon Backend\\ffmpeg-7.1.1-essentials_build\\bin\\ffmpeg.exe",
                    "C:\\Program Files\\ffmpeg\\bin\\ffmpeg.exe",
                    "C:\\ffmpeg\\bin\\ffmpeg.exe"
                ]
                
                for path in common_paths:
                    if os.path.exists(path):
                        return path
            else:
                # On Linux/Mac, check if ffmpeg is in the path
                result = subprocess.run(["which", "ffmpeg"], capture_output=True, text=True)
                if result.returncode == 0:
                    return result.stdout.strip()
                
            return None
        except Exception as e:
            logger.error(f"Error finding FFmpeg: {e}")
            return None
            
    def get_ffprobe_path(self):
        """
        Get the path to ffprobe based on the ffmpeg path
        
        Returns:
            str: Path to ffprobe executable or None if not found
        """
        if not self.ffmpeg_path:
            return None
            
        # Try to derive ffprobe path from ffmpeg path
        ffprobe_path = self.ffmpeg_path.replace("ffmpeg", "ffprobe")
        
        # Check if the derived path exists
        if os.path.exists(ffprobe_path):
            return ffprobe_path
            
        # If not, try to find ffprobe in the same directory
        ffmpeg_dir = os.path.dirname(self.ffmpeg_path)
        potential_ffprobe = os.path.join(ffmpeg_dir, "ffprobe.exe" if platform.system() == "Windows" else "ffprobe")
        
        if os.path.exists(potential_ffprobe):
            return potential_ffprobe
            
        # If we still can't find it, try to find it in PATH
        try:
            if platform.system() == "Windows":
                result = subprocess.run(["where", "ffprobe"], capture_output=True, text=True)
            else:
                result = subprocess.run(["which", "ffprobe"], capture_output=True, text=True)
                
            if result.returncode == 0:
                return result.stdout.strip().split("\n")[0]
        except Exception as e:
            logger.error(f"Error finding ffprobe: {e}")
            
        logger.warning("Could not find ffprobe executable. Frame rate detection will be disabled.")
        return None
        
    def get_video_length_opencv(self, video_path):
        """
        Get the length of a video file using OpenCV
        
        Args:
            video_path (str): Path to the video file
            
        Returns:
            tuple: (formatted_length, duration_seconds) where formatted_length is in HH:MM:SS format
        """
        try:
            # Open the video file
            cap = cv2.VideoCapture(str(video_path))
            
            if not cap.isOpened():
                logger.error(f"Could not open video file: {video_path}")
                return "00:00:00", 0
            
            # Get the frame count and frames per second (FPS)
            frame_count = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
            fps = cap.get(cv2.CAP_PROP_FPS)
            
            if fps <= 0:
                logger.error(f"Invalid FPS value: {fps}")
                cap.release()
                return "00:00:00", 0
            
            # Calculate the total duration in seconds
            duration_seconds = frame_count / fps
            
            # Convert seconds to hours, minutes, and seconds
            hours = math.floor(duration_seconds / 3600)
            minutes = math.floor((duration_seconds % 3600) / 60)
            seconds = math.floor(duration_seconds % 60)
            
            # Format the result in HH:MM:SS
            formatted_length = f"{hours:02d}:{minutes:02d}:{seconds:02d}"
            
            # Release the video object
            cap.release()
            
            logger.info(f"Video length calculated using OpenCV: {formatted_length} ({duration_seconds:.2f} seconds)")
            return formatted_length, duration_seconds
            
        except Exception as e:
            logger.error(f"Error calculating video length with OpenCV: {e}")
            return "00:00:00", 0
    
    def resize_video(self, input_path, output_dir, delete_original=False, run_falcon_detection=False, model_path='yolo11l.pt'):
        """
        Resize the video to a smaller resolution to save space and optionally run falcon detection
        
        Args:
            input_path (str): Path to the input video file
            output_dir (str): Directory to save the resized video
            delete_original (bool): Whether to delete the original video file after successful resizing
            run_falcon_detection (bool): Whether to run falcon detection on the resized video
            model_path (str): Path to the YOLOv8 model for falcon detection
            
        Returns:
            tuple: (success, output_path, duration, summary) - success is True if resize was successful
        """
        if not self.ffmpeg_path:
            logger.error("FFmpeg not found, cannot resize video")
            return False, None, "unknown", {"error": "FFmpeg not found"}
        
        try:
            input_path = Path(input_path)
            output_dir = Path(output_dir)
            output_dir.mkdir(exist_ok=True, parents=True)
            
            output_path = output_dir / input_path.name
            
            logger.info(f"Resizing video: {input_path} to {output_path}")
            
            # Get input file size
            input_size = input_path.stat().st_size
            input_size_mb = input_size / (1024 * 1024)
            
            # First, get the duration and frame rate of the input video
            info_cmd = [
                self.ffmpeg_path,
                "-i", str(input_path),
                "-v", "quiet",
                "-print_format", "json",
                "-show_format",
                "-show_streams"
            ]
            
            info_process = subprocess.run(
                info_cmd,
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                text=True,
                check=False
            )
            
            input_duration = "unknown"
            input_frame_rate = "unknown"
            
            # Extract duration using simpler method as fallback
            duration_cmd = [
                self.ffmpeg_path,
                "-i", str(input_path),
                "-v", "quiet",
                "-show_entries", "format=duration",
                "-of", "csv=p=0",
                "-sexagesimal"
            ]
            
            duration_process = subprocess.run(
                duration_cmd,
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                text=True,
                check=False
            )
            
            if duration_process.returncode == 0:
                input_duration = duration_process.stdout.strip()
                logger.info(f"Input video duration: {input_duration}")
            
            # Get frame rate using ffprobe with better error handling
            ffprobe_path = self.get_ffprobe_path()
            input_frame_rate = 30.0  # Default fallback
            
            if ffprobe_path:
                logger.info(f"Using ffprobe at: {ffprobe_path}")
                try:
                    fps_cmd = [
                        ffprobe_path,
                        "-v", "quiet",
                        "-select_streams", "v:0",
                        "-show_entries", "stream=r_frame_rate",
                        "-of", "csv=p=0",
                        str(input_path)
                    ]
                    
                    fps_process = subprocess.run(
                        fps_cmd,
                        stdout=subprocess.PIPE,
                        stderr=subprocess.PIPE,
                        text=True,
                        check=False,
                        timeout=30  # Add timeout
                    )
                    
                    if fps_process.returncode == 0 and fps_process.stdout.strip():
                        fps_output = fps_process.stdout.strip()
                        if fps_output and fps_output != '0/0':
                            if '/' in fps_output:
                                num, den = fps_output.split('/')
                                if float(den) != 0:
                                    input_frame_rate = float(num) / float(den)
                                    logger.info(f"Detected frame rate: {input_frame_rate} fps")
                                else:
                                    logger.warning("Invalid frame rate detected, using default")
                            else:
                                input_frame_rate = float(fps_output)
                                logger.info(f"Detected frame rate: {input_frame_rate} fps")
                        else:
                            logger.warning("Empty or invalid frame rate, using default")
                    else:
                        logger.warning("Could not detect frame rate using ffprobe")
                        
                except subprocess.TimeoutExpired:
                    logger.error("ffprobe timeout, using default frame rate")
                except Exception as e:
                    logger.error(f"Error getting frame rate: {e}")
                    logger.info("Continuing with default frame rate")
            else:
                logger.warning("ffprobe not found, using default frame rate")
            
            # Build FFmpeg command with proper error handling and metadata fixing
            cmd = [
                self.ffmpeg_path,
                "-i", str(input_path),
                "-vf", f"scale={self.resize_width}:{self.resize_height}",
                "-c:v", "libx264",
                "-preset", "medium",
                "-crf", "23",
                "-b:v", "1000k",
                "-maxrate", "1500k",
                "-bufsize", "2000k",
                "-avoid_negative_ts", "make_zero",  # Fix timestamp issues
                "-fflags", "+genpts",  # Generate presentation timestamps
                "-r", "30",  # Force frame rate to 30fps
                "-y",  # Overwrite output file
                str(output_path)
            ]
            
            if input_frame_rate != "unknown":
                cmd.extend(["-r", str(input_frame_rate)])
            
            # Record processing start time
            start_time = time.time()
            
            # Check if output file already exists and remove it
            if output_path.exists():
                try:
                    output_path.unlink()
                    logger.info(f"Removed existing output file: {output_path}")
                except Exception as e:
                    logger.warning(f"Could not remove existing output file: {e}")
            
            # Run FFmpeg command with timeout
            logger.info(f"Running FFmpeg command: {' '.join(cmd)}")
            
            try:
                process = subprocess.run(
                    cmd,
                    stdout=subprocess.PIPE,
                    stderr=subprocess.PIPE,
                    text=True,
                    check=False,
                    timeout=300  # 5 minute timeout
                )
            except subprocess.TimeoutExpired:
                logger.error("FFmpeg process timed out")
                return False, None, "unknown", {"error": "FFmpeg timeout"}
            except Exception as e:
                logger.error(f"Error running FFmpeg: {e}")
                return False, None, "unknown", {"error": str(e)}
            
            if process.returncode != 0:
                logger.error(f"FFmpeg error: {process.stderr}")
                return False, None, "unknown", {"error": process.stderr}
            
            # Get the duration of the output video
            duration_cmd = [
                self.ffmpeg_path,
                "-i", str(output_path),
                "-v", "quiet",
                "-show_entries", "format=duration",
                "-of", "csv=p=0",
                "-sexagesimal"
            ]
            
            duration_process = subprocess.run(
                duration_cmd,
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                text=True,
                check=False
            )
            
            output_duration = "unknown"
            if duration_process.returncode == 0:
                output_duration = duration_process.stdout.strip()
            
            # Get output file size
            output_size = output_path.stat().st_size
            output_size_mb = output_size / (1024 * 1024)
            
            # Calculate size reduction percentage
            size_reduction_percent = ((input_size - output_size) / input_size) * 100 if input_size > 0 else 0
            
            # Calculate processing time
            processing_time = time.time() - start_time
            
            # Get video length using OpenCV for more accurate frame-based calculation
            input_length_formatted, input_length_seconds = self.get_video_length_opencv(input_path)
            output_length_formatted, output_length_seconds = self.get_video_length_opencv(output_path)
            
            # Create summary
            summary = {
                "input_file": str(input_path),
                "output_file": str(output_path),
                "input_duration": input_duration,
                "output_duration": output_duration,
                "input_size_mb": round(input_size_mb, 2),
                "output_size_mb": round(output_size_mb, 2),
                "size_reduction_percent": round(size_reduction_percent, 2),
                "processing_time_seconds": round(processing_time, 2),
                "frame_rate": input_frame_rate,
                "resolution": f"{self.resize_width}x{self.resize_height}",
                "input_length_opencv": input_length_formatted,
                "output_length_opencv": output_length_formatted,
                "input_length_seconds": round(input_length_seconds, 2),
                "output_length_seconds": round(output_length_seconds, 2)
            }
            
            logger.info(f"Successfully resized video to: {output_path}")
            logger.info(f"Input video duration: {input_duration}")
            logger.info(f"Output video duration: {output_duration}")
            logger.info(f"Input video length (OpenCV): {input_length_formatted} ({input_length_seconds:.2f} seconds)")
            logger.info(f"Output video length (OpenCV): {output_length_formatted} ({output_length_seconds:.2f} seconds)")
            logger.info(f"Input size: {input_size_mb:.2f} MB")
            logger.info(f"Output size: {output_size_mb:.2f} MB")
            logger.info(f"Size reduction: {size_reduction_percent:.2f}%")
            logger.info(f"Processing time: {processing_time:.2f} seconds")
            
            # Delete original file if requested
            if delete_original and output_path.exists():
                try:
                    input_path.unlink()
                    logger.info(f"Deleted original video file: {input_path}")
                    summary["original_deleted"] = True
                except Exception as e:
                    logger.error(f"Failed to delete original video file: {e}")
                    summary["original_deleted"] = False
            
            # Run falcon detection if requested
            if run_falcon_detection:
                try:
                    # Import here to avoid circular imports
                    from modules.falcon_detector import FalconDetector
                    
                    # Create output directory for falcon detection
                    falcon_output_dir = Path(output_dir).parent / "falcon_detection"
                    falcon_output_dir.mkdir(exist_ok=True, parents=True)
                    
                    # Initialize falcon detector
                    logger.info(f"Initializing falcon detector with model: {model_path}")
                    detector = FalconDetector(model_path=model_path, output_dir=falcon_output_dir)
                    
                    # Process the resized video
                    falcon_output_video = falcon_output_dir / f"detection_{output_path.name}"
                    logger.info(f"Running falcon detection on {output_path}")
                    detection_result = detector.process_video(output_path, falcon_output_video)
                    
                    if detection_result:
                        logger.info(f"Falcon detection completed successfully. Output: {detection_result}")
                        summary["falcon_detection"] = {
                            "status": "success",
                            "output_video": detection_result,
                            "output_dir": str(falcon_output_dir)
                        }
                    else:
                        logger.error("Falcon detection failed")
                        summary["falcon_detection"] = {
                            "status": "failed"
                        }
                except Exception as e:
                    logger.error(f"Error running falcon detection: {e}")
                    import traceback
                    logger.error(traceback.format_exc())
                    summary["falcon_detection"] = {
                        "status": "error",
                        "error": str(e)
                    }
            
            return True, str(output_path), output_duration, summary
            
        except Exception as e:
            logger.error(f"Error resizing video: {e}")
            import traceback
            logger.error(traceback.format_exc())
            return False, None, "unknown", {"error": str(e)}
