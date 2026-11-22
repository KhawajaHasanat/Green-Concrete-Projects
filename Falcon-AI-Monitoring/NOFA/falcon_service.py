import os
import logging
import sys
from pathlib import Path
from flask import Flask, request, jsonify, send_from_directory
from flask_cors import CORS
import threading
import json
import time

# Import modules
from modules.falcon_detector_enhanced import EnhancedFalconDetector
from modules.detection_validator import DetectionValidator
from modules.room_mapping import get_room_info_from_rtsp
from modules.video_processor import process_video_images_only

# Configure logging
logging.basicConfig(
    level=logging.INFO,
    format='%(asctime)s - %(name)s - %(levelname)s - %(message)s',
    handlers=[
        logging.FileHandler("falcon_service.log"),
        logging.StreamHandler(sys.stdout)
    ]
)

logger = logging.getLogger(__name__)

# Create Flask app
app = Flask(__name__, static_folder='static')

# Enable CORS
CORS(app)

# Global variables
OUTPUT_DIR = "."
FALCON_MODEL_PATH = "yolo26n.pt"       # Path to falcon detection model
EGG_MODEL_PATH = "best100.pt"          # Path to egg detection model
COUPLING_MODEL_PATH = "couple100best.pt"  # Path to coupling detection model
EATING_MODEL_PATH = "Eatingbest100.pt"  # Path to eating detection model

# Store active processing tasks
active_tasks = {}

def process_video_task(task_id, video_path, output_dir=None):
    """
    Process a video file with the detector in a separate thread
    
    Args:
        task_id: Unique identifier for this task
        video_path: Path to the video file
        output_dir: Optional custom output directory
    """
    try:
        logger.info(f"Starting task {task_id} for video: {video_path}")
        
        # Update task status
        active_tasks[task_id]["status"] = "processing"
        
        # Create output directory for detections
        if output_dir is None:
            output_dir = Path(OUTPUT_DIR) / "detections" / f"task_{task_id}"
        else:
            output_dir = Path(output_dir)
        
        output_dir.mkdir(exist_ok=True, parents=True)
        
        # Initialize enhanced falcon detector with all models
        detector = EnhancedFalconDetector(
            falcon_model_path=FALCON_MODEL_PATH,
            egg_model_path=EGG_MODEL_PATH,
            coupling_model_path=COUPLING_MODEL_PATH,
            eating_model_path=EATING_MODEL_PATH,
            output_dir=str(output_dir),
            rtsp_url=None,  # No RTSP URL needed for video file
            use_category_folders=True
        )
        
        # Create detection validator instance
        validator = DetectionValidator(
            checker_model_path=FALCON_MODEL_PATH,  # Using the same model for validation
            base_dir=str(output_dir)
        )
        
        # Start validation in a background thread
        validation_thread = threading.Thread(
            target=validator.run_validation_loop,
            args=(5,),  # Check every 5 seconds
            daemon=True  # Thread will exit when main thread exits
        )
        validation_thread.start()
        
        # Process the video file
        success = process_video_images_only(detector, video_path)
        
        # Update task status
        if success:
            active_tasks[task_id]["status"] = "completed"
            active_tasks[task_id]["output_dir"] = str(output_dir)
            logger.info(f"Task {task_id} completed successfully")
        else:
            active_tasks[task_id]["status"] = "failed"
            logger.error(f"Task {task_id} failed")
            
    except Exception as e:
        logger.error(f"Error in task {task_id}: {e}")
        import traceback
        logger.error(traceback.format_exc())
        active_tasks[task_id]["status"] = "failed"
        active_tasks[task_id]["error"] = str(e)

