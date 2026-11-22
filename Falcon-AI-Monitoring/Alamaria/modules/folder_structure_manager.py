"""
Folder Structure Manager for Falcon Detection System

Handles automated creation and management of the folder structure:
- test_output/
  ├── Room_201/
  │   ├── Room_201_D10/
  │   │   ├── All Detection 201_D10/      # All detections from this camera
  │   │   ├── All Detection 201_D10.log   # Log for this camera
  │   │   ├── Falcon Moving/
  │   │   ├── Falcon Together/
  │   │   ├── Falcon Eating/
  │   │   ├── Falcon Eggs/
  │   │   └── Falcon Mating/
  │   └── Room_201_D29/
  │       └── ...
  └── Room_202/
      └── ...
"""

import os
import logging
from pathlib import Path
from datetime import datetime

logger = logging.getLogger(__name__)

# Detection categories that should have folders
DETECTION_CATEGORIES = [
    "Falcon Moving",
    "Falcon Together",
    "Falcon Eating",
    "Eggs",
    "Falcon Mating"
]

class FolderStructureManager:
    """Manages the folder structure for the detection system"""
    
    def __init__(self, base_output_dir="test_output"):
        """
        Initialize the folder structure manager
        
        Args:
            base_output_dir (str): Base output directory (usually test_output)
        """
        self.base_output_dir = Path(base_output_dir)
        self.base_output_dir.mkdir(parents=True, exist_ok=True)
        logger.info(f"Folder structure manager initialized with base dir: {self.base_output_dir}")
    
    def create_root_folders(self):
        """Create root-level folders"""
        # Create central All Room Detection folder
        all_room_detection_dir = self.base_output_dir / "All Room Detection"
        all_room_detection_dir.mkdir(parents=True, exist_ok=True)
        logger.info(f"Created root folder: {all_room_detection_dir}")

        # Create unified All Room Detection Videos hub with categories
        all_room_videos_dir = self.base_output_dir / "All Room Detection Videos"
        all_room_videos_dir.mkdir(parents=True, exist_ok=True)
        for cat in ["Together", "Mating", "Eating", "Moving", "Eggs", "Stream"]:
            (all_room_videos_dir / cat).mkdir(parents=True, exist_ok=True)
        logger.info(f"Created unified video hub: {all_room_videos_dir}")
        
        # Create log file for all-room activity
        all_room_log = self.base_output_dir / "All Room Detection.log"
        if not all_room_log.exists():
            all_room_log.touch()
            logger.info(f"Created root log file: {all_room_log}")
        
        return all_room_detection_dir, all_room_log
    
    def create_room_folders(self, room_number, room_name=None):
        """
        Create folders for a specific room
        
        Args:
            room_number (int or str): Room number (e.g., 201, 202)
            room_name (str, optional): Full room name (e.g., "Room_201")
            
        Returns:
            dict: Dictionary with paths to room folders
        """
        if room_name is None:
            room_name = f"Room_{room_number}"
        
        # Create room directory
        room_dir = self.base_output_dir / room_name
        room_dir.mkdir(parents=True, exist_ok=True)
        logger.info(f"Created room folder: {room_dir}")
        
        return {
            "room_dir": room_dir
        }
    
    def create_camera_folders(self, room_number, device_id, room_name=None):
        """
        Create folders for a specific camera/device
        
        Args:
            room_number (int or str): Room number (e.g., 201)
            device_id (str): Device ID (e.g., "D10", "D29")
            room_name (str, optional): Full room name (e.g., "Room_201")
            
        Returns:
            dict: Dictionary with paths to camera folders and category folders
        """
        if room_name is None:
            room_name = f"Room_{room_number}"
        
        # Ensure room folders exist first
        room_folders = self.create_room_folders(room_number, room_name)
        room_dir = room_folders["room_dir"]
        
        # Create camera directory
        camera_dir_name = f"{room_name}_{device_id}"
        camera_dir = room_dir / camera_dir_name
        camera_dir.mkdir(parents=True, exist_ok=True)
        logger.info(f"Created camera folder: {camera_dir}")
        
        # DO NOT create All Detection folder at startup
        # All Detection folder will be created ON-DEMAND on first detection
        all_detection_camera_dir = camera_dir / f"All Detection {room_number}_{device_id}"
        logger.debug(f"All Detection folder will be created on first detection: {all_detection_camera_dir}")
        
        # DO NOT create empty log files at startup
        # Log files will be created ON-DEMAND when detections occur
        camera_log = camera_dir / f"All Detection {room_number}_{device_id}.log"
        logger.debug(f"Log file will be created on first detection: {camera_log}")
        
        # DO NOT create category folders at startup
        # Category folders will be created ON-DEMAND when detections occur
        category_folders = {}
        for category in DETECTION_CATEGORIES:
            category_folders[category] = camera_dir / category
            logger.debug(f"Category folder will be created on detection: {camera_dir / category}")
        
        return {
            "camera_dir": camera_dir,
            "all_detection_camera_dir": all_detection_camera_dir,
            "camera_log": camera_log,
            "category_folders": category_folders
        }
    
    def initialize_all_rooms(self, room_numbers, room_to_cameras):
        """
        Initialize all folders for all rooms and cameras
        
        Args:
            room_numbers (list): List of room numbers (e.g., [201, 202, 203, ...])
            room_to_cameras (dict): Mapping of room names to cameras
                                   (e.g., {"Room_201": [("D10", "192.168.15.29"), ...]})
        """
        logger.info(f"Initializing folder structure for {len(room_numbers)} rooms")
        
        # Create root folders
        self.create_root_folders()
        
        # Create folders for each room and camera
        for room_num in room_numbers:
            room_name = f"Room_{room_num}"
            
            # Create room folders
            self.create_room_folders(room_num, room_name)
            
            # Create camera folders for each device in this room
            if room_name in room_to_cameras:
                cameras = room_to_cameras[room_name]
                for device_id, ip in cameras:
                    self.create_camera_folders(room_num, device_id, room_name)
                    logger.info(f"Initialized folders for {room_name} - {device_id}")
        
        logger.info("Folder structure initialization complete")
    
    def get_camera_output_dir(self, room_number, device_id, room_name=None):
        """
        Get the output directory for a specific camera
        
        Args:
            room_number (int or str): Room number
            device_id (str): Device ID
            room_name (str, optional): Full room name
            
        Returns:
            Path: Path to the camera output directory
        """
        if room_name is None:
            room_name = f"Room_{room_number}"
        
        camera_dir_name = f"{room_name}_{device_id}"
        return self.base_output_dir / room_name / camera_dir_name
    
    def get_all_room_detection_dir(self):
        """
        Get the central All Room Detection directory
        
        Returns:
            Path: Path to the all room detection directory
        """
        return self.base_output_dir / "All Room Detection"
    
    def create_category_folder_if_needed(self, camera_dir, category):
        """
        Create a category folder if it doesn't exist
        
        Args:
            camera_dir (Path or str): Camera directory
            category (str): Category name
            
        Returns:
            Path: Path to the category folder
        """
        camera_dir = Path(camera_dir)
        category_dir = camera_dir / category
        category_dir.mkdir(parents=True, exist_ok=True)
        logger.debug(f"Created/verified category folder: {category_dir}")
        return category_dir
    
    def log_to_file(self, log_file, message, level="INFO"):
        """
        Log a message to a specific log file
        
        Args:
            log_file (Path or str): Path to the log file
            message (str): Message to log
            level (str): Log level (INFO, WARNING, ERROR, etc.)
        """
        log_file = Path(log_file)
        timestamp = datetime.now().strftime("%Y-%m-%d %H:%M:%S")
        
        try:
            with open(log_file, 'a') as f:
                f.write(f"[{timestamp}] [{level}] {message}\n")
        except Exception as e:
            logger.error(f"Error writing to log file {log_file}: {e}")


# Convenience functions
def initialize_folder_structure(base_output_dir="test_output", room_numbers=None, room_to_cameras=None):
    """
    Initialize the complete folder structure
    
    Args:
        base_output_dir (str): Base output directory
        room_numbers (list): List of room numbers
        room_to_cameras (dict): Mapping of room names to cameras
        
    Returns:
        FolderStructureManager: Initialized manager instance
    """
    manager = FolderStructureManager(base_output_dir)
    
    if room_numbers and room_to_cameras:
        manager.initialize_all_rooms(room_numbers, room_to_cameras)
    else:
        manager.create_root_folders()
    
    return manager
