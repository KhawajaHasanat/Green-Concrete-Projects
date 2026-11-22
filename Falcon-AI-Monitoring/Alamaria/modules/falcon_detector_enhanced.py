"""
Enhanced Falcon Detector with support for coupling and eating detection
"""
import cv2
import numpy as np
import os
import logging
from datetime import datetime
from pathlib import Path
from ultralytics import YOLO
from modules.falcon_detector import FalconDetector
from modules.gpu_utils import optimize_model_for_gpu

logger = logging.getLogger(__name__)

class EnhancedFalconDetector(FalconDetector):
    """
    Enhanced version of FalconDetector with support for coupling and eating detection
    """
    
    def __init__(self, falcon_model_path='yolo11l.pt', egg_model_path=None, 
                 coupling_model_path=None, eating_model_path=None, 
                 output_dir='output', rtsp_url=None, use_category_folders=False):
        """
        Initialize the enhanced falcon detector with multiple models
        """
        # Call parent constructor with correct parameter order
        super().__init__(falcon_model_path=falcon_model_path, 
                         egg_model_path=egg_model_path, 
                         output_dir=output_dir, 
                         rtsp_url=rtsp_url, 
                         use_category_folders=use_category_folders)
        
        # Store additional model paths
        self.coupling_model_path = coupling_model_path
        self.eating_model_path = eating_model_path
        
        # Class IDs for coupling detection model
        self.COUPLING_MODEL_CLASS_IDS = [0]  # Coupling class in the dedicated coupling model
        
        # Class IDs for eating detection model
        self.EATING_MODEL_CLASS_IDS = [0]  # Eating class in the dedicated eating model
        
        # Detection colors for new categories
        self.COUPLING_COLOR = (255, 0, 255)  # Magenta (coupling)
        self.EATING_COLOR = (255, 165, 0)    # Orange (eating)
        
        # Detection flags for new categories
        self.DETECT_COUPLING = True  # Coupling detection
        self.DETECT_EATING = True    # Eating detection
        
        # Load coupling detection model if provided
        self.coupling_model = None
        if coupling_model_path:
            try:
                logger.info(f"Loading coupling detection model from {coupling_model_path}")
                self.coupling_model = YOLO(coupling_model_path)
                # Move model to GPU if available
                self.coupling_model = optimize_model_for_gpu(self.coupling_model)
                logger.info(f"Coupling detection model loaded successfully on {self.gpu_manager.get_device_name()}")
            except Exception as e:
                logger.error(f"Error loading coupling model: {e}")
                logger.warning("Coupling detection will be disabled")
                
        # Load eating detection model if provided
        self.eating_model = None
        if eating_model_path:
            try:
                logger.info(f"Loading eating detection model from {eating_model_path}")
                self.eating_model = YOLO(eating_model_path)
                # Move model to GPU if available
                self.eating_model = optimize_model_for_gpu(self.eating_model)
                logger.info(f"Eating detection model loaded successfully on {self.gpu_manager.get_device_name()}")
            except Exception as e:
                logger.error(f"Error loading eating model: {e}")
                logger.warning("Eating detection will be disabled")
    
    def _create_output_dirs(self):
        """
        Create output directories for saving detection images and videos
        """
        # Call parent method to create standard directories
        super()._create_output_dirs()
        
        # Create additional directories for new categories
        self.coupling_dir = self.output_dir / "Falcon Coupling"
        self.coupling_dir.mkdir(exist_ok=True)
        
        self.eating_dir = self.output_dir / "Falcon Eating"
        self.eating_dir.mkdir(exist_ok=True)
    
    def save_annotated_image(self, frame, category, frame_idx, detection_info=None):
        """
        Override to handle new categories (Falcon Coupling and Falcon Eating)
        Saves to category folder and centralized All_Room_Detections folder
        """
        # For new categories, use category-specific directories
        if category == "Falcon Coupling":
            save_dir = self.coupling_dir
        elif category == "Falcon Eating":
            save_dir = self.eating_dir
        else:
            # Use parent method for standard categories
            return super().save_annotated_image(frame, category, frame_idx, detection_info)
        
        # Generate timestamp for filename and overlay
        timestamp = datetime.now().strftime("%Y-%m-%d %H:%M:%S")
        date_only = datetime.now().strftime("%Y-%m-%d")
        time_only = datetime.now().strftime("%H:%M:%S")
        
        # Create a copy of the frame for adding overlay information
        annotated_frame = frame.copy()
        
        # Add overlay information to the frame
        # Create a semi-transparent black bar at the top for the text
        h, w = annotated_frame.shape[:2]
        overlay = annotated_frame.copy()
        cv2.rectangle(overlay, (0, 0), (w, 80), (0, 0, 0), -1)
        cv2.addWeighted(overlay, 0.7, annotated_frame, 0.3, 0, annotated_frame)
        
        # Add room information and timestamp
        font = cv2.FONT_HERSHEY_SIMPLEX
        font_scale = 0.7
        font_thickness = 2
        font_color = (255, 255, 255)  # White text
        
        # Line 1: Room information
        room_text = f"{self.device_id}: {self.room_name}" if self.device_id else "Unknown Location"
        cv2.putText(annotated_frame, room_text, (10, 25), font, font_scale, font_color, font_thickness)
        
        # Line 2: Date and time
        datetime_text = f"Date: {date_only} | Time: {time_only}"
        cv2.putText(annotated_frame, datetime_text, (10, 55), font, font_scale, font_color, font_thickness)
        
        # Line 3: Detection category
        category_text = f"Detection: {category}"
        cv2.putText(annotated_frame, category_text, (w - 300, 25), font, font_scale, font_color, font_thickness)
        
        # Extract room number from room name
        room_number = ""
        if self.room_name and "Room" in self.room_name:
            # Extract just the number part
            parts = self.room_name.split()
            for part in parts:
                if part.isdigit():
                    room_number = part
                    break
        elif self.room_name and "Nest" in self.room_name:
            # Extract just the number part
            parts = self.room_name.split()
            for part in parts:
                if part.isdigit():
                    room_number = part
                    break
        
        # If we couldn't extract a room number, use a default
        if not room_number:
            room_number = "000"
        
        # Map category to simplified format
        category_simplified = category
        if category == "Falcon Coupling":
            category_simplified = "Coupling"
        elif category == "Falcon Eating":
            category_simplified = "Eating"
        
        # Create filename with the new format: roomno-datetime-category.jpg
        filename = f"{room_number}-{datetime.now().strftime('%Y%m%d%H%M%S')}-{category_simplified}.jpg"
        save_path = save_dir / filename
        
        # Save the image with overlay
        try:
            cv2.imwrite(str(save_path), annotated_frame)
            logger.info(f"Saved {category} detection to {save_path}")
            
            # Create or append to a log file for this category
            log_file_path = save_dir / f"{category}_detections.log"
            with open(log_file_path, 'a') as log_file:
                log_file.write(f"{timestamp}: {filename}\n")
                if detection_info:
                    for key, value in detection_info.items():
                        log_file.write(f"  {key}: {value}\n")
                log_file.write("\n")
            
            # Enforce maximum number of images per category
            self._enforce_image_limit(save_dir, self.MAX_IMAGES_PER_CATEGORY)
            
            return save_path
        except Exception as e:
            logger.error(f"Error saving detection image: {e}")
            return None
    
    def process_video(self, video_file_path, output_video_path=None):
        """
        Process a local video file with enhanced detection capabilities
        """
        # Use the parent class's process_video method
        result = super().process_video(video_file_path, output_video_path)
        
        # Additional processing for coupling and eating detection
        if result and (self.coupling_model is not None or self.eating_model is not None):
            logger.info("Running additional detection for coupling and eating behaviors...")
            
            # Open the video file again
            cap = cv2.VideoCapture(video_file_path)
            if not cap.isOpened():
                logger.error(f"Failed to open video file for additional processing: {video_file_path}")
                return result
            
            frame_count = 0
            total_frames = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
            
            try:
                while True:
                    # Read frame from video
                    ret, frame = cap.read()
                    if not ret:
                        break
                    
                    # Update progress every 100 frames
                    if frame_count % 100 == 0:
                        progress = (frame_count / total_frames) * 100
                        logger.info(f"Additional processing: {progress:.1f}% complete ({frame_count}/{total_frames} frames)")
                    
                    # Process coupling detection
                    if self.coupling_model is not None and self.DETECT_COUPLING:
                        coupling_result = self.coupling_model(frame, conf=0.5, classes=self.COUPLING_MODEL_CLASS_IDS)[0]
                        coupling_boxes = []
                        
                        for box in coupling_result.boxes:
                            x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
                            coupling_boxes.append((x1, y1, x2, y2))
                        
                        if coupling_boxes:
                            # Create annotated frame
                            annotated_frame = frame.copy()
                            for (x1, y1, x2, y2) in coupling_boxes:
                                cv2.rectangle(annotated_frame, (x1, y1), (x2, y2), self.COUPLING_COLOR, 2)
                                cv2.putText(annotated_frame, "Falcon Coupling", (x1, y1 - 10), 
                                            cv2.FONT_HERSHEY_SIMPLEX, 0.8, self.COUPLING_COLOR, 2)
                            
                            # Save detection
                            detection_info = {
                                "Number of detections": len(coupling_boxes),
                                "Frame": frame_count,
                                "Locations": [f"({x1},{y1},{x2},{y2})" for (x1,y1,x2,y2) in coupling_boxes]
                            }
                            self.save_annotated_image(annotated_frame, "Falcon Coupling", frame_count, detection_info)
                    
                    # Process eating detection
                    if self.eating_model is not None and self.DETECT_EATING:
                        eating_result = self.eating_model(frame, conf=0.5, classes=self.EATING_MODEL_CLASS_IDS)[0]
                        eating_boxes = []
                        
                        for box in eating_result.boxes:
                            x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
                            eating_boxes.append((x1, y1, x2, y2))
                        
                        if eating_boxes:
                            # Create annotated frame
                            annotated_frame = frame.copy()
                            for (x1, y1, x2, y2) in eating_boxes:
                                cv2.rectangle(annotated_frame, (x1, y1), (x2, y2), self.EATING_COLOR, 2)
                                cv2.putText(annotated_frame, "Falcon Eating", (x1, y1 - 10), 
                                            cv2.FONT_HERSHEY_SIMPLEX, 0.8, self.EATING_COLOR, 2)
                            
                            # Save detection
                            detection_info = {
                                "Number of detections": len(eating_boxes),
                                "Frame": frame_count,
                                "Locations": [f"({x1},{y1},{x2},{y2})" for (x1,y1,x2,y2) in eating_boxes]
                            }
                            self.save_annotated_image(annotated_frame, "Falcon Eating", frame_count, detection_info)
                    
                    frame_count += 1
                
                logger.info(f"Additional processing complete! {frame_count} frames processed.")
                
            except Exception as e:
                logger.error(f"Error in additional processing: {e}")
                import traceback
                logger.error(traceback.format_exc())
            
            finally:
                # Release resources
                cap.release()
        
        return result
