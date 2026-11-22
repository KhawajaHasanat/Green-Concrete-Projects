"""
Extension module for the FalconDetector class to handle mating and eating detection
"""
import cv2
import numpy as np
import logging
from modules.gpu_utils import GPU_INFERENCE_LOCK

logger = logging.getLogger(__name__)

def process_mating_eating(detector, frame, frame_count, num_falcons=None):
    """
    Process a frame for mating and eating detection
    
    Args:
        detector: FalconDetector instance
        frame: Input frame
        frame_count: Current frame count
        num_falcons: Optional count of falcons detected by primary tracker (for cascaded gating)
        
    Returns:
        tuple: (annotated_frame, mating_detected, eating_detected)
    """
    annotated_frame = frame.copy()
    mating_detected = False
    eating_detected = False

    # Smart cascaded gating: if 0 falcons are present in the frame, only sample
    # behavioral models periodically (every 5th processed frame) instead of every frame.
    if num_falcons is not None and num_falcons == 0 and (frame_count % 5 != 0):
        return annotated_frame, False, False
    
    # Process mating detection if model is available
    if detector.mating_model is not None and detector.DETECT_MATING:
        mating_boxes = []
        
        # Run detection inside shared GPU lock with verbose=False
        with GPU_INFERENCE_LOCK:
            mating_result = detector.mating_model(
                frame,
                device=str(detector.device),
                conf=0.5,
                classes=detector.MATING_MODEL_CLASS_IDS,
                verbose=False
            )[0]
        mating_boxes_result = mating_result.boxes
        
        if mating_boxes_result is not None:
            for box in mating_boxes_result:
                x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
                mating_boxes.append((x1, y1, x2, y2))
                
                # Draw detection on frame
                cv2.rectangle(annotated_frame, (x1, y1), (x2, y2), detector.MATING_COLOR, 2)
                cv2.putText(annotated_frame, "Falcon Mating", (x1, y1 - 10), 
                            cv2.FONT_HERSHEY_SIMPLEX, 0.8, detector.MATING_COLOR, 2)
        
        # Save detection if found
        if len(mating_boxes) > 0:
            mating_detected = True
            detection_info = {
                "Number of detections": len(mating_boxes),
                "Frame": frame_count,
                "Mating locations": [f"({x1},{y1},{x2},{y2})" for (x1,y1,x2,y2) in mating_boxes]
            }
            detector.save_annotated_image(annotated_frame, "Falcon Mating", frame_count, detection_info)
    
    # Process eating detection if model is available
    if detector.eating_model is not None and detector.DETECT_EATING:
        eating_boxes = []
        
        # Run detection with lower confidence threshold inside shared GPU lock with verbose=False
        with GPU_INFERENCE_LOCK:
            eating_result = detector.eating_model(
                frame,
                device=str(detector.device),
                conf=0.3,
                classes=detector.EATING_MODEL_CLASS_IDS,
                verbose=False
            )[0]
        eating_boxes_result = eating_result.boxes
        
        if eating_boxes_result is not None:
            for box in eating_boxes_result:
                # Get original coordinates
                x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
                conf = box.conf[0].item()
                
                # Original box dimensions
                orig_w = x2 - x1
                orig_h = y2 - y1
                
                # Calculate expansion in pixels
                expand_left_px = int(orig_w * 0.05)   # 5% left expansion
                expand_right_px = int(orig_w * 0.10)  # 10% right expansion
                expand_top_px = int(orig_h * 0.05)    # 5% top expansion
                expand_bottom_px = int(orig_h * 0.15) # 15% bottom expansion
                
                # Apply expansions to original coordinates
                new_x1 = x1 - expand_left_px
                new_y1 = y1 - expand_top_px
                new_x2 = x2 + expand_right_px
                new_y2 = y2 + expand_bottom_px
                
                # Apply shift to move the entire box
                shift_x_px = int(orig_w * 0.40)  # 40% horizontal shift
                shift_y_px = int(orig_h * 0.30)  # 30% vertical shift
                
                new_x1 += shift_x_px
                new_x2 += shift_x_px
                new_y1 += shift_y_px
                new_y2 += shift_y_px
                
                # Ensure minimum dimensions
                current_w = new_x2 - new_x1
                current_h = new_y2 - new_y1
                
                if current_w < 20:  # Minimum width
                    center_x = (new_x1 + new_x2) // 2
                    new_x1 = center_x - 10
                    new_x2 = center_x + 10
                    
                if current_h < 30:  # Minimum height
                    center_y = (new_y1 + new_y2) // 2
                    new_y1 = center_y - 15
                    new_y2 = center_y + 15
                
                # Clip to image bounds
                new_x1 = max(0, new_x1)
                new_y1 = max(0, new_y1)
                new_x2 = min(frame.shape[1], new_x2)
                new_y2 = min(frame.shape[0], new_y2)
                
                # Store adjusted box
                eating_boxes.append((new_x1, new_y1, new_x2, new_y2))
                
                # Draw detection on frame with adjusted box
                cv2.rectangle(annotated_frame, (new_x1, new_y1), (new_x2, new_y2), detector.EATING_COLOR, 2)
                
                # Add label with background
                label = f"Falcon Eating {conf:.2f}"
                label_size = cv2.getTextSize(label, cv2.FONT_HERSHEY_SIMPLEX, 0.8, 2)[0]
                
                # Draw label background
                cv2.rectangle(annotated_frame, 
                             (new_x1, new_y1 - label_size[1] - 10), 
                             (new_x1 + label_size[0], new_y1), 
                             detector.EATING_COLOR, -1)
                
                # Draw label text
                cv2.putText(annotated_frame, label, (new_x1, new_y1 - 5),
                            cv2.FONT_HERSHEY_SIMPLEX, 0.8, (255, 255, 255), 2)
        
        # Save detection if found
        if len(eating_boxes) > 0:
            eating_detected = True
            detection_info = {
                "Number of detections": len(eating_boxes),
                "Frame": frame_count,
                "Eating locations": [f"({x1},{y1},{x2},{y2})" for (x1,y1,x2,y2) in eating_boxes]
            }
            detector.save_annotated_image(annotated_frame, "Falcon Eating", frame_count, detection_info)
    
    return annotated_frame, mating_detected, eating_detected
