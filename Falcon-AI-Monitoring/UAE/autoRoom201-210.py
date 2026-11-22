"""
Multi-Room Camera Monitoring System (Rooms 201-210)

This script automatically monitors cameras across all 10 rooms (201-210),
with 2 cameras per room (20 cameras total). It implements smart
reconnection logic and structured logging for all camera events.

The script integrates with the existing detection system and
creates an organized folder structure for rooms, cameras, and detections.
"""
import os
import sys
import time
import logging
import logging.handlers
import threading
import signal
import traceback
import argparse
from datetime import datetime, timedelta
from pathlib import Path
from modules.camera_logger import CameraLogger
from modules.room_mapping import ROOM_TO_CAMERAS, get_cameras_for_room

# Global variables
running = True
room_numbers = [201, 202, 203, 204, 205, 206, 207, 208, 209, 210]  # All 10 Rooms
room_loggers = {}
camera_loggers = {}

# Status constants
STATUS_ONLINE = "ONLINE"           # Camera is online
STATUS_STREAMING = "STREAM LIVE"    # Camera stream is active
STATUS_DISCONNECTED = "DISCONNECT"   # Camera has disconnected
STATUS_RECONNECTED = "RECONNECT"     # Camera reconnected
STATUS_ERROR = "ERROR"            # Error occurred
STATUS_DETECT = "DETECT"           # Detection event

# Keep log file for history - APPEND mode to preserve previous logs
log_file = "autoRoom201-210.log"

# Configure main logging with rotation (max 10MB per file, keep 5 backups)
# This prevents the log file from growing unboundedly
logging.basicConfig(
    level=logging.INFO,
    format='%(asctime)s - %(name)s - %(levelname)s - %(message)s',
    handlers=[
        logging.handlers.RotatingFileHandler(
            log_file, mode='a',
            maxBytes=10 * 1024 * 1024,  # 10 MB max per file
            backupCount=5,              # Keep last 5 rotated files
            encoding='utf-8'
        ),
        logging.StreamHandler()
    ]
)
logger = logging.getLogger("autoRoom201-210")

# Initialize master logger for all rooms
master_logger = CameraLogger("master", base_dir="logs/camera_logs")

# Initialize loggers for all rooms and cameras
def initialize_loggers():
    """Initialize loggers for all rooms and their cameras"""
    # Initialize room loggers
    for room_num in room_numbers:
        room_name = f"Room_{room_num}"
        room_loggers[room_num] = CameraLogger(str(room_num))
        logger.info(f"Initialized logger for {room_name}")
        
        # Get cameras for this room
        room_cameras = get_cameras_for_room(room_name)
        
        # Initialize camera loggers
        for device_id, ip in room_cameras:
            camera_loggers[device_id] = CameraLogger(device_id)
            logger.info(f"Initialized logger for camera {device_id} in {room_name} (IP: {ip})")
    
    logger.info(f"Initialized loggers for {len(room_loggers)} rooms and {len(camera_loggers)} cameras")

# Define signal handler for graceful shutdown
def signal_handler(sig, frame):
    """Handle termination signals gracefully"""
    global running
    logger.info(f"Received signal {sig}, shutting down gracefully")
    
    # Log camera disconnection for all cameras
    for device_id, logger_instance in camera_loggers.items():
        logger_instance.log_disconnected()
        logger.info(f"Logged disconnection for camera {device_id}")
    
    # Log room disconnection for all rooms
    for room_num, logger_instance in room_loggers.items():
        logger_instance.log_disconnected()
        logger.info(f"Logged disconnection for Room {room_num}")
    
    # Log to master logger
    master_logger.log_error("Shutting down monitoring system")
    
    # Set running flag to False
    running = False
    sys.exit(0)

def print_status_summary():
    """
    Print a summary of all room and camera statuses
    """
    logger.info("=" * 60)
    logger.info("COMPLETE FALCON FACILITY MONITORING STATUS SUMMARY")
    logger.info("=" * 60)
    
    # Count cameras by room
    room_camera_counts = {}
    for room_num in room_numbers:
        room_name = f"Room_{room_num}"
        cameras = get_cameras_for_room(room_name)
        room_camera_counts[room_num] = len(cameras)
    
    # Print status by room
    total_cameras = 0
    for room_num in sorted(room_numbers):
        room_name = f"Room_{room_num}"
        camera_count = room_camera_counts.get(room_num, 0)
        total_cameras += camera_count
        
        logger.info(f"Room {room_num}: {camera_count} cameras")
        
        # Get cameras for this room
        cameras = get_cameras_for_room(room_name)
        for device_id, ip in cameras:
            logger.info(f"  - Camera {device_id} (IP: {ip})")
    
    logger.info("\n" + "=" * 60)
    
    # Build summary string
    summary = f"Total cameras: {total_cameras}, "
    summary += f"Rooms monitored: {len(room_numbers)} (Complete Facility)"
    
    # Log summary to master logger
    master_logger.log_summary(summary)

