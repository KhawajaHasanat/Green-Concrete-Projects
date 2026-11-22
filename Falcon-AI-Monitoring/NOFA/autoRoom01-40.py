"""
Multi-Room Camera Monitoring System (Block A: Rooms 01-40 + Facilities)

This script automatically monitors cameras across all 40 rooms (01-40) plus
facility cameras (Catching Room and Hanger PTZ), with 82 cameras total.
It implements smart reconnection logic and structured logging for all camera events.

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
from modules.room_mapping import ROOM_TO_CAMERAS, get_cameras_for_room, resolve_room_name

# Global variables
running = True
try:
    from config import settings
    room_numbers = list(getattr(settings, "ACTIVE_ROOMS", [f"{i:02d}" for i in range(1, 41)]))
except Exception:
    room_numbers = [f"{i:02d}" for i in range(1, 41)]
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
log_file = "autoRoom01-40.log"

# Configure main logging with rotation (max 10MB per file, keep 5 backups)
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
logger = logging.getLogger("autoRoom01-40")

# Initialize master logger for all rooms
master_logger = CameraLogger("master", base_dir="logs/camera_logs")

def initialize_loggers():
    """Initialize loggers for all rooms and their cameras"""
    for room_num in room_numbers:
        digits = "".join(filter(str.isdigit, str(room_num)))
        room_name = f"Room_{int(digits):02d}" if digits else f"Room_{room_num}"
        room_loggers[room_num] = CameraLogger(str(room_num))
        logger.info(f"Initialized logger for {room_name}")
        
        # Get cameras for this room
        room_cameras = get_cameras_for_room(room_name)
        
        # Initialize camera loggers
        for device_id, ip in room_cameras:
            camera_loggers[device_id] = CameraLogger(device_id)
            logger.info(f"Initialized logger for camera {device_id} in {room_name} (IP: {ip})")
    
    logger.info(f"Initialized loggers for {len(room_loggers)} rooms and {len(camera_loggers)} cameras")

def signal_handler(sig, frame):
    """Handle termination signals gracefully"""
    global running
    logger.info(f"Received signal {sig}, shutting down gracefully")
    
    # Log camera disconnection for all cameras
    for device_id, logger_instance in camera_loggers.items():
        try:
            logger_instance.log_disconnected()
        except Exception:
            pass
        logger.info(f"Logged disconnection for camera {device_id}")
    
    # Log room disconnection for all rooms
    for room_num, logger_instance in room_loggers.items():
        try:
            logger_instance.log_disconnected()
        except Exception:
            pass
        logger.info(f"Logged disconnection for Room {room_num}")
    
    # Log to master logger
    try:
        master_logger.log_error("Shutting down monitoring system")
    except Exception:
        pass
    
    running = False
    sys.exit(0)

def print_status_summary():
    """Print a summary of all room and camera statuses"""
    logger.info("=" * 60)
    logger.info("COMPLETE FALCON FACILITY MONITORING STATUS SUMMARY (BLOCK A)")
    logger.info("=" * 60)
    
    total_cameras = 0
    for room_num in sorted(room_numbers, key=lambda r: int("".join(filter(str.isdigit, str(r))) or 999)):
        digits = "".join(filter(str.isdigit, str(room_num)))
        room_name = f"Room_{int(digits):02d}" if digits else f"Room_{room_num}"
        cameras = get_cameras_for_room(room_name)
        total_cameras += len(cameras)
        
        logger.info(f"Room {room_num}: {len(cameras)} cameras")
        for device_id, ip in cameras:
            logger.info(f"  - Camera {device_id} (IP: {ip})")
    
    logger.info("\n" + "=" * 60)
    summary = f"Total cameras: {total_cameras}, Rooms monitored: {len(room_numbers)} (Block A Complete Facility)"
    master_logger.log_summary(summary)

def view_logs(room_identifier=None, hours=12, show_all=False):
    """View camera logs for a specific room or all rooms"""
    log_dir = Path("logs/camera_logs")
    cutoff_time = datetime.now() - timedelta(hours=hours)
    cutoff_str = cutoff_time.strftime("%Y-%m-%d %H:%M:%S")
    
    print(f"\n===== Camera Logs for the Past {hours} Hours =====\n")
    print(f"Showing logs since: {cutoff_str}\n")
    
    if room_identifier:
        room_name = resolve_room_name(room_identifier)
        digits = "".join(filter(str.isdigit, str(room_identifier)))
        clean_key = f"{int(digits):02d}" if digits else str(room_identifier)
        print(f"===== Logs for {room_name} =====\n")
        
        room_cameras = get_cameras_for_room(room_name)
        room_log_file = log_dir / f"camera_{clean_key}.log"
        if not room_log_file.exists():
            room_log_file = log_dir / f"camera_{room_identifier}.log"
            
        if room_log_file.exists():
            print(f"Room {clean_key} Log:")
            print("-" * 50)
            _display_log(room_log_file, cutoff_time, show_all)
            print()
        
        for device_id, _ in room_cameras:
            camera_log_file = log_dir / f"camera_{device_id}.log"
            if camera_log_file.exists():
                print(f"Camera {device_id} Log:")
                print("-" * 50)
                _display_log(camera_log_file, cutoff_time, show_all)
                print()
    else:
        print("===== Logs for All Rooms (Block A Complete Facility) =====\n")
        master_log_file = log_dir / "camera_master.log"
        if master_log_file.exists():
            print("Master Log:")
            print("-" * 50)
            _display_log(master_log_file, cutoff_time, show_all)
            print()
        
        for room_num in room_numbers:
            digits = "".join(filter(str.isdigit, str(room_num)))
            clean_key = f"{int(digits):02d}" if digits else str(room_num)
            room_name = f"Room_{clean_key}"
            room_log_file = log_dir / f"camera_{clean_key}.log"
            
            if room_log_file.exists():
                print(f"Room {clean_key} Log:")
                print("-" * 50)
                _display_log(room_log_file, cutoff_time, show_all)
                print()
            
            room_cameras = get_cameras_for_room(room_name)
            for device_id, _ in room_cameras:
                camera_log_file = log_dir / f"camera_{device_id}.log"
                if camera_log_file.exists():
                    print(f"Camera {device_id} Log:")
                    print("-" * 50)
                    _display_log(camera_log_file, cutoff_time, show_all)
                    print()

def _display_log(log_file, cutoff_time, show_all=False):
    """Display log entries from a log file"""
    try:
        with open(log_file, 'r', encoding='utf-8', errors='replace') as f:
            lines = f.readlines()
        
        filtered_lines = []
        for line in lines:
            if not line.strip() or not line.startswith('['):
                continue
            try:
                timestamp_str = line[1:20]
                timestamp = datetime.strptime(timestamp_str, "%Y-%m-%d %H:%M:%S")
                if timestamp >= cutoff_time:
                    if show_all:
                        filtered_lines.append(line)
                    else:
                        if any(status in line for status in ["ONLINE", "DISCONNECT", "RECONNECT", "STREAM LIVE", "ERROR"]):
                            filtered_lines.append(line)
            except ValueError:
                continue
        
        if filtered_lines:
            for line in filtered_lines:
                print(line.strip())
        else:
            print("No log entries found in the specified time range.")
    except Exception as e:
        print(f"Error reading log file: {e}")

def main():
    """Main function to run Block A monitoring"""
    parser = argparse.ArgumentParser(description="Complete Falcon Facility Camera Monitoring System (Block A Rooms 01-40)")
    parser.add_argument("--room", help="Monitor only a specific room (e.g., 01, 1, or 40)")
    parser.add_argument("--logs", help="View logs for a specific room or 'all' for all rooms")
    parser.add_argument("--hours", type=int, default=12, help="Number of hours to show, defaults to 12")
    parser.add_argument("--all", action="store_true", help="Show all log entries, not just connection status")
    args = parser.parse_args()
    
    if args.logs:
        if args.logs.lower() == "all":
            view_logs(None, args.hours, args.all)
        else:
            view_logs(args.logs, args.hours, args.all)
        return 0

    try:
        signal.signal(signal.SIGINT, signal_handler)
        signal.signal(signal.SIGTERM, signal_handler)
        
        script_dir = os.path.dirname(os.path.abspath(__file__))
        os.chdir(script_dir)
        
        target_script = os.path.join(script_dir, "test_dual_models.py")
        
        target_rooms_to_monitor = [args.room] if args.room else room_numbers
        
        logger.info(f"Starting Falcon Facility monitoring system for {len(target_rooms_to_monitor)} room(s) (Block A)")
        logger.info(f"Working directory: {os.getcwd()}")
        logger.info(f"Target script: {target_script}")
        logger.info(f"Python executable: {sys.executable}")
        logger.info(f"Python version: {sys.version}")
        
        initialize_loggers()
        master_logger.log_init(f"Starting Block A monitoring system for {len(target_rooms_to_monitor)} room(s)")
        
        if not os.path.exists(target_script):
            logger.error(f"Target script not found: {target_script}")
            return 1
        
        for device_id, logger_instance in camera_loggers.items():
            try:
                logger_instance.log_online()
            except Exception:
                pass
            logger.info(f"Initialized camera {device_id} logger")
        
        for room_num, logger_instance in room_loggers.items():
            try:
                logger_instance.log_online()
            except Exception:
                pass
            logger.info(f"Initialized room {room_num} logger")
        
        from test_dual_models import start_room_monitoring
        from config import settings
        
        threads = []
        for room_num in target_rooms_to_monitor:
            digits = "".join(filter(str.isdigit, str(room_num)))
            room_name = f"Room_{int(digits):02d}" if digits else f"Room_{room_num}"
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
                time.sleep(0.5)
            except Exception as e:
                logger.exception(f"Error starting {room_name}: {e}")
                master_logger.log_error(f"Error starting {room_name}: {e}")
                if room_num in room_loggers:
                    room_loggers[room_num].log_error(f"Error starting room monitoring: {e}")
                room_cameras = get_cameras_for_room(room_name)
                for device_id, _ in room_cameras:
                    if device_id in camera_loggers:
                        camera_loggers[device_id].log_error(f"Error starting camera monitoring: {e}")
        
        logger.info(f"Entering keep-alive loop to monitor {len(target_rooms_to_monitor)} room(s)")
        master_logger.log_init(f"Monitoring Falcon Facility Block A - {len(target_rooms_to_monitor)} room(s)")
        
        print_status_summary()
        
        while running:
            time.sleep(60)
            logger.info(f"Complete facility monitoring heartbeat - Block A ({len(target_rooms_to_monitor)} rooms active)")
            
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

