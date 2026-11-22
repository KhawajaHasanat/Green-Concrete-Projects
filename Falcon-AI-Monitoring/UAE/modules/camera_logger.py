"""
Camera Logger Module

This module provides structured logging for camera events in a tabular format.
It logs events such as connections, disconnections, detections, and errors.
"""
import os
import logging
from datetime import datetime
from pathlib import Path
from modules.room_mapping import ROOM_MAPPING, get_room_info

# Dictionary to store logger instances (singleton pattern)
_logger_instances = {}

class CameraLogger:
    """
    Logger for camera events in a structured tabular format.
    
    Logs events such as:
    - CONNECTED: Camera comes online
    - DISCONNECT: Camera loses signal
    - RECONNECT: Camera reconnects after disconnection
    - DETECT: Detection events (Eggs, Mating, Moving, etc.)
    - ERROR: Error events
    
    This class implements a singleton pattern to ensure only one logger instance
    exists per camera ID, preventing duplicate log entries.
    """
    
    # Event types
    EVENT_CONNECTED = "CONNECTED"
    EVENT_DISCONNECT = "DISCONNECT"
    EVENT_RECONNECT = "RECONNECT"
    EVENT_DETECT = "DETECT"
    EVENT_ERROR = "ERROR"
    EVENT_ONLINE = "ONLINE"
    EVENT_STREAM_LIVE = "STREAM LIVE"
    EVENT_INIT = "INIT"
    EVENT_SUMMARY = "SUMMARY"
    EVENT_CONNECTING = "CONNECT"
    EVENT_SKIP = "SKIP"
    
    def __new__(cls, camera_id, base_dir="logs"):
        """
        Implement singleton pattern to ensure only one logger instance per camera ID.
        
        Args:
            camera_id (str): Camera ID or room number
            base_dir (str): Base directory for log files
            
        Returns:
            CameraLogger: Instance of CameraLogger for the given camera ID
        """
        # Create a unique key for this camera ID and base directory
        key = f"{camera_id}_{base_dir}"
        
        # Return existing instance if it exists
        if key in _logger_instances:
            return _logger_instances[key]
        
        # Create a new instance
        instance = super(CameraLogger, cls).__new__(cls)
        _logger_instances[key] = instance
        return instance
    
    def __init__(self, camera_id, base_dir="logs"):
        """
        Initialize the camera logger.
        
        Args:
            camera_id (str): Camera ID or room number
            base_dir (str): Base directory for log files
        """
        # Check if this instance has already been initialized
        if hasattr(self, 'initialized'):
            return
        
        self.camera_id = str(camera_id)
        self.base_dir = Path(base_dir)
        self.initialized = True
        
        # Try to get room information for this camera ID
        self.room_name = None
        self.room_number = None
        
        # Check if this is a device ID (e.g., D23)
        if camera_id.startswith('D') and camera_id[1:].isdigit():
            # Look up the room for this device ID
            for ip, (device_id, room_name) in ROOM_MAPPING.items():
                if device_id == camera_id:
                    self.room_name = room_name
                    # Extract room number from room name (e.g., "Room_201" -> "201")
                    if "_" in room_name and room_name.split("_")[-1].isdigit():
                        self.room_number = room_name.split("_")[-1]
                    break
        
        # Create logs directory if it doesn't exist
        # NOTE: Use base_dir directly for logs, don't create camera_logs subfolder
        self.logs_dir = self.base_dir
        self.logs_dir.mkdir(exist_ok=True, parents=True)
        
        # Format camera ID with room number for the log file name
        formatted_id = self._format_camera_id_for_filename()
        
        # Create log file path - directly in base_dir, not in camera_logs subfolder
        self.log_file = self.logs_dir / f"Camera {formatted_id}.log"
        
        # Set up logger
        self.logger = logging.getLogger(f"camera_{self.camera_id}")
        
        # Only add handlers if they don't exist already
        if not self.logger.handlers:
            self.logger.setLevel(logging.INFO)
            
            from modules.system_config import FALCON_ENABLE_LOGS
            
            # Create file handler conditionally
            if FALCON_ENABLE_LOGS:
                file_handler = logging.FileHandler(self.log_file)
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
    
    def _format_camera_id_for_filename(self):
        """
        Format the camera ID with room number in parentheses for filename.
        
        Returns:
            str: Formatted camera ID for filename, e.g., 'D16 (201)'
        """
        if self.room_number:
            return f"{self.camera_id} ({self.room_number})"
        elif self.room_name and "_" in self.room_name and self.room_name.split("_")[-1].isdigit():
            # Extract room number from room name as fallback
            room_num = self.room_name.split("_")[-1]
            return f"{self.camera_id} ({room_num})"
        else:
            return self.camera_id
    
    def _format_camera_id(self):
        """
        Format the camera ID with room number in parentheses if available.
        
        Returns:
            str: Formatted camera ID, e.g., 'D16 (201)'
        """
        return self._format_camera_id_for_filename()
    
    def _format_log_entry(self, event_type, message, details=None):
        """
        Format a log entry in the structured tabular format.
        
        Args:
            event_type (str): Type of event (CONNECTED, DISCONNECT, DETECT, etc.)
            message (str): Event message
            details (str, optional): Additional details like confidence score
            
        Returns:
            str: Formatted log entry
        """
        timestamp = datetime.now().strftime("%Y-%m-%d %H:%M:%S")
        
        # Format the log entry
        log_entry = f"[{timestamp}] | {event_type:<10} | {message}"
        
        # Add details if provided
        if details:
            log_entry += f" {details}"
            
        return log_entry
    
    def log_connected(self, custom_message=None):
        """Log camera connection event"""
        if custom_message:
            message = custom_message
        else:
            formatted_id = self._format_camera_id()
            message = f"Camera {formatted_id} online"
        log_entry = self._format_log_entry(self.EVENT_CONNECTED, message)
        self.logger.info(log_entry)
        
    def log_online(self):
        """Log camera online event"""
        formatted_id = self._format_camera_id()
        message = f"Camera {formatted_id} online"
        log_entry = self._format_log_entry(self.EVENT_ONLINE, message)
        self.logger.info(log_entry)
        
    def log_stream_live(self):
        """Log camera stream live event"""
        formatted_id = self._format_camera_id()
        message = f"Camera {formatted_id} Streaming Started"
        log_entry = self._format_log_entry(self.EVENT_STREAM_LIVE, message)
        self.logger.info(log_entry)
    
    def log_disconnected(self, custom_message=None):
        """Log camera disconnection event"""
        if custom_message:
            message = custom_message
        else:
            formatted_id = self._format_camera_id()
            message = f"Camera {formatted_id} lost signal"
        log_entry = self._format_log_entry(self.EVENT_DISCONNECT, message)
        self.logger.info(log_entry)
    
    def log_reconnected(self):
        """Log camera reconnection event"""
        formatted_id = self._format_camera_id()
        message = f"Camera {formatted_id} reconnected"
        log_entry = self._format_log_entry(self.EVENT_RECONNECT, message)
        self.logger.info(log_entry)
    
    def log_detection(self, category, file_path, confidence=None, custom_message=None):
        """
        Log detection event
        
        Args:
            category (str): Detection category (Eggs, Mating, Moving, etc.)
            file_path (str): Path to the saved detection file
            confidence (float, optional): Confidence score of the detection
            custom_message (str, optional): Custom message to log instead of the default
        """
        # Format confidence if provided
        conf_str = f"(Conf: {confidence:.2f})" if confidence is not None else ""
        
        if custom_message:
            message = custom_message
        else:
            formatted_id = self._format_camera_id()
            message = f"Camera {formatted_id} [{category}] {file_path}"
            
        log_entry = self._format_log_entry(self.EVENT_DETECT, message, conf_str)
        self.logger.info(log_entry)
        
    def log_init(self, message):
        """
        Log initialization event
        
        Args:
            message (str): Initialization message
        """
        log_entry = self._format_log_entry(self.EVENT_INIT, message)
        self.logger.info(log_entry)
        
    def log_summary(self, summary_message):
        """
        Log summary event
        
        Args:
            summary_message (str): Summary message
        """
        log_entry = self._format_log_entry(self.EVENT_SUMMARY, summary_message)
        self.logger.info(log_entry)
        
    def log_connecting(self, message):
        """
        Log connecting event
        
        Args:
            message (str): Connection attempt message
        """
        log_entry = self._format_log_entry(self.EVENT_CONNECTING, message)
        self.logger.info(log_entry)
        
    def log_skip(self, message):
        """
        Log skip event
        
        Args:
            message (str): Skip message
        """
        log_entry = self._format_log_entry(self.EVENT_SKIP, message)
        self.logger.info(log_entry)
    
    def log_error(self, error_message):
        """
        Log error event
        
        Args:
            error_message (str): Error message
        """
        formatted_id = self._format_camera_id()
        message = f"Camera {formatted_id} Error: {error_message}"
        log_entry = self._format_log_entry(self.EVENT_ERROR, message)
        self.logger.info(log_entry)
    
    def get_log_file_path(self):
        """
        Get the path to the log file
        
        Returns:
            Path: Path to the log file
        """
        return self.log_file
