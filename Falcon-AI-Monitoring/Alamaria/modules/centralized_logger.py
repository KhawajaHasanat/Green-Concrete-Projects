"""
Centralized Logger Module for All Room Detections

This module provides structured logging for all detections across all rooms and cameras.
It maintains a single log file that aggregates all detection events from the entire facility.
"""
import logging
from datetime import datetime
from pathlib import Path

# Dictionary to store logger instances (singleton pattern)
_centralized_logger_instances = {}

class CentralizedLogger:
    """
    Logger for all room detections in a structured format.
    
    This class implements a singleton pattern to ensure only one logger instance
    exists for the centralized detection log, preventing duplicate log entries.
    
    Logs all detections from all rooms and cameras to a single centralized file.
    """
    
    # Event types
    EVENT_DETECTION = "DETECT"
    EVENT_CONNECTED = "CONNECTED"
    EVENT_DISCONNECT = "DISCONNECT"
    EVENT_RECONNECT = "RECONNECT"
    EVENT_ERROR = "ERROR"
    EVENT_SUMMARY = "SUMMARY"
    EVENT_INIT = "INIT"
    
    def __new__(cls, base_dir="test_output"):
        """
        Implement singleton pattern to ensure only one logger instance.
        
        Args:
            base_dir (str): Base directory for the centralized log
            
        Returns:
            CentralizedLogger: Instance of CentralizedLogger
        """
        # Create a unique key for the centralized logger
        key = f"centralized_{base_dir}"
        
        # Return existing instance if it exists
        if key in _centralized_logger_instances:
            return _centralized_logger_instances[key]
        
        # Create a new instance
        instance = super(CentralizedLogger, cls).__new__(cls)
        _centralized_logger_instances[key] = instance
        return instance
    
    def __init__(self, base_dir="test_output"):
        """
        Initialize the centralized logger.
        
        Args:
            base_dir (str): Base directory for the centralized log
        """
        # Check if this instance has already been initialized
        if hasattr(self, 'initialized'):
            return
        
        self.base_dir = Path(base_dir)
        self.initialized = True
        
        # Create base directory if it doesn't exist
        self.base_dir.mkdir(exist_ok=True, parents=True)
        
        # Create log file path
        self.log_file = self.base_dir / "All Room Detection.log"
        
        # Set up logger
        self.logger = logging.getLogger("centralized_detector")
        
        # Only add handlers if they don't exist already
        if not self.logger.handlers:
            self.logger.setLevel(logging.INFO)
            
            from modules.system_config import FALCON_ENABLE_LOGS
            
            # Create file handler conditionally
            if FALCON_ENABLE_LOGS:
                file_handler = logging.FileHandler(str(self.log_file), mode='a')
                file_handler.setLevel(logging.INFO)
            
            # Create console handler
            console_handler = logging.StreamHandler()
            console_handler.setLevel(logging.INFO)
            
            # Create formatter
            formatter = logging.Formatter('%(message)s')
            if FALCON_ENABLE_LOGS:
                file_handler.setFormatter(formatter)
            console_handler.setFormatter(formatter)
            
            # Add handlers to logger
            if FALCON_ENABLE_LOGS:
                self.logger.addHandler(file_handler)
            self.logger.addHandler(console_handler)
            
            # Ensure logger doesn't propagate to root logger
            self.logger.propagate = False
            
            # Flush the handler to ensure writes are immediate
            if FALCON_ENABLE_LOGS:
                file_handler.flush()
    
    def _flush_handlers(self):
        """Flush all handlers to ensure data is written immediately"""
        for handler in self.logger.handlers:
            handler.flush()
    
    def _format_log_entry(self, event_type, camera_info, message, details=None):
        """
        Format a log entry in the structured tabular format.
        
        Format: [TIMESTAMP] | EVENT_TYPE | Camera INFO | MESSAGE | DETAILS
        
        Args:
            event_type (str): Type of event (DETECT, CONNECTED, ERROR, etc.)
            camera_info (str): Camera information (e.g., "Camera D14 (203)")
            message (str): Event message
            details (str, optional): Additional details (detection info, error details, etc.)
            
        Returns:
            str: Formatted log entry
        """
        timestamp = datetime.now().strftime("%Y-%m-%d %I:%M:%S %p")
        
        # Format the log entry: [TIMESTAMP] | EVENT_TYPE | CAMERA_INFO | MESSAGE | DETAILS
        log_entry = f"[{timestamp}] | {event_type:<10} | {camera_info} {message}"
        
        # Add details if provided
        if details:
            log_entry += f" | {details}"
            
        return log_entry
    
    def log_detection(self, room_name, device_id, category, filename, detection_info=None):
        """
        Log a detection event from any room/camera.
        
        Format: [TIMESTAMP] | DETECT | Camera D## (###) [Category] filename | detection_details
        
        Args:
            room_name (str): Room name (e.g., "Room_201")
            device_id (str): Device ID (e.g., "D29")
            category (str): Detection category (Eggs, Mating, Moving, etc.)
            filename (str): Saved detection filename
            detection_info (dict, optional): Additional detection information
        """
        # Extract room number from room_name (e.g., "Room_201" -> "201")
        room_number = room_name.split("_")[-1] if "_" in room_name else "Unknown"
        
        # Format camera info: "Camera D29 (201)"
        camera_info = f"Camera {device_id} ({room_number})"
        
        # Format message: "[Category] filename"
        message = f"[{category}] {filename}"
        
        # Format detection details
        details = ""
        if detection_info:
            detail_parts = []
            for key, value in detection_info.items():
                detail_parts.append(f"{key}={value}")
            details = " | ".join(detail_parts)
        
        # Create log entry
        log_entry = self._format_log_entry(self.EVENT_DETECTION, camera_info, message, details)
        self.logger.info(log_entry)
        
        # Flush to ensure immediate write
        self._flush_handlers()
    
    def log_detection_full(self, room_name, device_id, category, filename, detection_info=None):
        """
        Log a detection event with full details.
        
        Args:
            room_name (str): Room name
            device_id (str): Device ID
            category (str): Detection category
            filename (str): Saved detection filename
            detection_info (dict, optional): Additional detection information
        """
        timestamp = datetime.now().strftime("%Y-%m-%d %I:%M:%S %p")
        
        # Create detailed log entry
        log_text = f"\n{'='*70}\n"
        log_text += f"Detection Information - {timestamp}\n"
        log_text += f"{'='*70}\n"
        log_text += f"Room: {room_name}\n"
        log_text += f"Device ID: {device_id}\n"
        log_text += f"Category: {category}\n"
        log_text += f"Image Filename: {filename}\n"
        
        # Add any additional detection information if provided
        if detection_info:
            log_text += "\nDetection Details:\n"
            log_text += f"{'-'*30}\n"
            for key, value in detection_info.items():
                log_text += f"{key}: {value}\n"
        
        # Write directly to file
        try:
            with open(str(self.log_file), 'a') as f:
                f.write(log_text)
                f.flush()  # Flush immediately
        except Exception as e:
            self.logger.error(f"Failed to write to centralized log: {e}")
        
        # Flush all handlers
        self._flush_handlers()
    
    def log_init(self, message):
        """
        Log initialization event
        
        Args:
            message (str): Initialization message
        """
        # For system-level events, use "System" as camera_info
        camera_info = "System"
        log_entry = self._format_log_entry(self.EVENT_INIT, camera_info, message)
        self.logger.info(log_entry)
        # Flush to ensure immediate write
        self._flush_handlers()
    
    def log_summary(self, summary_message):
        """
        Log summary event
        
        Args:
            summary_message (str): Summary message
        """
        # For system-level events, use "System" as camera_info
        camera_info = "System"
        log_entry = self._format_log_entry(self.EVENT_SUMMARY, camera_info, summary_message)
        self.logger.info(log_entry)
        # Flush to ensure immediate write
        self._flush_handlers()
    
    def log_error(self, device_id, room_number, error_message):
        """
        Log error event for a specific camera.
        
        Format: [TIMESTAMP] | ERROR | Camera D## (###) Error: error_message
        
        Args:
            device_id (str): Device ID (e.g., "D14")
            room_number (str): Room number (e.g., "203")
            error_message (str): Error message
        """
        camera_info = f"Camera {device_id} ({room_number})"
        message = f"Error: {error_message}"
        log_entry = self._format_log_entry(self.EVENT_ERROR, camera_info, message)
        self.logger.error(log_entry)
        # Flush to ensure immediate write
        self._flush_handlers()
    
    def log_camera_connected(self, device_id, room_number):
        """
        Log camera connection event.
        
        Format: [TIMESTAMP] | CONNECTED | Camera D## (###) online
        
        Args:
            device_id (str): Device ID (e.g., "D14")
            room_number (str): Room number (e.g., "203")
        """
        camera_info = f"Camera {device_id} ({room_number})"
        message = "online"
        log_entry = self._format_log_entry(self.EVENT_CONNECTED, camera_info, message)
        self.logger.info(log_entry)
        # Flush to ensure immediate write
        self._flush_handlers()
    
    def log_camera_disconnected(self, device_id, room_number):
        """
        Log camera disconnection event.
        
        Format: [TIMESTAMP] | DISCONNECT | Camera D## (###) lost signal
        
        Args:
            device_id (str): Device ID (e.g., "D14")
            room_number (str): Room number (e.g., "203")
        """
        camera_info = f"Camera {device_id} ({room_number})"
        message = "lost signal"
        log_entry = self._format_log_entry(self.EVENT_DISCONNECT, camera_info, message)
        self.logger.warning(log_entry)
        # Flush to ensure immediate write
        self._flush_handlers()
    
    def log_camera_reconnected(self, device_id, room_number):
        """
        Log camera reconnection event.
        
        Format: [TIMESTAMP] | RECONNECT | Camera D## (###) reconnected
        
        Args:
            device_id (str): Device ID (e.g., "D14")
            room_number (str): Room number (e.g., "203")
        """
        camera_info = f"Camera {device_id} ({room_number})"
        message = "reconnected"
        log_entry = self._format_log_entry(self.EVENT_RECONNECT, camera_info, message)
        self.logger.info(log_entry)
        # Flush to ensure immediate write
        self._flush_handlers()
    
    def get_log_file_path(self):
        """
        Get the path to the log file
        
        Returns:
            Path: Path to the log file
        """
        return self.log_file
