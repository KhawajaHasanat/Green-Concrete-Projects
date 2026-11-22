import pytesseract
import re
import logging
import datetime
import platform
import os
from PIL import Image

# Configure logging
logger = logging.getLogger(__name__)

class OCRProcessor:
    """
    Class to handle OCR processing of images to extract timestamp and camera name
    """
    def __init__(self):
        """
        Initialize the OCR processor
        """
        self.setup_tesseract()
        self.ocr_date = None
        self.ocr_day = None
        self.ocr_time = None
        self.ocr_timestamp = None
        self.camera_name = None
    
    def setup_tesseract(self):
        """
        Setup Tesseract OCR executable path
        """
        if platform.system() == "Windows":
            # Common installation paths for Tesseract on Windows
            tesseract_paths = [
                r"C:\Program Files\Tesseract-OCR\tesseract.exe",
                r"C:\Program Files (x86)\Tesseract-OCR\tesseract.exe",
            ]
            
            for path in tesseract_paths:
                if os.path.exists(path):
                    pytesseract.pytesseract.tesseract_cmd = path
                    logger.info(f"Found Tesseract at: {path}")
                    return
            
            logger.warning("Tesseract not found in common locations. Please install Tesseract OCR.")
    
    def process_image_regions(self, top_region, second_half_region, default_camera_name):
        """
        Process image regions with OCR to extract timestamp and camera name
        
        Args:
            top_region: Top region of the frame for timestamp extraction
            second_half_region: Second half region of the frame for camera name extraction
            default_camera_name: Default camera name to use if OCR fails
            
        Returns:
            bool: True if processing was successful
        """
        try:
            # Process top region for timestamp
            if top_region is not None:
                top_text = pytesseract.image_to_string(Image.fromarray(top_region))
                logger.info(f"OCR top region text: {top_text}")
                
                # Extract date, day, time from top text
                self.ocr_timestamp = top_text.strip()
                
                # Try to extract date, day, and time components
                date_match = re.search(r'(\d{4}-\d{2}-\d{2}|\d{2}-\d{2}-\d{4}|\d{2}/\d{2}/\d{4})', top_text)
                
                # Look for abbreviated day names (Sun, Mon, Tue, etc.) or full day names
                day_match = re.search(r'\b(Sun|Mon|Tue|Wed|Thu|Fri|Sat|Sunday|Monday|Tuesday|Wednesday|Thursday|Friday|Saturday)\b', top_text, re.IGNORECASE)
                
                time_match = re.search(r'(\d{1,2}:\d{2}:\d{2}|\d{1,2}:\d{2}\s*[AP]M)', top_text)
                
                if date_match:
                    self.ocr_date = date_match.group(1)
                    logger.info(f"Extracted date: {self.ocr_date}")
                else:
                    self.ocr_date = datetime.datetime.now().strftime("%Y-%m-%d")
                    logger.warning(f"Could not extract date from OCR, using current date: {self.ocr_date}")
                
                if day_match:
                    # Get the matched day abbreviation or full name
                    day_abbr = day_match.group(1).capitalize()
                    
                    # Map abbreviated days to full day names if needed
                    day_mapping = {
                        'Sun': 'Sunday',
                        'Mon': 'Monday',
                        'Tue': 'Tuesday',
                        'Wed': 'Wednesday',
                        'Thu': 'Thursday',
                        'Fri': 'Friday',
                        'Sat': 'Saturday'
                    }
                    
                    # If it's an abbreviation, get the full name; otherwise keep as is
                    if day_abbr in day_mapping:
                        self.ocr_day = day_mapping[day_abbr]
                    else:
                        self.ocr_day = day_abbr
                        
                    logger.info(f"Extracted day: {self.ocr_day} (from '{day_abbr}')")
                else:
                    self.ocr_day = datetime.datetime.now().strftime("%A")
                    logger.warning(f"Could not extract day from OCR, using current day: {self.ocr_day}")
                
                if time_match:
                    self.ocr_time = time_match.group(1)
                    logger.info(f"Extracted time: {self.ocr_time}")
                else:
                    self.ocr_time = datetime.datetime.now().strftime("%H:%M:%S")
                    logger.warning(f"Could not extract time from OCR, using current time: {self.ocr_time}")
            else:
                logger.warning("Top region is None, using current date/time")
                self.ocr_date = datetime.datetime.now().strftime("%Y-%m-%d")
                self.ocr_day = datetime.datetime.now().strftime("%A")
                self.ocr_time = datetime.datetime.now().strftime("%H:%M:%S")
            
            # Process second half region for camera name
            if second_half_region is not None:
                second_half_text = pytesseract.image_to_string(Image.fromarray(second_half_region))
                logger.info(f"OCR second half region text: {second_half_text}")
                
                # Extract camera name from second half text - specifically looking for HQ Cam_XX pattern
                camera_pattern = re.search(r'HQ\s*Cam[_\s]*(\d+)', second_half_text, re.IGNORECASE)
                if camera_pattern:
                    camera_number = camera_pattern.group(1)
                    self.camera_name = f"HQ Cam_{camera_number}"
                    logger.info(f"Extracted camera name: {self.camera_name}")
                else:
                    # If specific pattern not found, try to use any text that might be meaningful
                    if second_half_text and len(second_half_text.strip()) > 3:
                        # Clean up the camera name (remove newlines, extra spaces)
                        camera_name = re.sub(r'\s+', ' ', second_half_text.strip())
                        self.camera_name = camera_name
                        logger.info(f"Extracted camera name from text: {self.camera_name}")
                    else:
                        logger.warning(f"Could not extract camera name from OCR, using default: {default_camera_name}")
                        self.camera_name = default_camera_name
            else:
                logger.warning(f"Second half region is None, using default camera name: {default_camera_name}")
                self.camera_name = default_camera_name
            
            return True
        
        except Exception as e:
            logger.error(f"Error in OCR processing: {e}")
            self.ocr_date = datetime.datetime.now().strftime("%Y-%m-%d")
            self.ocr_day = datetime.datetime.now().strftime("%A")
            self.ocr_time = datetime.datetime.now().strftime("%H:%M:%S")
            self.camera_name = default_camera_name
            return False
    
    def process_ocr(self, ocr_regions):
        """
        Process OCR regions to extract timestamp and camera name
        
        Args:
            ocr_regions (dict): Dictionary containing top_region and second_half_region
            
        Returns:
            bool: True if processing was successful
        """
        if not ocr_regions or 'top_region' not in ocr_regions or 'second_half_region' not in ocr_regions:
            logger.error("Invalid OCR regions provided")
            return False
            
        top_region = ocr_regions.get('top_region')
        second_half_region = ocr_regions.get('second_half_region')
        default_camera_name = ocr_regions.get('default_camera_name', 'Unknown Camera')
        
        return self.process_image_regions(top_region, second_half_region, default_camera_name)
    
    def generate_filename(self, category=None):
        """
        Generate a filename based on OCR data
        
        Args:
            category (str, optional): Detection category to include in filename
            
        Returns:
            str: Generated filename
        """
        try:
            # Format: Camera Name - Date - Day - Time - Category.jpg
            if category:
                filename = f"{self.camera_name} - {self.ocr_date} - {self.ocr_day} - {self.ocr_time} - {category}.jpg"
            else:
                filename = f"{self.camera_name} - {self.ocr_date} - {self.ocr_day} - {self.ocr_time}.mp4"
            
            # Replace any invalid characters
            filename = re.sub(r'[<>:"/\\|?*]', '_', filename)
            return filename
        except Exception as e:
            logger.error(f"Error generating filename: {e}")
            # Fallback to timestamp-based filename
            timestamp = datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
            if category:
                return f"Camera_{timestamp}_{category}.jpg"
            else:
                return f"Camera_{timestamp}.mp4"
