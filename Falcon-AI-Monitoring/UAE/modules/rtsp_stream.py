import cv2
import time
import logging
import re
from modules.camera_logger import CameraLogger

# Configure logging
logger = logging.getLogger(__name__)

class RTSPStream:
    """
    Class to handle RTSP stream connections and status
    """
    def __init__(self, rtsp_url, camera_id=None):
        """
        Initialize the RTSP stream handler
        
        Args:
            rtsp_url (str): RTSP URL to connect to
            camera_id (str, optional): Camera ID for logging. If None, extracted from URL.
        """
        self.rtsp_url = rtsp_url
        self.cap = None
        self.is_connected = False
        self.default_camera_name = self._extract_camera_name(rtsp_url)
        
        # Set camera ID for logging
        self.camera_id = camera_id if camera_id else self.default_camera_name
        
        # Initialize camera logger
        self.logger = CameraLogger(self.camera_id)
        # Maximum number of retries for connection
        self.max_retries = 3
        # Delay between retries in seconds
        self.retry_delay = 2
    
    def connect(self):
        """
        Connect to the RTSP stream with retry logic
        
        Returns:
            bool: True if connection successful, False otherwise
        """
        # Try multiple times to establish a connection
        for attempt in range(self.max_retries):
            try:
                logger.info(f"Connecting to RTSP stream (attempt {attempt+1}/{self.max_retries}): {self.rtsp_url}")
                
                # Release previous capture if it exists
                if self.cap is not None:
                    self.cap.release()
                
                # Set RTSP transport protocol to TCP (more reliable than UDP)
                self.cap = cv2.VideoCapture(self.rtsp_url, cv2.CAP_FFMPEG)
                self.cap.set(cv2.CAP_PROP_BUFFERSIZE, 3)  # Increase buffer size
                
                # Check if connection is successful
                if not self.cap.isOpened():
                    logger.error(f"Failed to connect to RTSP stream (attempt {attempt+1}): {self.rtsp_url}")
                    time.sleep(self.retry_delay)
                    continue
                
                # Try to read a frame to confirm connection
                for _ in range(3):  # Try reading a few times
                    ret, _ = self.cap.read()
                    if ret:
                        logger.info(f"Successfully connected to RTSP stream: {self.rtsp_url}")
                        self.is_connected = True
                        # Log connection event
                        self.logger.log_connected()
                        return True
                    time.sleep(0.5)  # Short delay between read attempts
                
                logger.error(f"Connected to stream but failed to read frame (attempt {attempt+1}): {self.rtsp_url}")
                time.sleep(self.retry_delay)
                
            except Exception as e:
                logger.error(f"Error connecting to RTSP stream (attempt {attempt+1}): {e}")
                time.sleep(self.retry_delay)
        
        self.is_connected = False
        return False
    
    def disconnect(self):
        """
        Disconnect from the RTSP stream
        """
        if self.cap is not None:
            self.cap.release()
            logger.info(f"Disconnected from RTSP stream: {self.rtsp_url}")
            # Log disconnection event
            self.logger.log_disconnected()
        self.is_connected = False
    
    def is_stream_active(self):
        """
        Check if the RTSP stream is active
        
        Returns:
            bool: True if stream is active, False otherwise
        """
        if not self.is_connected or self.cap is None:
            return False
        
        try:
            ret, _ = self.cap.read()
            return ret
        except Exception:
            return False
    
    def get_frame(self):
        """
        Get a frame from the RTSP stream with automatic reconnection
        
        Returns:
            tuple: (success, frame) - success is True if frame was read successfully
        """
        if not self.is_connected or self.cap is None:
            logger.error("Cannot get frame: Not connected to RTSP stream")
            return False, None
        
        try:
            ret, frame = self.cap.read()
            if not ret:
                logger.warning("Failed to read frame from stream")
                # Try to reconnect once
                logger.info("Attempting to reconnect to stream...")
                if self.connect():
                    # Log reconnection event
                    self.logger.log_reconnected()
                    # Try reading again after reconnection
                    ret, frame = self.cap.read()
                    if ret:
                        return True, frame
                return False, None
            return True, frame
        except Exception as e:
            logger.error(f"Error reading frame: {e}")
            # Log error event
            self.logger.log_error(f"Frame read failed: {e}")
            return False, None
    
    def _extract_camera_name(self, rtsp_url):
        """
        Extract camera name from RTSP URL
        
        Args:
            rtsp_url (str): RTSP URL
            
        Returns:
            str: Extracted camera name
        """
        # Try to extract a meaningful name from the URL
        # Example: rtsp://admin:Admin123456@192.168.128.2:554/Streaming/Channels/101/
        
        # Extract channel if available
        channel_match = re.search(r'Channels/(\d+)', rtsp_url)
        if channel_match:
            channel = channel_match.group(1)
            return f"HQ Cam_{channel}"
        
        # If no channel found, use IP
        ip_match = re.search(r'@([\d\.]+):', rtsp_url)
        if ip_match:
            ip = ip_match.group(1)
            return f"Camera_{ip}"
        
        return "Camera"
