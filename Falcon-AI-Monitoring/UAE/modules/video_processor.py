import cv2
import time
import os
import datetime
import logging
import numpy as np
from pathlib import Path
import sys

# Configure logging
logging.basicConfig(
    level=logging.INFO,
    format='%(asctime)s - %(name)s - %(levelname)s - %(message)s',
    handlers=[
        logging.FileHandler("video_processor.log"),
        logging.StreamHandler(sys.stdout)
    ]
)

logger = logging.getLogger(__name__)

def process_video_images_only(detector, video_path):
    """
    Process a video file with the detector, saving only detection images (no output video)
    
    Args:
        detector: FalconDetector instance
        video_path: Path to the video file
        
    Returns:
        bool: True if successful
    """
    try:
        logger.info(f"Processing video: {video_path}")
        
        # Open the video file
        cap = cv2.VideoCapture(video_path)
        if not cap.isOpened():
            logger.error(f"Error: Could not open video file {video_path}")
            return False
        
        # Get video properties
        frame_count = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
        fps = cap.get(cv2.CAP_PROP_FPS)
        
        logger.info(f"Video has {frame_count} frames at {fps} fps")
        
        # Reset tracking variables
        detector.prev_falcon_centers = []
        detector.frame_count = 0
        
        # Process frames
        frame_idx = 0
        while True:
            ret, frame = cap.read()
            if not ret:
                break
                
            # Process every 5th frame to speed up processing
            if frame_idx % 5 == 0:
                logger.info(f"Processing frame {frame_idx}/{frame_count} ({frame_idx/frame_count*100:.1f}%)")
                
                # Process frame with falcon detection model
                device_arg = str(getattr(detector, 'device', 'cuda'))
                falcon_results = detector.falcon_model(frame, device=device_arg, conf=0.5, classes=detector.FALCON_CLASS_IDS)[0]
                
                # Process detections from falcon model
                falcon_boxes_result = falcon_results.boxes
                current_centers = []
                falcon_data = []  # (box, center, is_moving)
                falcon_boxes = []  # For the Falcons Together logic
                
                if falcon_boxes_result is not None:
                    for i, box in enumerate(falcon_boxes_result):
                        class_id = int(box.cls[0].item())
                        x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
                        center = ((x1 + x2) // 2, (y1 + y2) // 2)
                        
                        # Check movement (basic movement detection)
                        moving = False
                        if i < len(detector.prev_falcon_centers):
                            prev_center = detector.prev_falcon_centers[i]
                            dist = np.sqrt((center[0] - prev_center[0])**2 + (center[1] - prev_center[1])**2)
                            if dist > detector.MOTION_THRESHOLD:
                                moving = True
                        
                        # Check for flying (enhanced movement detection)
                        is_flying, flying_info = detector.detect_flying(i, center, frame_idx)
                                
                        current_centers.append(center)
                        falcon_data.append(((x1, y1, x2, y2), center, moving, is_flying, flying_info))
                        falcon_boxes.append(box)  # Store the original box for Falcons Together logic
                
                # Process frame with egg detection model if available
                egg_boxes = []
                if detector.DETECT_EGGS:
                    if detector.egg_model is not None:
                        # Use dedicated egg model
                        egg_results = detector.egg_model(frame, device=device_arg, conf=0.5, classes=detector.EGG_MODEL_CLASS_IDS)[0]
                        egg_boxes_result = egg_results.boxes
                        
                        if egg_boxes_result is not None:
                            for box in egg_boxes_result:
                                x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
                                egg_boxes.append((x1, y1, x2, y2))
                    else:
                        # Fallback to falcon model for egg detection if egg model is not available
                        orange_results = detector.falcon_model(frame, device=device_arg, conf=0.5, classes=detector.EGG_ORANGE_CLASS_IDS)[0]
                        orange_boxes_result = orange_results.boxes
                        
                        if orange_boxes_result is not None:
                            for box in orange_boxes_result:
                                class_id = int(box.cls[0].item())
                                if class_id in detector.EGG_ORANGE_CLASS_IDS:
                                    x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
                                    egg_boxes.append((x1, y1, x2, y2))
                
                # Create annotated frame
                annotated_frame = frame.copy()
                
                # Check for falcons together (close proximity)
                falcons_together = False
                if len(falcon_boxes) >= 2:
                    # Check all pairs of falcons
                    for i in range(len(falcon_boxes)):
                        for j in range(i+1, len(falcon_boxes)):
                            # Get centers
                            center_i = detector.get_box_center(falcon_boxes[i].xyxy[0].cpu().numpy())
                            center_j = detector.get_box_center(falcon_boxes[j].xyxy[0].cpu().numpy())
                            
                            # Calculate distance
                            distance = detector.euclidean_distance(center_i, center_j)
                            
                            # Check if falcons are close enough
                            if distance < detector.FALCONS_TOGETHER_DISTANCE:
                                falcons_together = True
                                break
                        if falcons_together:
                            break
                
                # Draw detections on frame
                if falcons_together and detector.DETECT_FALCONS_TOGETHER:
                    # Draw merged box for falcons together
                    merged_box = None
                    for i in range(len(falcon_boxes)):
                        for j in range(i+1, len(falcon_boxes)):
                            center_i = detector.get_box_center(falcon_boxes[i].xyxy[0].cpu().numpy())
                            center_j = detector.get_box_center(falcon_boxes[j].xyxy[0].cpu().numpy())
                            distance = detector.euclidean_distance(center_i, center_j)
                            
                            if distance < detector.FALCONS_TOGETHER_DISTANCE:
                                box_i = falcon_data[i][0]
                                box_j = falcon_data[j][0]
                                merged_box = detector.merge_boxes((box_i, center_i), (box_j, center_j))
                                
                                # Draw merged box
                                x_min, y_min, x_max, y_max = merged_box
                                cv2.rectangle(annotated_frame, 
                                              (int(x_min), int(y_min)), 
                                              (int(x_max), int(y_max)), 
                                              detector.FALCON_COLOR_TOGETHER, 2)
                                cv2.putText(annotated_frame, 
                                            "Falcons Together", 
                                            (int(x_min), int(y_min) - 10), 
                                            cv2.FONT_HERSHEY_SIMPLEX, 0.8, 
                                            detector.FALCON_COLOR_TOGETHER, 2)
                                break
                        if merged_box is not None:
                            break
                            
                    # Save image if falcons together are detected
                    detection_info = {
                        "Number of falcons": len(falcon_boxes),
                        "Distance between falcons": f"{distance:.2f} pixels",
                        "Frame": frame_idx,
                        "Location": f"x_min={int(x_min)}, y_min={int(y_min)}, x_max={int(x_max)}, y_max={int(y_max)}"
                    }
                    detector.save_annotated_image(annotated_frame, "Falcons Together", frame_idx, detection_info)
                else:
                    # Draw individual falcons
                    for (box, center, moving, is_flying, flying_info) in falcon_data:
                        x1, y1, x2, y2 = box
                        
                        # Handle flying detection (takes precedence over regular movement)
                        if is_flying and detector.DETECT_FALCON_FLYING:
                            # Draw flying falcon with blue color
                            cv2.rectangle(annotated_frame, (x1, y1), (x2, y2), detector.FALCON_COLOR_FLYING, 2)
                            cv2.putText(annotated_frame, "Moving", (x1, y1 - 10), 
                                        cv2.FONT_HERSHEY_SIMPLEX, 0.8, detector.FALCON_COLOR_FLYING, 2)
                            
                            # Save image if flying falcon is detected
                            detection_info = {
                                "Position": f"({center[0]:.2f}, {center[1]:.2f})",
                                "Velocity": f"{flying_info['velocity']:.2f} pixels/frame",
                                "Displacement": f"{flying_info['total_displacement']:.2f} pixels",
                                "Frame": frame_idx,
                                "Location": f"x1={x1}, y1={y1}, x2={x2}, y2={y2}"
                            }
                            detector.save_annotated_image(annotated_frame, "Moving", frame_idx, detection_info)
                        
                        # Handle regular movement if not flying
                        elif moving and detector.DETECT_FALCON_MOVING and not is_flying:
                            # Draw moving falcon
                            cv2.rectangle(annotated_frame, (x1, y1), (x2, y2), detector.FALCON_COLOR_MOVING, 2)
                            cv2.putText(annotated_frame, "Falcon Moving", (x1, y1 - 10), 
                                        cv2.FONT_HERSHEY_SIMPLEX, 0.8, detector.FALCON_COLOR_MOVING, 2)
                            
                            # Save image if moving falcon is detected
                            detection_info = {
                                "Position": f"({center[0]:.2f}, {center[1]:.2f})",
                                "Movement distance": f"{dist:.2f} pixels",
                                "Frame": frame_idx,
                                "Location": f"x1={x1}, y1={y1}, x2={x2}, y2={y2}"
                            }
                            detector.save_annotated_image(annotated_frame, "Falcon Moving", frame_idx, detection_info)
                        elif detector.DETECT_FALCON_STANDALONE:
                            # Draw standalone falcon
                            cv2.rectangle(annotated_frame, (x1, y1), (x2, y2), detector.FALCON_COLOR_SEPARATE, 2)
                            cv2.putText(annotated_frame, "Falcon", (x1, y1 - 10), 
                                        cv2.FONT_HERSHEY_SIMPLEX, 0.8, detector.FALCON_COLOR_SEPARATE, 2)
                            
                            # Save image if standalone falcon is detected
                            detection_info = {
                                "Position": f"({center[0]:.2f}, {center[1]:.2f})",
                                "Frame": frame_idx,
                                "Location": f"x1={x1}, y1={y1}, x2={x2}, y2={y2}"
                            }
                            detector.save_annotated_image(annotated_frame, "Falcon", frame_idx, detection_info)
                
                # Draw eggs
                if detector.DETECT_EGGS and len(egg_boxes) > 0:
                    for (x1, y1, x2, y2) in egg_boxes:
                        cv2.rectangle(annotated_frame, (x1, y1), (x2, y2), detector.EGGS_COLOR, 2)
                        cv2.putText(annotated_frame, "Eggs", (x1, y1 - 10), 
                                    cv2.FONT_HERSHEY_SIMPLEX, 0.8, detector.EGGS_COLOR, 2)
                    
                    # Save image if eggs are detected
                    detection_info = {
                        "Number of eggs": len(egg_boxes),
                        "Frame": frame_idx,
                        "Egg locations": [f"({x1},{y1},{x2},{y2})" for (x1,y1,x2,y2) in egg_boxes]
                    }
                    detector.save_annotated_image(annotated_frame, "Eggs", frame_idx, detection_info)
                
                # Update tracking variables
                detector.prev_falcon_centers = current_centers.copy()
            
            frame_idx += 1
            
            # Check for keyboard interrupt
            if cv2.waitKey(1) & 0xFF == ord('q'):
                logger.info("Processing interrupted by user")
                break
        
        # Release the video capture
        cap.release()
        cv2.destroyAllWindows()
        
        return True
        
    except Exception as e:
        logger.error(f"Error processing video: {str(e)}")
        import traceback
        logger.error(traceback.format_exc())
        return False
