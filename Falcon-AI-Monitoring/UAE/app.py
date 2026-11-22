import cv2
import time
import os
import datetime
import logging
import numpy as np
from pathlib import Path
import sys

# Import modules
from modules.falcon_detector_enhanced import EnhancedFalconDetector
from modules.detection_validator import DetectionValidator
import threading

# Configure logging
logging.basicConfig(
    level=logging.INFO,
    format='%(asctime)s - %(name)s - %(levelname)s - %(message)s',
    handlers=[
        logging.FileHandler("debug.log"),
        logging.StreamHandler(sys.stdout)
    ]
)

logger = logging.getLogger(__name__)

def main():
    """
    Main function to run the video capture process
    """
    # NOTE: Logging is already configured at module level above (L16).
    # The duplicate basicConfig() call has been removed to prevent double-logging.
    # Output directory
    OUTPUT_DIR = "."
    
    # YOLO model paths from centralized settings
    try:
        from config import settings
        FALCON_MODEL_PATH = settings.FALCON_MODEL_PATH
        EGG_MODEL_PATH = settings.EGG_MODEL_PATH
        MATING_MODEL_PATH = settings.MATING_MODEL_PATH
        EATING_MODEL_PATH = settings.EATING_MODEL_PATH
    except Exception:
        FALCON_MODEL_PATH = "models/yolo26l.pt" if os.path.exists("models/yolo26l.pt") else "models/yolo26n.pt"
        EGG_MODEL_PATH = "models/best100.pt"
        MATING_MODEL_PATH = "models/couple100best.pt"
        EATING_MODEL_PATH = "models/Eatingbest100.pt"
    
    # Ask user for video file path
    print("\n===== Falcon Detection System =====")
    print("Please enter the complete path to your video file for detection:")
    print("Example: C:\\Users\\Username\\Videos\\falcon_video.mp4")
    print("Or: /home/username/videos/falcon_video.mp4")
    
    VIDEO_FILE_PATH = input("Enter video file path: ").strip()
    
    # Validate the path
    if not VIDEO_FILE_PATH or not os.path.exists(VIDEO_FILE_PATH):
        print(f"Error: The file '{VIDEO_FILE_PATH}' does not exist or no path was provided.")
        print("Please check the path and try again.")
        return
    
    print(f"\nUsing video file: {VIDEO_FILE_PATH}")
    print("Running detection model on video (images only, no output video)...")
    
    # Create output directory for detections
    output_dir = Path(OUTPUT_DIR) / "detections"
    output_dir.mkdir(exist_ok=True, parents=True)
    
    # Initialize enhanced falcon detector with all models
    detector = EnhancedFalconDetector(
        falcon_model_path=FALCON_MODEL_PATH,
        egg_model_path=EGG_MODEL_PATH,
        mating_model_path=MATING_MODEL_PATH,
        eating_model_path=EATING_MODEL_PATH,
        output_dir=OUTPUT_DIR,
        rtsp_url=None,  # No RTSP URL needed for video file
        use_category_folders=True
    )
    
    # Create detection validator instance
    validator = DetectionValidator(
        checker_model_path=FALCON_MODEL_PATH,  # Using the same model for validation
        base_dir=OUTPUT_DIR
    )
    
    # Start validation in a background thread
    print("Starting detection validation pipeline...")
    validation_thread = threading.Thread(
        target=validator.run_validation_loop,
        args=(5,),  # Check every 5 seconds
        daemon=True  # Thread will exit when main program exits
    )
    validation_thread.start()
    
    # Process the video file directly with the falcon detector (images only mode)
    try:
        # Call a modified version of process_video that doesn't create output video
        success = process_video_images_only(detector, VIDEO_FILE_PATH)
        
        if success:
            print("\nVideo processing completed successfully.")
            print(f"Detection images saved to: {output_dir}")
        else:
            print("\nVideo processing failed.")
    except Exception as e:
        print(f"Error in video processing: {e}")
        import traceback
        print(traceback.format_exc())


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
        print(f"Processing video: {video_path}")
        
        # Open the video file
        cap = cv2.VideoCapture(video_path)
        if not cap.isOpened():
            print(f"Error: Could not open video file {video_path}")
            return False
        
        # Get video properties
        frame_count = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
        fps = cap.get(cv2.CAP_PROP_FPS)
        
        print(f"Video has {frame_count} frames at {fps} fps")
        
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
                print(f"Processing frame {frame_idx}/{frame_count} ({frame_idx/frame_count*100:.1f}%)")
                
                # Process frame with falcon detection model
                falcon_results = detector.falcon_model(frame, conf=0.5, classes=detector.FALCON_CLASS_IDS)[0]
                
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
                        egg_results = detector.egg_model(frame, conf=0.5, classes=detector.EGG_MODEL_CLASS_IDS)[0]
                        egg_boxes_result = egg_results.boxes
                        
                        if egg_boxes_result is not None:
                            for box in egg_boxes_result:
                                x1, y1, x2, y2 = box.xyxy[0].cpu().numpy().astype(int)
                                egg_boxes.append((x1, y1, x2, y2))
                    else:
                        # Fallback to falcon model for egg detection if egg model is not available
                        orange_results = detector.falcon_model(frame, conf=0.5, classes=detector.EGG_ORANGE_CLASS_IDS)[0]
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
                print("Processing interrupted by user")
                break
        
        # Release the video capture
        cap.release()
        cv2.destroyAllWindows()
        
        return True
        
    except Exception as e:
        print(f"Error processing video: {str(e)}")
        import traceback
        print(traceback.format_exc())
        return False


if __name__ == "__main__":
    main()
