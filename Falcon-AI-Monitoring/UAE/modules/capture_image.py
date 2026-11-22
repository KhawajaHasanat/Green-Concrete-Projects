import cv2
import numpy as np
import logging
import datetime
from pathlib import Path

# Configure logging
logger = logging.getLogger(__name__)

class ImageCapture:
    """
    Class to handle capturing images from RTSP stream for OCR processing
    """
    def __init__(self, rtsp_stream, images_dir):
        """
        Initialize the image capture handler
        
        Args:
            rtsp_stream: RTSPStream object
            images_dir (str): Directory to save captured images
        """
        self.rtsp_stream = rtsp_stream
        self.images_dir = Path(images_dir)
        self.images_dir.mkdir(exist_ok=True, parents=True)
    
    def capture_frame(self):
        """
        Capture a frame from the RTSP stream
        
        Returns:
            tuple: (success, frame) - success is True if frame was captured successfully
        """
        logger.info("Capturing frame for OCR processing...")
        
        # Try to get a good frame
        max_attempts = 10
        for attempt in range(max_attempts):
            success, frame = self.rtsp_stream.get_frame()
            
            if success and frame is not None and not np.all(frame == 0):
                logger.info(f"Successfully captured frame on attempt {attempt+1}")
                
                # Save the captured image for reference
                timestamp = datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
                img_path = self.images_dir / f"ocr_capture_{timestamp}.jpg"
                cv2.imwrite(str(img_path), frame)
                logger.info(f"Saved OCR capture image to: {img_path}")
                
                return True, frame
            
            logger.warning(f"Failed to capture good frame, attempt {attempt+1}/{max_attempts}")
            
        logger.error("Failed to capture frame after multiple attempts")
        return False, None
    
    def extract_regions(self, frame):
        """
        Extract regions from the frame for OCR processing
        
        Args:
            frame: The captured frame
            
        Returns:
            tuple: (top_region, second_half_region) - regions for OCR processing
        """
        if frame is None:
            logger.error("Cannot extract regions: Frame is None")
            return None, None
        
        try:
            height, width = frame.shape[:2]
            
            # Define regions for OCR
            # Top region for timestamp (date, day, time)
            top_region = frame[0:int(height*0.1), 0:width]
            # Second half of the image for camera name
            second_half_region = frame[int(height*0.5):height, 0:width]
            
            # Save regions for debugging
            timestamp = datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
            top_path = self.images_dir / f"ocr_top_{timestamp}.jpg"
            second_half_path = self.images_dir / f"ocr_second_half_{timestamp}.jpg"
            cv2.imwrite(str(top_path), top_region)
            cv2.imwrite(str(second_half_path), second_half_region)
            
            logger.info(f"Extracted and saved OCR regions")
            
            return top_region, second_half_region
        
        except Exception as e:
            logger.error(f"Error extracting regions: {e}")
            return None, None
            
    def extract_ocr_regions(self, frame):
        """
        Extract OCR regions from the frame and return as a dictionary
        
        Args:
            frame: The captured frame
            
        Returns:
            dict: Dictionary containing OCR regions or None if extraction failed
        """
        if frame is None:
            logger.error("Cannot extract OCR regions: Frame is None")
            return None
            
        try:
            top_region, second_half_region = self.extract_regions(frame)
            
            if top_region is None or second_half_region is None:
                logger.error("Failed to extract OCR regions")
                return None
                
            # Get default camera name from RTSP stream
            default_camera_name = self.rtsp_stream.default_camera_name if hasattr(self.rtsp_stream, 'default_camera_name') else "Unknown Camera"
            
            # Return regions as a dictionary
            return {
                'top_region': top_region,
                'second_half_region': second_half_region,
                'default_camera_name': default_camera_name
            }
            
        except Exception as e:
            logger.error(f"Error extracting OCR regions: {e}")
            return None
