"""
Initialize Complete Folder Structure for Falcon Detection System

This script initializes the complete folder structure for all 10 rooms (201-210)
and their cameras when the autoRoom201-210_simple.bat is executed.

It creates:
- Root folders (All Room Detection)
- Room folders (Room_201 through Room_210)
- Camera folders for each device in each room
- Category folders for detection types
- Log files at each level
"""

import os
import sys
import logging
import logging.handlers
from pathlib import Path

# Add modules to path
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from modules.folder_structure_manager import initialize_folder_structure
from modules.room_mapping import ROOM_TO_CAMERAS
from modules.centralized_logger import CentralizedLogger
from modules.file_report_manager import FileReportManager

_init_log = Path(__file__).resolve().parent / "logs" / "system" / "folder_structure_init.log"
_init_log.parent.mkdir(parents=True, exist_ok=True)

# Configure logging with rotation (max 5MB, keep 3 backups)
# Prevents folder_structure_init.log from growing on every restart
logging.basicConfig(
    level=logging.INFO,
    format='%(asctime)s - %(name)s - %(levelname)s - %(message)s',
    handlers=[
        logging.handlers.RotatingFileHandler(
            str(_init_log),
            maxBytes=5 * 1024 * 1024,  # 5 MB max
            backupCount=3,
            encoding='utf-8'
        ),
        logging.StreamHandler()
    ]
)
logger = logging.getLogger("initialize_folder_structure")

def main():
    """Initialize the complete folder structure"""
    try:
        logger.info("Starting folder structure initialization for 10 rooms (201-210)...")
        
        # Define room numbers
        room_numbers = [201, 202, 203, 204, 205, 206, 207, 208, 209, 210]
        
        # Initialize folder structure
        manager = initialize_folder_structure(
            base_output_dir="test_output",
            room_numbers=room_numbers,
            room_to_cameras=ROOM_TO_CAMERAS
        )
        
        # Initialize centralized logger for all room detections
        centralized_logger = CentralizedLogger(base_dir="test_output")
        centralized_logger.log_init("Falcon Detection System - Centralized Logging Initialized")
        
        # Initialize File Report Manager summary directory structure
        base_dir = os.path.dirname(os.path.abspath(__file__))
        frm = FileReportManager(base_dir=base_dir, room_ids=room_numbers)
        frm.initialize_directories()

        logger.info(
            f"Initialization complete | Rooms: {len(room_numbers)} | "
            f"Cameras: {sum(len(c) for c in ROOM_TO_CAMERAS.values())} | "
            f"Base: {manager.base_output_dir.absolute()}"
        )
        return 0
        
    except Exception as e:
        logger.error(f"Error initializing folder structure: {e}", exc_info=True)
        return 1

if __name__ == "__main__":
    sys.exit(main())
