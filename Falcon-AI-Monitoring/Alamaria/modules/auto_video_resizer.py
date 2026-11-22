import os
import time
import logging
import threading
import signal
import atexit
from pathlib import Path
from watchdog.observers import Observer
from watchdog.events import FileSystemEventHandler
from modules.video_resize import VideoResizer

# Configure logging
logger = logging.getLogger(__name__)

# Global registry of active resizers for cleanup
active_resizers = []

class VideoFileHandler(FileSystemEventHandler):
    """
    Handler for video file events to automatically resize new videos
    """
    def __init__(self, watch_dir, output_dir, ffmpeg_path=None, 
                 resize_width=1280, resize_height=720, 
                 delete_original=True, file_extensions=None):
        """
        Initialize the video file handler
        
        Args:
            watch_dir (str): Directory to watch for new videos
            output_dir (str): Directory to save resized videos
            ffmpeg_path (str): Path to FFmpeg executable
            resize_width (int): Width to resize videos to
            resize_height (int): Height to resize videos to
            delete_original (bool): Whether to delete original videos after resizing
            file_extensions (list): List of file extensions to process
        """
        self.watch_dir = Path(watch_dir)
        self.output_dir = Path(output_dir)
        self.output_dir.mkdir(exist_ok=True, parents=True)
        
        self.resizer = VideoResizer(
            ffmpeg_path=ffmpeg_path,
            resize_width=resize_width,
            resize_height=resize_height
        )
        
        self.delete_original = delete_original
        self.file_extensions = file_extensions or ['.mp4', '.avi', '.mkv']
        self.processing_files = set()
        self.lock = threading.Lock()
        self.pending_files = []
        
    def on_created(self, event):
        """
        Handle file creation events
        
        Args:
            event: File system event
        """
        if not event.is_directory:
            file_path = Path(event.src_path)
            
            # Check if the file has a video extension
            if file_path.suffix.lower() in self.file_extensions:
                logger.info(f"New video file detected: {file_path}")
                # Add to pending files list
                with self.lock:
                    self.pending_files.append(file_path)
                
                # Process the file in a separate thread to avoid blocking
                threading.Thread(
                    target=self._process_video_file,
                    args=(file_path,),
                    daemon=False  # Non-daemon thread so it completes even if main thread exits
                ).start()
    
    def _process_video_file(self, file_path):
        """
        Process a video file (resize and optionally delete original)
        
        Args:
            file_path (Path): Path to the video file
        """
        # Check if file is already being processed
        with self.lock:
            if file_path in self.processing_files:
                logger.debug(f"File {file_path} is already being processed")
                return
            self.processing_files.add(file_path)
        
        try:
            # Wait for the file to be completely written
            self._wait_for_file_completion(file_path)
            
            logger.info(f"Processing new video file: {file_path}")
            
            # Resize the video
            success, output_path, duration, summary = self.resizer.resize_video(
                file_path, 
                self.output_dir,
                delete_original=self.delete_original
            )
            
            if success:
                logger.info(f"Successfully resized video: {file_path} -> {output_path}")
                logger.info(f"Size reduction: {summary.get('size_reduction_percent', 0):.2f}%")
                
                if self.delete_original and summary.get('original_deleted', False):
                    logger.info(f"Original video deleted: {file_path}")
            else:
                logger.error(f"Failed to resize video: {file_path}")
                logger.error(f"Error: {summary.get('error', 'Unknown error')}")
        
        except Exception as e:
            logger.error(f"Error processing video file {file_path}: {e}")
        
        finally:
            # Remove file from processing set
            with self.lock:
                if file_path in self.processing_files:
                    self.processing_files.remove(file_path)
                if file_path in self.pending_files:
                    self.pending_files.remove(file_path)
    
    def _wait_for_file_completion(self, file_path, timeout=60, check_interval=1, stable_count=3):
        """
        Wait for a file to be completely written
        
        Args:
            file_path (Path): Path to the file
            timeout (int): Maximum time to wait in seconds
            check_interval (int): Interval between size checks in seconds
            stable_count (int): Number of consecutive stable size checks required
        
        Returns:
            bool: True if file is complete, False if timeout
        """
        start_time = time.time()
        last_size = -1
        stable_iterations = 0
        
        # Add an initial delay to ensure the file has started being written
        time.sleep(3)
        
        while time.time() - start_time < timeout:
            try:
                current_size = file_path.stat().st_size
                
                # If the file size hasn't changed, count as stable iteration
                if current_size == last_size and current_size > 0:
                    stable_iterations += 1
                    logger.debug(f"File {file_path} size stable for {stable_iterations} checks")
                    
                    # Only consider complete after multiple stable checks
                    if stable_iterations >= stable_count:
                        logger.info(f"File {file_path} appears to be complete after {stable_iterations} stable size checks")
                        # Add a final delay to ensure file is fully written
                        time.sleep(2)
                        return True
                else:
                    # Reset counter if size changed
                    stable_iterations = 0
                
                last_size = current_size
                time.sleep(check_interval)
                
            except FileNotFoundError:
                logger.warning(f"File {file_path} was deleted while waiting for completion")
                return False
            except Exception as e:
                logger.error(f"Error checking file size: {e}")
                time.sleep(check_interval)
        
        logger.warning(f"Timeout waiting for file {file_path} to complete")
        return False
    
    def process_pending_files(self):
        """Process any pending files that haven't been processed yet"""
        with self.lock:
            pending = list(self.pending_files)
        
        for file_path in pending:
            logger.info(f"Processing pending file: {file_path}")
            self._process_video_file(file_path)