def process_rtsp_task(task_id, rtsp_url, username=None, password=None, output_dir=None):
    """
    Process an RTSP stream with the detector in a separate thread
    
    Args:
        task_id: Unique identifier for this task
        rtsp_url: RTSP URL to process
        username: Optional username for RTSP authentication
        password: Optional password for RTSP authentication
        output_dir: Optional custom output directory
    """
    try:
        logger.info(f"Starting task {task_id} for RTSP stream: {rtsp_url}")
        
        # Update task status
        active_tasks[task_id]["status"] = "processing"
        
        # Create output directory for detections
        if output_dir is None:
            output_dir = Path(OUTPUT_DIR) / "detections" / f"task_{task_id}"
        else:
            output_dir = Path(output_dir)
        
        output_dir.mkdir(exist_ok=True, parents=True)
        
        # Initialize enhanced falcon detector with all models
        detector = EnhancedFalconDetector(
            falcon_model_path=FALCON_MODEL_PATH,
            egg_model_path=EGG_MODEL_PATH,
            coupling_model_path=COUPLING_MODEL_PATH,
            eating_model_path=EATING_MODEL_PATH,
            output_dir=str(output_dir),
            rtsp_url=rtsp_url,  # Pass RTSP URL for room identification
            use_category_folders=True
        )
        
        # Create detection validator instance
        validator = DetectionValidator(
            checker_model_path=FALCON_MODEL_PATH,  # Using the same model for validation
            base_dir=str(output_dir)
        )
        
        # Start validation in a background thread
        validation_thread = threading.Thread(
            target=validator.run_validation_loop,
            args=(5,),  # Check every 5 seconds
            daemon=True  # Thread will exit when main thread exits
        )
        validation_thread.start()
        
        # Process the RTSP stream
        output_video_path = output_dir / "rtsp_stream_detection.mp4"
        
        try:
            logger.info(f"Processing RTSP stream: {rtsp_url}")
            
            # Create a clean RTSP URL without credentials for OpenCV
            base_url = rtsp_url
            if username and password:
                # If credentials are provided separately, use them
                logger.info(f"Using provided credentials: username={username}")
                success = detector.process_stream(
                    rtsp_url=base_url,
                    username=username,
                    password=password,
                    output_video_path=output_video_path
                )
            else:
                # Try to extract credentials from URL if they're embedded
                if '@' in rtsp_url:
                    # This is a simple extraction and might need to be improved
                    # for complex passwords with special characters
                    try:
                        logger.info("Extracting credentials from URL")
                        cred_part = rtsp_url.split('//')[1].split('@')[0]
                        username, password = cred_part.split(':')
                        base_url = f"rtsp://{rtsp_url.split('@')[1]}"
                        
                        logger.info(f"Extracted credentials: username={username}")
                        logger.info(f"Clean RTSP URL: {base_url}")
                        
                        success = detector.process_stream(
                            rtsp_url=base_url,
                            username=username,
                            password=password,
                            output_video_path=output_video_path
                        )
                    except Exception as e:
                        logger.error(f"Failed to extract credentials from URL: {e}")
                        logger.info("Falling back to using the full URL")
                        success = detector.process_stream(
                            rtsp_url=rtsp_url,
                            output_video_path=output_video_path
                        )
                else:
                    # No credentials in URL
                    logger.info("No credentials found in URL")
                    success = detector.process_stream(
                        rtsp_url=rtsp_url,
                        output_video_path=output_video_path
                    )
        except Exception as e:
            logger.error(f"Error processing RTSP stream: {e}")
            import traceback
            logger.error(traceback.format_exc())
            success = False
        
        # Update task status
        if success:
            active_tasks[task_id]["status"] = "completed"
            active_tasks[task_id]["output_dir"] = str(output_dir)
            logger.info(f"Task {task_id} completed successfully")
        else:
            active_tasks[task_id]["status"] = "failed"
            logger.error(f"Task {task_id} failed")
            
    except Exception as e:
        logger.error(f"Error in task {task_id}: {e}")
        import traceback
        logger.error(traceback.format_exc())
        active_tasks[task_id]["status"] = "failed"
        active_tasks[task_id]["error"] = str(e)

# Serve static files
@app.route('/')
def index():
    return send_from_directory('static', 'index.html')