def view_logs(room_number=None, hours=12, show_all=False):
    """View camera logs for a specific room or all rooms
    
    Args:
        room_number (int, optional): Room number to view logs for. If None, view all rooms.
        hours (int): Number of hours of logs to show
        show_all (bool): If True, show all log entries, not just connection status
    """
    log_dir = Path("logs/camera_logs")
    
    # Calculate the cutoff time
    cutoff_time = datetime.now() - timedelta(hours=hours)
    cutoff_str = cutoff_time.strftime("%Y-%m-%d %H:%M:%S")
    
    print(f"\n===== Camera Logs for the Past {hours} Hours =====\n")
    print(f"Showing logs since: {cutoff_str}\n")
    
    # If room_number is specified, only show logs for that room
    if room_number:
        room_name = f"Room_{room_number}"
        print(f"===== Logs for {room_name} =====\n")
        
        # Get cameras for this room
        room_cameras = get_cameras_for_room(room_name)
        
        # Show room log
        room_log_file = log_dir / f"camera_{room_number}.log"
        if room_log_file.exists():
            print(f"Room {room_number} Log:")
            print("-" * 50)
            _display_log(room_log_file, cutoff_time, show_all)
            print()
        
        # Show camera logs
        for device_id, _ in room_cameras:
            camera_log_file = log_dir / f"camera_{device_id}.log"
            if camera_log_file.exists():
                print(f"Camera {device_id} Log:")
                print("-" * 50)
                _display_log(camera_log_file, cutoff_time, show_all)
                print()
    else:
        # Show logs for all rooms
        print("===== Logs for All Rooms (Complete Facility) =====\n")
        
        # Show master log first
        master_log_file = log_dir / "camera_master.log"
        if master_log_file.exists():
            print("Master Log:")
            print("-" * 50)
            _display_log(master_log_file, cutoff_time, show_all)
            print()
        
        # Show logs for each room
        for room_num in room_numbers:
            room_name = f"Room_{room_num}"
            room_log_file = log_dir / f"camera_{room_num}.log"
            
            if room_log_file.exists():
                print(f"Room {room_num} Log:")
                print("-" * 50)
                _display_log(room_log_file, cutoff_time, show_all)
                print()
            
            # Get cameras for this room
            room_cameras = get_cameras_for_room(room_name)
            
            # Show camera logs
            for device_id, _ in room_cameras:
                camera_log_file = log_dir / f"camera_{device_id}.log"
                if camera_log_file.exists():
                    print(f"Camera {device_id} Log:")
                    print("-" * 50)
                    _display_log(camera_log_file, cutoff_time, show_all)
                    print()

def _display_log(log_file, cutoff_time, show_all=False):
    """Display log entries from a log file
    
    Args:
        log_file (Path): Path to the log file
        cutoff_time (datetime): Only show logs after this time
        show_all (bool): If True, show all log entries, not just connection status
    """
    try:
        with open(log_file, 'r') as f:
            lines = f.readlines()
        
        # Filter lines by timestamp and event type
        filtered_lines = []
        for line in lines:
            # Check if line has a timestamp
            if not line.strip() or not line.startswith('['):
                continue
                
            # Extract timestamp
            try:
                timestamp_str = line[1:20]  # Format: [YYYY-MM-DD HH:MM:SS]
                timestamp = datetime.strptime(timestamp_str, "%Y-%m-%d %H:%M:%S")
                
                # Check if timestamp is after cutoff
                if timestamp >= cutoff_time:
                    # If show_all is True, include all entries
                    # Otherwise, only include connection status entries
                    if show_all:
                        filtered_lines.append(line)
                    else:
                        # Check if this is a connection status entry
                        if any(status in line for status in ["ONLINE", "DISCONNECT", "RECONNECT", "STREAM LIVE", "ERROR"]):
                            filtered_lines.append(line)
            except ValueError:
                # Skip lines with invalid timestamps
                continue
        
        # Print filtered lines
        if filtered_lines:
            for line in filtered_lines:
                print(line.strip())
        else:
            print("No log entries found in the specified time range.")
    except Exception as e:
        print(f"Error reading log file: {e}")

