import os
import time
import shutil
import logging
from pathlib import Path
from ultralytics import YOLO
import cv2
import numpy as np
from datetime import datetime
from modules.gpu_utils import GPUManager, optimize_model_for_gpu

# Configure logging
logging.basicConfig(
    level=logging.INFO,
    format='%(asctime)s - %(name)s - %(levelname)s - %(message)s',
    handlers=[
        logging.StreamHandler(),
        logging.FileHandler("detection_validator.log")
    ]
)
logger = logging.getLogger("DetectionValidator")

class DetectionValidator:
    """
    Class to validate falcon and egg detections using a checker model
    """
    # Confidence thresholds for validation
    FALCON_CONF_THRESHOLD = 0.6
    EGG_CONF_THRESHOLD = 0.6
    
    # Validation model class IDs
    FALCON_CLASS_IDS = [16, 21]  # More strict subset of falcon classes
    EGG_CLASS_IDS = [80, 81, 0]  # Egg classes from both models
    
    def __init__(self, checker_model_path='yolo11l.pt', base_dir='output'):
        """
        Initialize the detection validator
        
        Args:
            checker_model_path (str): Path to the YOLOv8 model for validation
            base_dir (str): Base directory containing category folders and ALL Detections folder
        """
        self.base_dir = Path(base_dir)
        self.checker_model_path = checker_model_path
        
        # Define category directories to monitor
        self.category_dirs = {
            "Falcon": self.base_dir / "Falcon",
            "Falcon Moving": self.base_dir / "Falcon Moving",
            "Moving": self.base_dir / "Moving",
            "Falcons Together": self.base_dir / "Falcons Together",
            "Eggs": self.base_dir / "Eggs"
        }
        
        # Define target directory for validated detections
        self.validated_dir = self.base_dir / "ALL Detections"
        self.validated_dir.mkdir(exist_ok=True, parents=True)
        
        # Create processed directory for each category to avoid reprocessing
        self.processed_dirs = {}
        for category, dir_path in self.category_dirs.items():
            # Create the category directory if it doesn't exist
            dir_path.mkdir(exist_ok=True, parents=True)
            
            # Create the processed subdirectory
            processed_dir = dir_path / "processed"
            processed_dir.mkdir(exist_ok=True)
            self.processed_dirs[category] = processed_dir
        
        # Initialize GPU manager
        self.gpu_manager = GPUManager()
        
        # Load checker model
        try:
            logger.info(f"Loading checker model from {checker_model_path}")
            self.checker_model = YOLO(checker_model_path)
            # Move model to GPU if available
            self.checker_model = optimize_model_for_gpu(self.checker_model)
            logger.info(f"Checker model loaded successfully on {self.gpu_manager.get_device_name()}")
        except Exception as e:
            logger.error(f"Error loading checker model: {e}")
            self.checker_model = None
    
    def validate_detection(self, image_path, category):
        """
        Validate a detection using the checker model
        
        Args:
            image_path (Path): Path to the image file
            category (str): Detection category
            
        Returns:
            bool: True if detection is valid, False otherwise
            dict: Validation details
        """
        if self.checker_model is None:
            logger.error("Checker model not available")
            return False, {"error": "Checker model not available"}
        
        try:
            # Read the image
            image = cv2.imread(str(image_path))
            if image is None:
                logger.error(f"Could not read image: {image_path}")
                return False, {"error": "Could not read image"}
            
            # Run detection with checker model
            if category == "Eggs":
                # For egg detection, use egg classes
                results = self.checker_model(image, conf=self.EGG_CONF_THRESHOLD, classes=self.EGG_CLASS_IDS)[0]
                min_conf = self.EGG_CONF_THRESHOLD
            else:
                # For falcon detection, use falcon classes
                results = self.checker_model(image, conf=self.FALCON_CONF_THRESHOLD, classes=self.FALCON_CLASS_IDS)[0]
                min_conf = self.FALCON_CONF_THRESHOLD
            
            # Get detection boxes
            boxes = results.boxes
            
            # Check if any detections with sufficient confidence
            if boxes is None or len(boxes) == 0:
                return False, {"reason": f"No {category.lower()} detected by checker model"}
            
            # Get highest confidence
            confidences = [box.conf.item() for box in boxes]
            max_conf = max(confidences) if confidences else 0
            
            # Validate based on confidence
            is_valid = max_conf >= min_conf
            
            # Prepare validation details
            details = {
                "max_confidence": f"{max_conf:.2f}",
                "threshold": f"{min_conf:.2f}",
                "num_detections": len(boxes),
                "validated": is_valid
            }
            
            return is_valid, details
            
        except Exception as e:
            logger.error(f"Error validating detection: {e}")
            import traceback
            logger.error(traceback.format_exc())
            return False, {"error": str(e)}
    
    def process_new_detections(self):
        """
        Process new detections in all category folders
        """
        for category, dir_path in self.category_dirs.items():
            if not dir_path.exists():
                logger.warning(f"Category directory does not exist: {dir_path}")
                continue
                
            # Get all image files in the category directory
            image_files = list(dir_path.glob("*.jpg")) + list(dir_path.glob("*.png"))
            
            if not image_files:
                continue
                
            logger.info(f"Found {len(image_files)} images in {category} directory")
            
            # Process each image
            for image_path in image_files:
                # Skip if already processed
                processed_path = self.processed_dirs[category] / image_path.name
                if processed_path.exists():
                    continue
                
                # Skip if file is still being written (file size changing)
                try:
                    # Check if file is still being written by checking if size changes
                    size1 = image_path.stat().st_size
                    time.sleep(0.5)  # Short delay
                    size2 = image_path.stat().st_size
                    
                    if size1 != size2:
                        logger.info(f"Skipping {image_path.name} as it's still being written")
                        continue
                        
                    # Also check if the file is very recent (less than 2 seconds old)
                    # This helps avoid race conditions with multiple cameras
                    file_age = time.time() - image_path.stat().st_mtime
                    if file_age < 2.0:
                        logger.info(f"Skipping {image_path.name} as it's too recent (age: {file_age:.1f}s)")
                        continue
                except Exception as e:
                    logger.warning(f"Error checking file status for {image_path.name}: {e}")
                    continue
                    
                logger.info(f"Validating {category} detection: {image_path.name}")
                
                # Validate the detection
                is_valid, details = self.validate_detection(image_path, category)
                
                # Create validation log file
                log_path = image_path.with_suffix(".validation.txt")
                with open(log_path, 'w') as f:
                    f.write(f"Validation Results for {image_path.name}\n")
                    f.write(f"{'='*50}\n")
                    f.write(f"Category: {category}\n")
                    f.write(f"Timestamp: {datetime.now().strftime('%Y-%m-%d %H:%M:%S')}\n")
                    f.write(f"Validated: {is_valid}\n\n")
                    f.write("Details:\n")
                    for key, value in details.items():
                        f.write(f"{key}: {value}\n")
                
                if is_valid:
                    # Copy to validated directory
                    target_path = self.validated_dir / image_path.name
                    shutil.copy2(image_path, target_path)
                    logger.info(f"Validated and copied to ALL Detections: {image_path.name}")
                    
                    # Also copy the validation log
                    shutil.copy2(log_path, target_path.with_suffix(".validation.txt"))
                else:
                    logger.info(f"Detection not validated: {image_path.name}")
                
                # Move original to processed directory to avoid reprocessing
                shutil.move(image_path, processed_path)
                
                # Move log file to processed directory
                processed_log_path = processed_path.with_suffix(".validation.txt")
                shutil.move(log_path, processed_log_path)
    
    def run_validation_loop(self, interval=10):
        """
        Run continuous validation loop
        
        Args:
            interval (int): Interval in seconds between validation checks
        """
        logger.info(f"Starting validation loop with interval {interval} seconds")
        
        try:
            while True:
                self.process_new_detections()
                time.sleep(interval)
        except KeyboardInterrupt:
            logger.info("Validation loop stopped by user")
        except Exception as e:
            logger.error(f"Error in validation loop: {e}")
            import traceback
            logger.error(traceback.format_exc())


# Example usage
if __name__ == "__main__":
    validator = DetectionValidator(base_dir="output")
    validator.run_validation_loop()
