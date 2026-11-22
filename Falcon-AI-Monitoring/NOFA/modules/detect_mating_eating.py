"""
Helper module for mating and eating detection functionality
"""
import cv2
import numpy as np
import logging

logger = logging.getLogger(__name__)

def detect_mating(frame, model, class_ids, color, frame_count, save_callback):
    """
    Detect mating behavior in a frame using the provided model
    
    Args:
        frame: Input frame
        model: YOLO model for mating detection
        class_ids: Class IDs to detect
        color: Color to use for drawing detections
        frame_count: Current frame count
        save_callback: Callback function to save detection images
        
    Returns:
        tuple: (annotated_frame, detection_count)
    """
    if model is None:
        return frame, 0
        
    # Make a copy of the frame for annotations
    annotated_frame = frame.copy()
    
    # Run detection
    results = model(frame, conf=0.5, classes=class_ids, verbose=False)[0]
    boxes_result = results.boxes
    
    # Process detections
    mating_boxes = []
    if boxes_result is not None:
        for box in boxes_result:
            x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
            mating_boxes.append((x1, y1, x2, y2))
            
            # Draw detection on frame
            cv2.rectangle(annotated_frame, (x1, y1), (x2, y2), color, 2)
            cv2.putText(annotated_frame, "Falcon Mating", (x1, y1 - 10), 
                        cv2.FONT_HERSHEY_SIMPLEX, 0.8, color, 2)
    
    # Save detection if found
    if len(mating_boxes) > 0:
        detection_info = {
            "Number of detections": len(mating_boxes),
            "Frame": frame_count,
            "Mating locations": [f"({x1},{y1},{x2},{y2})" for (x1,y1,x2,y2) in mating_boxes]
        }
        save_callback(annotated_frame, "Falcon Mating", frame_count, detection_info)
        
    return annotated_frame, len(mating_boxes)

def detect_eating(frame, model, class_ids, color, frame_count, save_callback):
    """
    Detect eating behavior in a frame using the provided model
    
    Args:
        frame: Input frame
        model: YOLO model for eating detection
        class_ids: Class IDs to detect
        color: Color to use for drawing detections
        frame_count: Current frame count
        save_callback: Callback function to save detection images
        
    Returns:
        tuple: (annotated_frame, detection_count)
    """
    if model is None:
        return frame, 0
        
    # Make a copy of the frame for annotations
    annotated_frame = frame.copy()
    
    # Run detection
    results = model(frame, conf=0.5, classes=class_ids, verbose=False)[0]
    boxes_result = results.boxes
    
    # Process detections
    eating_boxes = []
    if boxes_result is not None:
        for box in boxes_result:
            x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
            eating_boxes.append((x1, y1, x2, y2))
            
            # Draw detection on frame
            cv2.rectangle(annotated_frame, (x1, y1), (x2, y2), color, 2)
            cv2.putText(annotated_frame, "Falcon Eating", (x1, y1 - 10), 
                        cv2.FONT_HERSHEY_SIMPLEX, 0.8, color, 2)
    
    # Save detection if found
    if len(eating_boxes) > 0:
        detection_info = {
            "Number of detections": len(eating_boxes),
            "Frame": frame_count,
            "Eating locations": [f"({x1},{y1},{x2},{y2})" for (x1,y1,x2,y2) in eating_boxes]
        }
        save_callback(annotated_frame, "Falcon Eating", frame_count, detection_info)
        
    return annotated_frame, len(eating_boxes)