def main():
    """Main function to run test_dual_models.py with automated input for all 10 rooms"""
    # Parse command line arguments
    parser = argparse.ArgumentParser(description="Complete Falcon Facility Camera Monitoring System (All 10 Rooms)")
    parser.add_argument("--logs", help="View logs for a specific room or 'all' for all rooms")
    parser.add_argument("--hours", type=int, default=12, help="Number of hours to show, defaults to 12")
    parser.add_argument("--all", action="store_true", help="Show all log entries, not just connection status")
    args = parser.parse_args()
    
    # If logs argument is provided, view logs and exit
    if args.logs:
        if args.logs.lower() == "all":
            view_logs(None, args.hours, args.all)
        else:
            try:
                room_number = int(args.logs)
                if room_number in room_numbers:
                    view_logs(room_number, args.hours, args.all)
                else:
                    print(f"Error: Room {room_number} is not valid. Valid rooms are: {room_numbers}")
            except ValueError:
                print(f"Error: Invalid room number. Valid rooms are: {room_numbers}")
        return 0
    try:
        # Register signal handlers
        signal.signal(signal.SIGINT, signal_handler)
        signal.signal(signal.SIGTERM, signal_handler)
        
        # Change to the script directory first to ensure proper path resolution
        script_dir = os.path.dirname(os.path.abspath(__file__))
        os.chdir(script_dir)
        
        # Get the target script path
        target_script = os.path.join(script_dir, "test_dual_models.py")
        
        # Log startup
        logger.info("Starting COMPLETE FALCON FACILITY monitoring system for ALL 10 Rooms (201-210)")
        logger.info(f"Working directory: {os.getcwd()}")
        logger.info(f"Target script: {target_script}")
        logger.info(f"Python executable: {sys.executable}")
        logger.info(f"Python version: {sys.version}")
        
        # Initialize loggers for all rooms and cameras
        initialize_loggers()
        
        # Log to master logger
        master_logger.log_init("Starting COMPLETE FALCON FACILITY monitoring system for ALL 10 Rooms (201-210)")
        
        # Check if the target script exists
        if not os.path.exists(target_script):
            logger.error(f"Target script not found: {target_script}")
            return 1
        
        # Log camera connections for all rooms
        for device_id, logger_instance in camera_loggers.items():
            logger_instance.log_online()
            logger.info(f"Initialized camera {device_id} logger")
        
        # Log room connections
        for room_num, logger_instance in room_loggers.items():
            logger_instance.log_online()
            logger.info(f"Initialized room {room_num} logger")
        
        # Start room monitoring threads cleanly without input() monkeypatching
        from test_dual_models import start_room_monitoring
        from config import settings
        
        threads = []
        for room_num in room_numbers:
            room_name = f"Room_{room_num}"
            logger.info(f"Starting monitoring for {room_name}...")
            master_logger.log_init(f"Starting monitoring for {room_name}")
            
            try:
                cam_threads = start_room_monitoring(
                    room_identifier=room_num,
                    output_dir=settings.OUTPUT_DIR,
                    falcon_model_path=settings.FALCON_MODEL_PATH,
                    egg_model_path=settings.EGG_MODEL_PATH,
                    mating_model_path=settings.MATING_MODEL_PATH,
                    eating_model_path=settings.EATING_MODEL_PATH
                )
                threads.extend([t for _, t in cam_threads])
                logger.info(f"Started monitoring threads for {room_name}")
                time.sleep(3)
            except Exception as e:
                logger.exception(f"Error starting {room_name}: {e}")
                master_logger.log_error(f"Error starting {room_name}: {e}")
                room_loggers[room_num].log_error(f"Error starting room monitoring: {e}")
                room_cameras = get_cameras_for_room(room_name)
                for device_id, _ in room_cameras:
                    if device_id in camera_loggers:
                        camera_loggers[device_id].log_error(f"Error starting camera monitoring: {e}")
        
        # Keep the service running by entering an infinite loop
        logger.info("Entering keep-alive loop to monitor ALL 10 ROOMS")
        master_logger.log_init("Monitoring COMPLETE FALCON FACILITY - All 10 rooms")
        
        # Print status summary
        print_status_summary()
        
        while running:
            time.sleep(60)  # Sleep for 60 seconds
            logger.info("Complete facility monitoring heartbeat - All 10 rooms active")
            
            # Check camera logs and print their paths
            for device_id, logger_instance in camera_loggers.items():
                log_file = logger_instance.get_log_file_path()
                if os.path.exists(log_file):
                    logger.debug(f"Camera {device_id} log file available at: {log_file}")
            
            # Check room logs
            for room_num, logger_instance in room_loggers.items():
                log_file = logger_instance.get_log_file_path()
                if os.path.exists(log_file):
                    logger.debug(f"Room {room_num} log file available at: {log_file}")
            
            # Print status summary every hour
            if datetime.now().minute == 0:
                print_status_summary()
        
        return 0
        
    except Exception as e:
        logger.exception(f"Error in main function: {e}")
        logger.error(f"Traceback: {traceback.format_exc()}")
        master_logger.log_error(f"Fatal error in main function: {e}")
        return 1

if __name__ == "__main__":
    sys.exit(main())