# API Endpoints
@app.route('/health', methods=['GET'])
def health_check():
    """Health check endpoint"""
    return jsonify({
        "status": "ok",
        "message": "Falcon Detection Service is running",
        "version": "1.0.0"
    })

@app.route('/process/video', methods=['POST'])
def process_video():
    """Process a video file"""
    try:
        data = request.json
        
        # Validate request
        if not data or 'video_path' not in data:
            return jsonify({
                "status": "error",
                "message": "Missing required parameter: video_path"
            }), 400
        
        video_path = data['video_path']
        output_dir = data.get('output_dir')
        
        # Validate video path
        if not os.path.exists(video_path):
            return jsonify({
                "status": "error",
                "message": f"Video file not found: {video_path}"
            }), 404
        
        # Generate task ID
        task_id = f"video_{int(time.time())}"
        
        # Create task entry
        active_tasks[task_id] = {
            "type": "video",
            "video_path": video_path,
            "status": "starting",
            "start_time": time.time(),
            "output_dir": output_dir
        }
        
        # Start processing in a separate thread
        thread = threading.Thread(
            target=process_video_task,
            args=(task_id, video_path, output_dir)
        )
        thread.daemon = True
        thread.start()
        
        return jsonify({
            "status": "success",
            "message": "Video processing started",
            "task_id": task_id
        })
        
    except Exception as e:
        logger.error(f"Error processing video request: {e}")
        return jsonify({
            "status": "error",
            "message": str(e)
        }), 500

@app.route('/process/rtsp', methods=['POST'])
def process_rtsp():
    """Process an RTSP stream"""
    try:
        data = request.json
        
        # Validate request
        if not data or 'rtsp_url' not in data:
            return jsonify({
                "status": "error",
                "message": "Missing required parameter: rtsp_url"
            }), 400
        
        rtsp_url = data['rtsp_url']
        username = data.get('username')
        password = data.get('password')
        output_dir = data.get('output_dir')
        
        # Generate task ID
        task_id = f"rtsp_{int(time.time())}"
        
        # Create task entry
        active_tasks[task_id] = {
            "type": "rtsp",
            "rtsp_url": rtsp_url,
            "status": "starting",
            "start_time": time.time(),
            "output_dir": output_dir
        }
        
        # Start processing in a separate thread
        thread = threading.Thread(
            target=process_rtsp_task,
            args=(task_id, rtsp_url, username, password, output_dir)
        )
        thread.daemon = True
        thread.start()
        
        return jsonify({
            "status": "success",
            "message": "RTSP stream processing started",
            "task_id": task_id
        })
        
    except Exception as e:
        logger.error(f"Error processing RTSP request: {e}")
        return jsonify({
            "status": "error",
            "message": str(e)
        }), 500

@app.route('/tasks', methods=['GET'])
def get_tasks():
    """Get all tasks"""
    return jsonify({
        "status": "success",
        "tasks": active_tasks
    })

@app.route('/tasks/<task_id>', methods=['GET'])
def get_task(task_id):
    """Get task status"""
    if task_id in active_tasks:
        return jsonify({
            "status": "success",
            "task": active_tasks[task_id]
        })
    else:
        return jsonify({
            "status": "error",
            "message": f"Task not found: {task_id}"
        }), 404

@app.route('/stop/<task_id>', methods=['POST'])
def stop_task(task_id):
    """Stop a running task (not fully implemented)"""
    if task_id in active_tasks:
        # In a real implementation, you would need to signal the thread to stop
        # This is a placeholder
        active_tasks[task_id]["status"] = "stopping"
        return jsonify({
            "status": "success",
            "message": f"Task {task_id} is being stopped"
        })
    else:
        return jsonify({
            "status": "error",
            "message": f"Task not found: {task_id}"
        }), 404

if __name__ == '__main__':
    # Run the Flask app
    app.run(host='0.0.0.0', port=5000, debug=False)