class AutoVideoResizer:
    """
    Automatically resize videos in a directory
    """
    def __init__(self, watch_dir, output_dir, ffmpeg_path=None, 
                 resize_width=1280, resize_height=720, 
                 delete_original=True, file_extensions=None, min_file_age_seconds=2):
        """
        Initialize the auto video resizer
        
        Args:
            watch_dir (str or list): Directory or list of directories to watch for new videos
            output_dir (str): Directory to save resized videos
            ffmpeg_path (str): Path to FFmpeg executable
            resize_width (int): Width to resize videos to
            resize_height (int): Height to resize videos to
            delete_original (bool): Whether to delete original videos after resizing
            file_extensions (list): List of file extensions to watch for
            min_file_age_seconds (int): Minimum age of file in seconds before processing
        """
        self.output_dir = Path(output_dir)
        self.output_dir.mkdir(exist_ok=True, parents=True)
        
        if isinstance(watch_dir, list):
            self.watch_dirs = [Path(dir) for dir in watch_dir]
        else:
            self.watch_dirs = [Path(watch_dir)]
        
        self.resize_width = resize_width
        self.resize_height = resize_height
        self.delete_original = delete_original
        self.file_extensions = file_extensions or ['.mp4', '.avi', '.mkv']
        self.min_file_age_seconds = min_file_age_seconds
        self.lock = threading.Lock()
        self.pending_files = []
        
        self.handler = VideoFileHandler(
            watch_dir=self.watch_dirs[0],
            output_dir=output_dir,
            ffmpeg_path=ffmpeg_path,
            resize_width=resize_width,
            resize_height=resize_height,
            delete_original=delete_original,
            file_extensions=file_extensions
        )
        
        self.observer = None
        self.is_running = False
        
        # Register this resizer for cleanup
        global active_resizers
        active_resizers.append(self)
    
    def start(self):
        """
        Start watching the directory for new videos
        """
        if self.is_running:
            logger.warning("Auto video resizer is already running")
            return
        
        try:
            logger.info(f"Starting auto video resizer, watching: {', '.join([str(dir) for dir in self.watch_dirs])}")
            logger.info(f"Resized videos will be saved to: {self.output_dir}")
            
            self.observer = Observer()
            for watch_dir in self.watch_dirs:
                self.observer.schedule(self.handler, str(watch_dir), recursive=True)
            self.observer.start()
            self.is_running = True
            
            # Process existing files in the directory
            self._process_existing_files()
            
        except Exception as e:
            logger.error(f"Error starting auto video resizer: {e}")
    
    def stop(self):
        """
        Stop watching the directory
        """
        if not self.is_running:
            return
        
        try:
            # Process any pending files before stopping
            logger.info("Processing pending files before stopping...")
            self.handler.process_pending_files()
            
            if self.observer:
                self.observer.stop()
                self.observer.join()
                self.observer = None
            
            self.is_running = False
            logger.info("Stopped auto video resizer")
            
        except Exception as e:
            logger.error(f"Error stopping auto video resizer: {e}")
    
    def _process_existing_files(self):
        """
        Process existing video files in the watch directory
        """
        try:
            for watch_dir in self.watch_dirs:
                logger.info(f"Checking for existing video files in {watch_dir}")
                
                for ext in self.handler.file_extensions:
                    for file_path in watch_dir.glob(f"**/*{ext}"):
                        if file_path.is_file():
                            logger.info(f"Found existing video file: {file_path}")
                            # Process the file in a separate thread
                            threading.Thread(
                                target=self.handler._process_video_file,
                                args=(file_path,),
                                daemon=False  # Non-daemon thread so it completes even if main thread exits
                            ).start()
        
        except Exception as e:
            logger.error(f"Error processing existing files: {e}")


# Register cleanup function to ensure all resizers are stopped properly
def cleanup_resizers():
    """Ensure all active resizers are stopped properly"""
    logger.info("Cleaning up auto video resizers...")
    for resizer in active_resizers:
        try:
            if resizer.is_running:
                logger.info(f"Stopping resizer for {', '.join(str(dir) for dir in resizer.watch_dirs)}")
                resizer.stop()
        except Exception as e:
            logger.error(f"Error stopping resizer during cleanup: {e}")

# Register the cleanup function to run on exit
atexit.register(cleanup_resizers)

# Handle termination signals
def signal_handler(sig, frame):
    """Handle termination signals"""
    logger.info(f"Received signal {sig}, cleaning up...")
    cleanup_resizers()
    # Force exit after cleanup
    os._exit(0)

# Register signal handlers
# Register signal handlers only if not explicitly disabled
# This allows the module to be used in threads where signal handlers don't work
DISABLE_SIGNAL_HANDLERS = globals().get('DISABLE_SIGNAL_HANDLERS', False)

if not DISABLE_SIGNAL_HANDLERS:
    try:
        signal.signal(signal.SIGINT, signal_handler)
        signal.signal(signal.SIGTERM, signal_handler)
    except ValueError as e:
        # This will happen if we're not in the main thread
        logger.warning(f"Could not register signal handlers: {e}")
        logger.warning("Signal handling disabled - running in a thread")
    except Exception as e:
        logger.warning(f"Unexpected error registering signal handlers: {e}")
        logger.warning("Signal handling disabled due to error")
