import os
import logging
import sys
import threading
import time
import re
import cv2
import signal
import json
from pathlib import Path
from datetime import datetime
from modules.falcon_detector import FalconDetector, EMERGENCY_STOP_EVENT
from modules.room_mapping import ROOM_MAPPING, get_room_info_from_rtsp, extract_ip_from_rtsp_url, get_cameras_for_room, ROOM_TO_CAMERAS
from modules.folder_structure_manager import initialize_folder_structure
from modules.centralized_logger import CentralizedLogger
from modules.file_report_manager import FileReportManager

# ── Project root = directory containing this script ─────────────────────────────
# FileReportManager MUST receive the project root so that:
#   summary_dir = base_dir / "summary"
# resolves to:  <project_root>/summary/room_XXX/tracker_room_XXX.txt
# NOT to:       test_output/summary/room_XXX/tracker_room_XXX.txt
_PROJECT_ROOT = str(Path(__file__).resolve().parent)


# Room name normalization function
def normalize_room_name(room_name):
    """
    Normalize room names to use a consistent format based on room number.
    Converts both 'Room_201' and 'Nest_201' to 'Room_201'
    
    Args:
        room_name (str): Original room name (e.g., 'Room_201', 'Nest_201')
        
    Returns:
        str: Normalized room name (e.g., 'Room_201')
    """
    # Extract room number using regex
    match = re.search(r'(Room|Nest)_?(\d+)', room_name)
    if match:
        room_number = match.group(2)  # Extract the number part
        return f"Room_{room_number}"  # Always use Room_ prefix
    return room_name  # Return original if no match

# Configure logging into logs/system/
import logging.handlers
_log_dir = Path(__file__).resolve().parent / "logs" / "system"
_log_dir.mkdir(parents=True, exist_ok=True)
logging.basicConfig(
    level=logging.INFO,
    format='%(asctime)s - %(name)s - %(levelname)s - %(message)s',
    handlers=[
        logging.handlers.RotatingFileHandler(
            str(_log_dir / "test_dual_models.log"),
            maxBytes=10 * 1024 * 1024,
            backupCount=5,
            encoding='utf-8'
        ),
        logging.StreamHandler(sys.stdout)
    ]
)

logger = logging.getLogger(__name__)

# Rooms where egg detection should be disabled
ROOMS_WITHOUT_EGG_DETECTION = [
    "Room_201", "Room_202", "Room_203", "Room_204", 
    "Room_205", "Room_206", "Room_207", "Room_208", 
    "Room_209", "Room_210"
]

# Rooms where all detection should be disabled
ROOMS_WITHOUT_DETECTION = [
    "Playing room", "Parking", "Clinic", "Lab room"
]

def test_video_processing():
    """
    Test the dual model integration by processing a video file
    """
    # Define paths
    output_dir = Path("test_output")
    output_dir.mkdir(exist_ok=True)
    
    # Define model paths from centralized config with fallback
    try:
        from config import settings
        falcon_model_path = settings.FALCON_MODEL_PATH
        egg_model_path = settings.EGG_MODEL_PATH
        mating_model_path = settings.MATING_MODEL_PATH
        eating_model_path = settings.EATING_MODEL_PATH
    except ImportError:
        falcon_model_path = "models/yolo26l.pt" if os.path.exists("models/yolo26l.pt") else "yolo26l.pt"
        egg_model_path = "models/best100.pt" if os.path.exists("models/best100.pt") else "best100.pt"
        mating_model_path = "models/couple100best.pt" if os.path.exists("models/couple100best.pt") else "couple100best.pt"
        eating_model_path = "models/Eatingbest100.pt" if os.path.exists("models/Eatingbest100.pt") else "Eatingbest100.pt"
    
    # Define video path - adjust this path to your test video
    video_file_path = "C:\\Users\\GCKL0294\\Videos\\Screen Recordings\\handbrake\\Egg-3.mp4"
    if not os.path.exists(video_file_path):
        # Try a different path if the default doesn't exist
        video_file_path = input("Enter the path to your test video file: ")
        if not os.path.exists(video_file_path):
            logger.error(f"Video file not found: {video_file_path}")
            return False
    
    # Create output video path
    video_name = os.path.basename(video_file_path)
    base_name = os.path.splitext(video_name)[0]
    output_video_path = output_dir / f"{base_name}_detection.mp4"
    
    logger.info(f"Testing dual model integration with:")
    logger.info(f"- Falcon model: {falcon_model_path}")
    logger.info(f"- Egg model: {egg_model_path}")
    logger.info(f"- Input video: {video_file_path}")
    logger.info(f"- Output video: {output_video_path}")
    
    # Initialize falcon detector with both models
    try:
        # For video files, we use the file path as a pseudo RTSP URL for room identification
        # This allows the detector to include file information in the detection images
        
        detector = FalconDetector(
            falcon_model_path=falcon_model_path,
            egg_model_path=egg_model_path,
            mating_model_path=mating_model_path,
            eating_model_path=eating_model_path,
            output_dir=str(output_dir),
            rtsp_url=video_file_path,  # Pass video path for room info fallback
            use_category_folders=True  # Save to category folders
        )
        
        # Process the video
        success = detector.process_video(
            video_file_path=video_file_path,
            output_video_path=str(output_video_path)
        )
        
        if success:
            logger.info("Video processing completed successfully!")
            logger.info(f"Output video saved to: {output_video_path}")
            logger.info("Detection images saved in subdirectories under test_output/")
            return True
        else:
            logger.error("Video processing failed")
            return False
    
    except Exception as e:
        logger.error(f"Error in video processing: {e}")
        import traceback
        logger.error(traceback.format_exc())
        return False

def test_rtsp_stream():
    """
    Test the dual model integration by processing an RTSP stream
    Provides options for manual camera selection or auto-start all cameras
    """
    # Define paths
    output_dir = Path("test_output")
    output_dir.mkdir(exist_ok=True)
    
    # Define model paths from centralized config with fallback
    try:
        from config import settings
        falcon_model_path = settings.FALCON_MODEL_PATH
        egg_model_path = settings.EGG_MODEL_PATH
        mating_model_path = settings.MATING_MODEL_PATH
        eating_model_path = settings.EATING_MODEL_PATH
    except ImportError:
        falcon_model_path = "models/yolo26l.pt" if os.path.exists("models/yolo26l.pt") else "yolo26l.pt"
        egg_model_path = "models/best100.pt" if os.path.exists("models/best100.pt") else "best100.pt"
        mating_model_path = "models/couple100best.pt" if os.path.exists("models/couple100best.pt") else "couple100best.pt"
        eating_model_path = "models/Eatingbest100.pt" if os.path.exists("models/Eatingbest100.pt") else "Eatingbest100.pt"
    
    # Ask user for RTSP stream processing mode
    print("\nRTSP Stream Processing Options:")
    print("1. Select a Complete Room")
    print("2. Select a specific camera (Single Cam)")
    print("3. Auto-start all cameras (with user confirmation)")
    print("4. Auto-start all cameras (fully automated, no user interaction)")
    print("5. Run simpleRooms201-205 (first 5 rooms)")
    print("6. Live Tracking View (YOLO + BoT-SORT)")
    
    mode_choice = input("Enter your choice (1, 2, 3, 4, 5, or 6): ")
    
    if mode_choice == "1":
        # Room-based camera selection
        return test_rtsp_room(output_dir, falcon_model_path, egg_model_path, mating_model_path, eating_model_path)
    elif mode_choice == "2":
        # Manual camera selection
        return test_rtsp_single_camera(output_dir, falcon_model_path, egg_model_path, mating_model_path, eating_model_path)
    elif mode_choice == "3":
        # Auto-start all cameras with user confirmation
        return test_rtsp_all_cameras(output_dir, falcon_model_path, egg_model_path, mating_model_path, eating_model_path)
    elif mode_choice == "4":
        # Auto-start all cameras fully automated
        return test_rtsp_all_cameras_automated(output_dir, falcon_model_path, egg_model_path, mating_model_path, eating_model_path)
    elif mode_choice == "5":
        # Run simpleRooms201-205 for rooms 201-205
        return test_simple_rooms_201_205(output_dir, falcon_model_path, egg_model_path, mating_model_path, eating_model_path)
    elif mode_choice == "6":
        # Live Tracking View Complete Room
        return test_rtsp_live_tracking_view(falcon_model_path, egg_model_path)
    else:
        logger.error("Invalid choice. Please select 1, 2, 3, 4, 5, or 6.")
        return False

class LiveCameraThread(threading.Thread):
    """Simple threaded camera reader for live view testing mode"""
    def __init__(self, src, name="Camera"):
        super().__init__(daemon=True)
        self.src = src
        self.name = name
        self.frame = None
        self.lock = threading.Lock()
        self.running = True

    def run(self):
        cap = cv2.VideoCapture(self.src, cv2.CAP_FFMPEG)
        cap.set(cv2.CAP_PROP_BUFFERSIZE, 1)
        cap.set(cv2.CAP_PROP_OPEN_TIMEOUT_MSEC, 5000)
        cap.set(cv2.CAP_PROP_READ_TIMEOUT_MSEC, 5000)
        
        while self.running:
            if not cap.isOpened():
                time.sleep(1.0)
                cap = cv2.VideoCapture(self.src, cv2.CAP_FFMPEG)
                cap.set(cv2.CAP_PROP_BUFFERSIZE, 1)
                continue
                
            ret, frame = cap.read()
            if not ret:
                time.sleep(0.05)
                continue
                
            with self.lock:
                self.frame = frame
                
        cap.release()

    def read(self):
        with self.lock:
            return None if self.frame is None else self.frame.copy()
            
    def stop(self):
        self.running = False

def test_rtsp_live_tracking_view(falcon_model_path, egg_model_path):
    """
    Live Tracking View (YOLO + BoT-SORT) for complete room testing.
    Reuses tracking logic from bird_tracker.py directly.
    """
    import sys
    import os
    from collections import defaultdict
    from ultralytics import YOLO
    
    # bird_tracker.py is now included in the same directory
    # so we can import it directly without modifying sys.path
        
    try:
        from bird_tracker import (
            process_frame, new_state, falcon_distance, 
            draw_status_panel, draw_controls, overlay_logo
        )
    except ImportError as e:
        logger.error(f"Could not import bird_tracker logic: {e}")
        return False

    print("\nAvailable Rooms:")
    unique_rooms = sorted(set(room_name for _, room_name in ROOM_MAPPING.values()))
    
    for i, room_name in enumerate(unique_rooms, 1):
        cameras = get_cameras_for_room(room_name)
        print(f"{i}. {room_name} ({len(cameras)} cameras)")
        
    selection = input("\nEnter room number to run live tracking (or 'q' to quit): ")
    if selection.lower() == 'q':
        return True
        
    selected_room = None
    try:
        index = int(selection) - 1
        if 0 <= index < len(unique_rooms):
            selected_room = unique_rooms[index]
    except ValueError:
        if selection.isdigit():
            room_with_prefix = f"Room_{selection}"
            if room_with_prefix in unique_rooms:
                selected_room = room_with_prefix
        else:
            for room in unique_rooms:
                if selection.lower() in room.lower():
                    selected_room = room
                    break
                    
    if not selected_room:
        logger.error(f"Room '{selection}' not found.")
        return False
        
    cameras = get_cameras_for_room(selected_room)
    if not cameras:
        logger.error(f"No cameras found for room {selected_room}")
        return False
        
    print(f"\nLoading tracking models...")
    from modules.gpu_utils import prefer_onnx_model_path, optimize_model_for_gpu
    loaded_models = [optimize_model_for_gpu(YOLO(prefer_onnx_model_path(falcon_model_path)))]
    if egg_model_path:
        loaded_models.append(optimize_model_for_gpu(YOLO(prefer_onnx_model_path(egg_model_path))))
        
    print(f"\nStarting Live Tracking View for {selected_room} ({len(cameras)} cameras). Press 'q' to exit.")
    
    # Start threads for all cameras
    threads = []
    window_names = []
    
    # Compute window positions to avoid overlap
    WIN_W, WIN_H = 800, 450
    x_offset, y_offset = 0, 30
    
    # State tracking initialized per camera
    id_maps = {}
    falcon_states = {}
    trails = {}
    
    for device_id, ip in cameras:
        rtsp_url = f"rtsp://admin:admin1234@{ip}/Streaming/Channels/1"
        cam_name = f"{selected_room}_{device_id}"
        
        # Initialize isolated tracking state for this camera
        id_maps[cam_name] = {}
        falcon_states[cam_name] = defaultdict(new_state)
        trails[cam_name] = defaultdict(list)
        
        thread = LiveCameraThread(rtsp_url, name=cam_name)
        threads.append(thread)
        window_names.append(cam_name)
        thread.start()
        
        cv2.namedWindow(cam_name, cv2.WINDOW_NORMAL)
        cv2.resizeWindow(cam_name, WIN_W, WIN_H)
        cv2.moveWindow(cam_name, x_offset, y_offset)
        
        x_offset += WIN_W + 10
        if x_offset > (WIN_W + 10) * 3:
            x_offset = 0
            y_offset += WIN_H + 50
            
    # Display Toggles (from bird_tracker.py logic)
    show_trails = True
    show_boxes = True
    show_info = True
    paused = False
    
    try:
        while True:
            # Key controls handling
            key = cv2.waitKey(1) & 0xFF
            if key in (ord('q'), ord('Q'), 27):
                print("\nExiting Live Tracking View...")
                break
            if key == ord(' '):
                paused = not paused
            if key in (ord('t'), ord('T')):
                show_trails = not show_trails
            if key in (ord('b'), ord('B')):
                show_boxes = not show_boxes
            if key in (ord('i'), ord('I')):
                show_info = not show_info
                
            for thread, win_name in zip(threads, window_names):
                if paused:
                    continue
                    
                raw_frame = thread.read()
                if raw_frame is not None:
                    # Run FULL tracking pipeline reusing bird_tracker.py logic exactly
                    frame_disp, bird_count, centroids = process_frame(
                        raw_frame, loaded_models,
                        id_maps[win_name],
                        falcon_states[win_name],
                        trails[win_name],
                        show_trails, show_boxes, show_info
                    )
                    
                    dist = falcon_distance(centroids)
                    draw_status_panel(frame_disp, dict(falcon_states[win_name]), dist)
                    overlay_logo(frame_disp)
                    draw_controls(frame_disp)
                    
                    text = f"LIVE TRACKING TEST: {win_name}"
                    font = cv2.FONT_HERSHEY_SIMPLEX
                    scale = 0.8
                    thick = 2
                    (tw, th), _ = cv2.getTextSize(text, font, scale, thick)
                    x_pos = (WIN_W - tw) // 2
                    
                    cv2.putText(frame_disp, text, (x_pos, 30), 
                                font, scale, (0, 0, 255), thick)
                    
                    cv2.imshow(win_name, cv2.resize(frame_disp, (WIN_W, WIN_H)))
                    
            time.sleep(0.01)  # Prevent CPU spinning
    finally:
        for thread in threads:
            thread.stop()
        for thread in threads:
            thread.join(timeout=1.0)
        cv2.destroyAllWindows()
        
    return True

def start_room_monitoring(room_identifier, output_dir=None, falcon_model_path=None, egg_model_path=None, mating_model_path=None, eating_model_path=None):
    """
    Programmatic entry point to start monitoring all cameras for a single room.
    Does NOT require any input() prompts.
    
    Args:
        room_identifier: int (201) or str ("Room_201")
        output_dir: Path or str, defaults to Path("test_output")
        falcon_model_path: path to falcon model (defaults to settings.FALCON_MODEL_PATH)
        egg_model_path: path to egg model (defaults to settings.EGG_MODEL_PATH)
        mating_model_path: path to mating model (defaults to settings.MATING_MODEL_PATH)
        eating_model_path: path to eating model (defaults to settings.EATING_MODEL_PATH)
        
    Returns:
        list of tuples: [(device_id, thread), ...]
    """
    if output_dir is None:
        output_dir = Path("test_output")
    elif isinstance(output_dir, str):
        output_dir = Path(output_dir)
    output_dir.mkdir(exist_ok=True)

    # Resolve models if not provided
    try:
        from config import settings
        if falcon_model_path is None: falcon_model_path = settings.FALCON_MODEL_PATH
        if egg_model_path is None: egg_model_path = settings.EGG_MODEL_PATH
        if mating_model_path is None: mating_model_path = settings.MATING_MODEL_PATH
        if eating_model_path is None: eating_model_path = settings.EATING_MODEL_PATH
    except ImportError:
        if falcon_model_path is None: falcon_model_path = "models/yolo26l.pt" if os.path.exists("models/yolo26l.pt") else "yolo26l.pt"
        if egg_model_path is None: egg_model_path = "models/best100.pt" if os.path.exists("models/best100.pt") else "best100.pt"
        if mating_model_path is None: mating_model_path = "models/couple100best.pt" if os.path.exists("models/couple100best.pt") else "couple100best.pt"
        if eating_model_path is None: eating_model_path = "models/Eatingbest100.pt" if os.path.exists("models/Eatingbest100.pt") else "Eatingbest100.pt"

    # Normalize room name
    s_room = str(room_identifier)
    selected_room = f"Room_{s_room}" if s_room.isdigit() else s_room
    
    cameras = get_cameras_for_room(selected_room)
    if not cameras:
        logger.error(f"No cameras found for room {selected_room}")
        return []

    logger.info(f"Starting programmatic monitoring for {selected_room} with {len(cameras)} cameras")
    
    room_output_dir = output_dir / selected_room
    room_output_dir.mkdir(exist_ok=True)

    # Initialize FileReportManager
    room_num = selected_room.split('_')[-1] if '_' in selected_room else selected_room
    frm = FileReportManager(base_dir=_PROJECT_ROOT, room_ids=[room_num])
    frm.initialize_directories()

    # Determine continuous recording flag from settings
    try:
        from config import settings
        continuous_rec = getattr(settings, 'CONTINUOUS_RECORDING', False) and getattr(settings, 'VIDEO_RECORDING_ENABLED', True)
    except Exception:
        continuous_rec = False

    camera_threads = []
    for device_id, ip in cameras:
        rtsp_url = f"rtsp://admin:admin1234@{ip}/Streaming/Channels/1"
        device_dir_name = f"{selected_room}_{device_id}"
        device_output_dir = room_output_dir / device_dir_name
        
        thread = threading.Thread(
            target=process_camera_stream,
            args=(rtsp_url, device_id, str(device_output_dir), falcon_model_path,
                  egg_model_path, mating_model_path, eating_model_path),
            kwargs={'file_report_manager': frm, 'enable_recording': continuous_rec},
            name=f"Camera-{device_id}",
            daemon=True
        )
        thread.start()
        camera_threads.append((device_id, thread))
        logger.info(f"Started monitoring thread for {device_id} in {selected_room}")
        
    return camera_threads

def test_rtsp_room(output_dir, falcon_model_path, egg_model_path, mating_model_path, eating_model_path):
    """
    Test RTSP streams for all cameras in a selected room
    """
    # Start the validation pipeline
    start_validation_pipeline(output_dir)
    
    # Display available rooms
    print("\nAvailable Rooms:")
    unique_rooms = sorted(set(room_name for _, room_name in ROOM_MAPPING.values()))
    
    for i, room_name in enumerate(unique_rooms, 1):
        cameras = get_cameras_for_room(room_name)
        print(f"{i}. {room_name} ({len(cameras)} cameras)")
    
    while True:  # Loop to allow selecting multiple rooms
        # Get user selection
        selection = input("\nEnter room number or name (or 'q' to quit): ")
        
        # Check if user wants to quit
        if selection.lower() == 'q':
            print("Exiting room selection.")
            return True
        
        # Find the selected room
        selected_room = None
        
        # Try to match by number in the displayed list
        try:
            index = int(selection) - 1
            if 0 <= index < len(unique_rooms):
                selected_room = unique_rooms[index]
        except ValueError:
            # Try to match by name or number
            if selection.isdigit():
                # If user entered just a number like "201", convert to "Room_201"
                room_with_prefix = f"Room_{selection}"
                if room_with_prefix in unique_rooms:
                    selected_room = room_with_prefix
            else:
                # Try to find a partial match
                for room in unique_rooms:
                    if selection.lower() in room.lower():
                        selected_room = room
                        break
        
        if not selected_room:
            logger.error(f"Room '{selection}' not found.")
            continue
        
        # Get cameras for the selected room
        cameras = get_cameras_for_room(selected_room)
        
        if not cameras:
            logger.error(f"No cameras found for room {selected_room}")
            continue
        
        logger.info(f"Selected room: {selected_room} with {len(cameras)} cameras")
        
        # Create room-specific output directory directly under output_dir
        # NOT inside All Cameras folder - separate structure for option 1
        room_output_dir = output_dir / selected_room
        room_output_dir.mkdir(exist_ok=True)
        
        # Check if this room should have all detection disabled
        if any(room_type in selected_room for room_type in ROOMS_WITHOUT_DETECTION):
            logger.info(f"All detection will be disabled for {selected_room}")
            print(f"\nSkipping monitoring for {selected_room} as detection is disabled for this room.")
            continue
        
        # NOTE: Do NOT filter egg_model_path here at the room level.
        # selected_room is always "Room_XXX" (never "Nest_XXX") so the old guard
        # always resolved to disable_egg_detection=True, passing None for all threads.
        # process_camera_stream() uses ROOM_MAPPING to detect nest cameras individually
        # and correctly enables/disables egg detection per camera.
        logger.info(f"Egg detection decisions delegated per-camera to process_camera_stream for {selected_room}")
        
        # Initialize FileReportManager for summary logging
        # IMPORTANT: base_dir must be the PROJECT ROOT (not output_dir) so that
        # summary/ resolves to <project_root>/summary/ where the txt files live.
        room_num = selected_room.split('_')[-1] if '_' in selected_room else selected_room
        frm = FileReportManager(base_dir=_PROJECT_ROOT, room_ids=[room_num])
        frm.initialize_directories()
        print(f"[DEBUG] FileReportManager base_dir='{_PROJECT_ROOT}' | "
              f"summary_dir='{frm.summary_dir}' | room={room_num}")
        logger.info(f"FileReportManager initialized for room {room_num}")
        
        # Start monitoring threads for all cameras in the room
        camera_threads = []
        for device_id, ip in cameras:
            # Create RTSP URL
            rtsp_url = f"rtsp://admin:admin1234@{ip}/Streaming/Channels/1"
            
            # Create device-specific output directory using proper room-device naming
            # Use Room_201_D29 (NOT just D29)
            device_dir_name = f"{selected_room}_{device_id}"
            device_output_dir = room_output_dir / device_dir_name
            # NOTE: Do NOT create - folders should already exist from initialize_folder_structure.py
            
            # Create a thread for this camera.
            # Always pass the real egg_model_path — process_camera_stream decides per-camera
            # whether to use it based on whether the camera is a Nest_ camera.
            thread = threading.Thread(
                target=process_camera_stream,
                args=(rtsp_url, device_id, str(device_output_dir), falcon_model_path,
                      egg_model_path,
                      mating_model_path, eating_model_path),
                kwargs={'file_report_manager': frm},
                name=f"Camera-{device_id}",
                daemon=True
            )
            
            thread.start()
            camera_threads.append((device_id, thread))
            logger.info(f"Started monitoring for {device_id} in {selected_room}")
        
        print(f"\nMonitoring {len(cameras)} cameras in {selected_room}...")
        print("Press Ctrl+C to stop monitoring this room and select another one.")
        
        try:
            # Keep the main thread alive until user interrupts
            while all(thread.is_alive() for _, thread in camera_threads):
                time.sleep(1)
                
            # Check if any threads died and log it
            for device_id, thread in camera_threads:
                if not thread.is_alive():
                    logger.warning(f"Thread for camera {device_id} died unexpectedly.")
            
        except KeyboardInterrupt:
            logger.info(f"Monitoring for {selected_room} stopped by user.")
            print(f"\nMonitoring for {selected_room} stopped.")
        
        # Ask if user wants to monitor another room
        another = input("\nDo you want to monitor another room? (y/n): ")
        if another.lower() != 'y':
            return True

def test_rtsp_single_camera(output_dir, falcon_model_path, egg_model_path, mating_model_path, eating_model_path):
    """
    Test a single RTSP camera selected by room name
    """
    # Start the validation pipeline
    start_validation_pipeline(output_dir)
    while True:  # Loop to allow selecting multiple cameras
        # Display available rooms
        print("\nAvailable Rooms:")
        room_list = []
        for i, (ip, (device_id, room_name)) in enumerate(ROOM_MAPPING.items(), 1):
            print(f"{i}. {room_name} (Device ID: {device_id}, IP: {ip})")
            room_list.append((ip, device_id, room_name))
        
        # Get user selection
        selection = input("\nEnter room number or name (or 'q' to quit): ")
        
        # Check if user wants to quit
        if selection.lower() == 'q':
            print("Exiting manual camera selection.")
            return True
        
        # Find the selected room
        selected_ip = None
        selected_device = None
        selected_room = None
        
        # Try to match by number
        try:
            index = int(selection) - 1
            if 0 <= index < len(room_list):
                selected_ip, selected_device, selected_room = room_list[index]
        except ValueError:
            # Try to match by name
            for ip, (device_id, room_name) in ROOM_MAPPING.items():
                if selection.lower() in room_name.lower():
                    selected_ip = ip
                    selected_device = device_id
                    selected_room = room_name
                    break
        
        if not selected_ip:
            logger.error(f"Room '{selection}' not found in the room mapping.")
            continue  # Let the user try again instead of returning False
        
        # Create RTSP URL for the selected camera
        rtsp_url = f"rtsp://admin:admin1234@{selected_ip}/Streaming/Channels/1"
        
        # Normalize room name to ensure consistent folder structure
        selected_room = normalize_room_name(selected_room)
        
        # Create room-specific output directory directly under output_dir
        # NOT inside All Cameras folder - separate structure for option 2
        room_output_dir = output_dir / selected_room
        room_output_dir.mkdir(exist_ok=True)
        
        # Create device directory inside room directory using proper room-device naming
        # Use Room_201_D29 (NOT just D29)
        device_dir_name = f"{selected_room}_{selected_device}"
        device_output_dir = room_output_dir / device_dir_name
        # NOTE: Do NOT create - folders should already exist from initialize_folder_structure.py
        
        # Continuous stream clips go to the unified All Room Detection Videos hub
        room_num_str = "000"
        for part in selected_room.replace('_', ' ').split():
            if part.isdigit():
                room_num_str = part
                break
        try:
            from config import settings as _cfg
            _continuous_rec = getattr(_cfg, 'CONTINUOUS_RECORDING', False) and getattr(_cfg, 'VIDEO_RECORDING_ENABLED', True)
            videos_dir = Path(_cfg.ALL_ROOM_VIDEOS_FOLDER) / "Stream"
        except Exception:
            _continuous_rec = True
            videos_dir = Path("test_output") / "All Room Detection Videos" / "Stream"
        output_video_path = None
        if _continuous_rec:
            videos_dir.mkdir(parents=True, exist_ok=True)
            output_video_path = videos_dir / f"{room_num_str}-{selected_device}-{datetime.now().strftime('%Y%m%d%H%M%S')}-Stream.mp4"
        
        logger.info(f"Testing dual model integration with RTSP stream:")
        logger.info(f"- Falcon model: {falcon_model_path}")
        logger.info(f"- Egg model: {egg_model_path}")
        logger.info(f"- Selected Room: {selected_room} (Device ID: {selected_device})")
        logger.info(f"- RTSP URL: {rtsp_url}")
        logger.info(f"- Output directory: {room_output_dir}")
        logger.info(f"- Output video: {output_video_path}")
        
        # Check if this room should have egg detection disabled
        # Enable egg detection for nest cameras (override disable list)
        disable_egg_detection = (selected_room in ROOMS_WITHOUT_EGG_DETECTION) and not selected_room.startswith("Nest_")
        # Check if this room should have all detection disabled
        disable_all_detection = (selected_room in ROOMS_WITHOUT_DETECTION)
        
        if disable_all_detection:
            logger.info(f"All detection will be disabled for {selected_room} (Device ID: {selected_device})")
            print(f"\nSkipping monitoring for {selected_room} as detection is disabled for this room.")
            continue  # Skip this room and let user select another
        elif disable_egg_detection:
            logger.info(f"Egg detection will be disabled for {selected_room} (Device ID: {selected_device})")
        
        # Initialize FileReportManager for summary logging
        # IMPORTANT: base_dir must be the PROJECT ROOT (not output_dir).
        room_num = selected_room.split('_')[-1] if '_' in selected_room else selected_room
        frm = FileReportManager(base_dir=_PROJECT_ROOT, room_ids=[room_num])
        frm.initialize_directories()
        print(f"[DEBUG] FileReportManager base_dir='{_PROJECT_ROOT}' | "
              f"summary_dir='{frm.summary_dir}' | room={room_num}")
        
        # Initialize falcon detector with both models
        try:
            # Pass the full RTSP URL to the detector for room identification
            detector = FalconDetector(
                falcon_model_path=falcon_model_path,
                egg_model_path=None if disable_egg_detection else egg_model_path,  # Don't pass egg model for specified rooms
                mating_model_path=mating_model_path,
                eating_model_path=eating_model_path,
                output_dir=str(device_output_dir),
                rtsp_url=rtsp_url,  # Pass full RTSP URL for room identification
                use_category_folders=True,  # Save to category folders
                file_report_manager=frm
            )
            
            # Extract username and password from RTSP URL
            username = "admin"
            password = "admin1234"
            
            logger.info(f"Using credentials: username={username}, password={password}")
            
            # Create a clean RTSP URL without credentials for OpenCV
            base_url = f"rtsp://{selected_ip}/Streaming/Channels/1"
            
            print(f"\nStarting monitoring for {selected_room} (Device ID: {selected_device})...")
            print("Press Ctrl+C to stop this camera and select another one.")
            
            try:
                # Process the RTSP stream
                success = detector.process_stream(
                    rtsp_url=base_url,
                    username=username,
                    password=password,
                    output_video_path=str(output_video_path) if output_video_path else None
                )
                
                if success:
                    logger.info("RTSP stream processing completed successfully!")
                    logger.info(f"Output video saved to: {output_video_path}")
                    logger.info(f"Detection images saved in subdirectories under {room_output_dir}/")
                else:
                    logger.error("RTSP stream processing failed")
                
            except KeyboardInterrupt:
                logger.info(f"Monitoring for {selected_room} stopped by user.")
                print(f"\nMonitoring for {selected_room} stopped.")
                
            except Exception as e:
                logger.error(f"Error in RTSP stream processing: {e}")
                import traceback
                logger.error(traceback.format_exc())
            
            # Ask if user wants to monitor another camera
            another = input("\nDo you want to monitor another camera? (y/n): ")
            if another.lower() != 'y':
                return True
                
        except Exception as e:
            logger.error(f"Error setting up camera for {selected_room}: {e}")
            import traceback
            logger.error(traceback.format_exc())
            
            # Ask if user wants to try another camera
            another = input("\nDo you want to try another camera? (y/n): ")
            if another.lower() != 'y':
                return False

# Validator removed

def start_validation_pipeline(output_dir):
    """
    Dummy function that replaces the validation pipeline
    """
    logger.info("Validation pipeline disabled - detections will not be validated")
    # No validation is performed
    
def process_camera_stream(rtsp_url, camera_id, output_dir, falcon_model_path, egg_model_path, mating_model_path, eating_model_path, enable_recording=False, connection_timeout=15, file_report_manager=None):
    """
    Process a single camera stream in a separate thread
    """
    thread_name = f"Camera-{camera_id}"
    
    try:
        # Extract username and password from RTSP URL
        username = "admin"
        password = "admin1234"
        
        # Extract IP and get room information
        ip = extract_ip_from_rtsp_url(rtsp_url)
        device_id, room_name = ROOM_MAPPING.get(ip, (f"Unknown-{camera_id}", f"Unknown Location {camera_id}"))
        
        # Initialize camera logger for this specific camera
        # This will create or use an existing log file for this camera
        from modules.camera_logger import CameraLogger
        camera_logger = CameraLogger(device_id)
        
        # Preserve original room name BEFORE normalization — needed for egg-detection check
        # normalize_room_name() converts 'Nest_202' -> 'Room_202', which would cause the
        # egg-detection disable list to incorrectly block egg detection on nest cameras.
        original_room_name = room_name
        is_nest_camera = original_room_name.startswith("Nest_")
        
        # Normalize room name for folder paths only
        room_name = normalize_room_name(room_name)
        logger.info(f"Normalized room name: {room_name} (original: {original_room_name}) for camera {device_id}")
        
        # Check if this room should have all detection disabled (use normalized name)
        if room_name in ROOMS_WITHOUT_DETECTION:
            logger.info(f"All detection disabled for {room_name} (Device ID: {device_id}). Skipping this camera.")
            return  # Exit the thread without starting detection
        
        # The output_dir is already passed as: test_output/Room_XXX/Room_XXX_DeviceID
        # (constructed by the caller - test_rtsp_stream, test_rtsp_all_cameras_automated, etc.)
        # So we use it directly - DO NOT append device_id again!
        # DO NOT CREATE - folders are already created by initialize_folder_structure.py
        
        # Use the output_dir directly (it's already the camera directory)
        camera_output_dir = output_dir
        # NOTE: Do NOT call os.makedirs() - folders should already exist
        
        # Log the directory structure
        logger.info(f"Using directory structure: {camera_output_dir}")
        
        # Check if this room should have egg detection disabled.
        # CRITICAL: use original_room_name / is_nest_camera — NOT the normalized name.
        # normalize_room_name() converts 'Nest_204' -> 'Room_204', which is in
        # ROOMS_WITHOUT_EGG_DETECTION, causing egg detection to be wrongly disabled.
        disable_egg_detection = (room_name in ROOMS_WITHOUT_EGG_DETECTION) and not is_nest_camera
        if disable_egg_detection:
            logger.info(f"Egg detection will be disabled for {room_name} (Device ID: {device_id})")
        elif is_nest_camera:
            logger.info(f"Egg detection ENABLED for nest camera: {original_room_name} -> {room_name} (Device ID: {device_id})")
            
        # Initialize falcon detector for this camera
        detector = FalconDetector(
            falcon_model_path=falcon_model_path,
            egg_model_path=None if disable_egg_detection else egg_model_path,  # Don't pass egg model for specified rooms
            mating_model_path=mating_model_path,
            eating_model_path=eating_model_path,
            output_dir=camera_output_dir,
            rtsp_url=rtsp_url,
            use_category_folders=True,  # Save to category folders
            file_report_manager=file_report_manager
        )
        
        # Update detection settings as per requirements
        detector.DETECT_FALCON_STANDALONE = False  # Turn OFF standalone falcon detection
        detector.DETECT_FALCON_MOVING = False     # Keep moving falcon detection ON (with increased threshold)
        detector.DETECT_FALCONS_TOGETHER = True    # Keep together detection ON
        detector.DETECT_EGGS = False               # Turn OFF egg detection
        detector.DETECT_MATING = True              # Keep mating detection ON
        detector.DETECT_EATING = True              # Keep eating detection ON
         
        # Print confirmation message for user
        print(f"Camera {camera_id} in {room_name}: Detection settings updated")
        print(f"Falcon standalone detection is OFF")
        print(f"Falcon moving detection is ON with increased threshold (maximum exertion)")
        print(f"Note: Falcon moving will NOT go to ALL Detections folder")
        logger.info(f"Camera {camera_id} detection settings: Standalone=OFF, Moving=ON (max exertion), Together=ON, Eggs=OFF, Mating=ON, Eating=ON")
        
        # Log camera information
        logger.info(f"Started monitoring camera {camera_id}: {device_id} in {room_name}")
        logger.info(f"Saving detections to: {camera_output_dir}")
        
        # Create a clean RTSP URL without credentials for OpenCV
        base_url = f"rtsp://{ip}/Streaming/Channels/1"
        
        # Track connection state - don't log initial connection here as it's already logged elsewhere
        was_connected = True
        
        # Process the stream until the global running flag is False or emergency stop is set
        while running and not EMERGENCY_STOP_EVENT.is_set():
            try:
                # Process stream
                if enable_recording:
                    # Continuous stream clips go to the unified All Room Detection Videos hub
                    try:
                        from config import settings as _cfg
                        videos_dir = str(Path(_cfg.ALL_ROOM_VIDEOS_FOLDER) / "Stream")
                    except Exception:
                        videos_dir = os.path.join("test_output", "All Room Detection Videos", "Stream")
                    os.makedirs(videos_dir, exist_ok=True)

                    # Extract room number to match image naming pattern
                    # {room_number}-{device_id}-{YYYYMMDDHHMMSS}-Stream.mp4
                    room_num_str = "000"
                    for part in room_name.replace('_', ' ').split():
                        if part.isdigit():
                            room_num_str = part
                            break

                    output_video_path = os.path.join(
                        videos_dir,
                        f"{room_num_str}-{device_id}-{datetime.now().strftime('%Y%m%d%H%M%S')}-Stream.mp4"
                    )
                else:
                    output_video_path = None
                
                # Process the stream with a timeout
                connection_success = False
                connection_start_time = time.time()
                
                try:
                    # Try to connect with a timeout
                    logger.info(f"Attempting to connect to camera {device_id} at {base_url}...")
                    
                    # If camera was disconnected before, log reconnection
                    if not was_connected:
                        camera_logger.log_reconnected()
                        logger.info(f"Camera {device_id} reconnected")
                        was_connected = True
                    
                    detector.process_stream(
                        rtsp_url=base_url,
                        username=username,
                        password=password,
                        output_video_path=output_video_path
                    )
                    connection_success = True
                except Exception as e:
                    logger.error(f"Failed to connect to camera {device_id}: {str(e)}")
                    connection_success = False
                    
                    # If camera was connected before, log disconnection
                    if was_connected:
                        camera_logger.log_disconnected()
                        logger.info(f"Camera {device_id} disconnected")
                        was_connected = False
                
                # If process_stream returns, it means the stream ended or had an error
                # Responsive wait before reconnecting
                if running and not EMERGENCY_STOP_EVENT.is_set():
                    logger.info(f"Camera {camera_id} stream ended or had an error. Reconnecting...")
                    for _ in range(50):
                        if not running or EMERGENCY_STOP_EVENT.is_set():
                            break
                        time.sleep(0.1)
            except Exception as e:
                logger.error(f"Error processing camera {camera_id}: {e}")
                if running and not EMERGENCY_STOP_EVENT.is_set():
                    for _ in range(50):
                        if not running or EMERGENCY_STOP_EVENT.is_set():
                            break
                        time.sleep(0.1)
    
    except Exception as e:
        logger.error(f"Fatal error in camera {camera_id} thread: {e}")
    
    finally:
        # Log thread exit but don't log disconnection here as it will be logged by the signal handler
        logger.info(f"Camera {camera_id} thread exiting")

def test_rtsp_all_cameras(output_dir, falcon_model_path, egg_model_path, mating_model_path, eating_model_path):
    """
    Test all RTSP cameras with options for parallel/sequential processing and video recording
    """
    # For rooms 201-210, we'll always use sequential mode and disable recording
    parallel_processing = False  # Always use sequential mode
    enable_recording = False     # Always disable recording
    
    logger.info(f"Camera processing mode: Sequential (fixed)")
    logger.info(f"Video recording: Disabled (fixed)")
    
    # Create 'All Cameras' as the main folder
    all_cameras_dir = os.path.join(output_dir, "All Cameras")
    os.makedirs(all_cameras_dir, exist_ok=True)
    logger.info(f"Created main 'All Cameras' directory: {all_cameras_dir}")
    
    # Use this as the base directory for all camera operations
    output_dir = all_cameras_dir
    
    # Start the validation pipeline
    start_validation_pipeline(output_dir)
    global running
    running = True
     
    # Generate RTSP URLs from the ROOM_MAPPING dictionary, focusing on rooms 201-210
    camera_urls = []
    
    # Focus specifically on rooms 201-210
    target_rooms = [f"Room_{i}" for i in range(201, 211)]
    
    print("\nFocusing on target rooms: 201-210")
    
    # First, collect all cameras from ROOM_TO_CAMERAS to ensure we get both cameras per room
    for room_name in target_rooms:
        cameras = get_cameras_for_room(room_name)
        for device_id, ip in cameras:
            rtsp_url = f"rtsp://admin:admin1234@{ip}/Streaming/Channels/1"
            # Get original room name from ROOM_MAPPING and normalize it
            _, original_room_name = ROOM_MAPPING.get(ip, (device_id, room_name))
            normalized_room_name = normalize_room_name(original_room_name)
            camera_urls.append((rtsp_url, device_id, normalized_room_name))
            print(f"Added camera {device_id} in {normalized_room_name} (original: {original_room_name})")
    
    # Remove any duplicate camera entries that might have been created
    unique_cameras = {}
    for rtsp_url, device_id, room_name in camera_urls:
        unique_cameras[(device_id, room_name)] = (rtsp_url, device_id, room_name)
    
    camera_urls = list(unique_cameras.values())
    
    # Sort by room number first, then by device ID
    def sort_key(item):
        # Extract room number from room name
        room_name = item[2]
        digits = "".join(filter(str.isdigit, room_name))
        room_num = int(digits) if digits else 999
        return (room_num, item[1])  # Sort by room number, then device ID
    
    camera_urls.sort(key=sort_key)
    
    # Initialize camera status tracking
    camera_status = {}
    for rtsp_url, device_id, room_name in camera_urls:
        camera_status[device_id] = {
            "status": "Not Started",
            "rtsp_url": rtsp_url,
            "room_name": room_name,
            "start_time": None,
            "error": None
        }
    
    logger.info(f"Preparing to monitor {len(camera_urls)} cameras")
    
    # Always use sequential mode for rooms 201-210
    logger.info("Starting cameras in sequential mode")
    
    # Print the list of cameras that will be started
    print("\nThe following cameras will be started one by one:")
    for i, (rtsp_url, device_id, room_name) in enumerate(camera_urls):
        print(f"{i+1}. Camera {device_id} in {room_name}")
    
    print("\nStarting cameras now...")
    
    # Track cameras by room for summary
    room_camera_status = {room: [] for room in target_rooms}
    
    # Create room directories in advance inside All Cameras folder
    # This is the only place we should create room directories
    room_dirs = {}
    for room_name in target_rooms:
        room_dir = os.path.join(output_dir, room_name)
        os.makedirs(room_dir, exist_ok=True)
        room_dirs[room_name] = room_dir
        logger.info(f"Created room directory: {room_dir}")
    
    # Group cameras by room
    cameras_by_room = {}
    for rtsp_url, device_id, room_name in camera_urls:
        if room_name not in cameras_by_room:
            cameras_by_room[room_name] = []
        cameras_by_room[room_name].append((rtsp_url, device_id))
    
    # Process rooms in order (201-210)
    for room_name in sorted(cameras_by_room.keys()):
        room_cameras = cameras_by_room[room_name]
        
        # Use the already created room directory
        room_dir = room_dirs[room_name]
        logger.info(f"Processing room: {room_name}, directory: {room_dir}")
        
        # Print header for the room
        print(f"\n{'='*50}")
        print(f"Starting ALL cameras for {room_name}")
        print(f"{'='*50}")
        print(f"Output directory: {room_dir}")
        print(f"Number of cameras: {len(room_cameras)}")
        
        # List all cameras in this room
        print(f"\nCameras in {room_name}:")
        for i, (_, device_id) in enumerate(room_cameras):
            print(f"  {i+1}. Camera {device_id}")
        
        # Ask for confirmation before starting cameras in this room
        input(f"\nReady to start all cameras in {room_name}. Press Enter to begin...")
        
        # Start all cameras in this room
        for i, (rtsp_url, device_id) in enumerate(room_cameras):
            print(f"\nStarting camera {i+1}/{len(room_cameras)}: {device_id} in {room_name}")
            try:
                # Create a thread for this camera
                thread = threading.Thread(
                    target=process_camera_stream,
                    args=(rtsp_url, device_id, str(room_dir), falcon_model_path, egg_model_path, mating_model_path, eating_model_path, enable_recording),
                    name=f"Camera-{device_id}",
                    daemon=True
                )
                
                # Start the thread
                thread.start()
                active_threads[device_id] = thread
                camera_status[device_id]["status"] = "Running"
                camera_status[device_id]["start_time"] = datetime.now()
                logger.info(f"Started thread for camera {device_id} in {room_name}")
                
                # Add to room tracking
                room_camera_status[room_name].append((device_id, "Running"))
                
                # Wait for user to confirm before starting next camera
                input(f"Camera {device_id} in {room_name} started successfully. Press Enter to continue to next camera...")
            except Exception as e:
                camera_status[device_id]["status"] = "Failed"
                camera_status[device_id]["error"] = str(e)
                logger.error(f"Failed to start camera {device_id} in {room_name}: {e}")
                
                # Add to room tracking
                room_camera_status[room_name].append((device_id, "Failed"))
                
                input(f"Failed to start camera {device_id} in {room_name}. Press Enter to continue to next camera...")
        
        # Print summary for this room after all cameras have been started
        print(f"\n{'-'*50}")
        print(f"Summary for {room_name}:")
        for device_id, status in room_camera_status[room_name]:
            print(f"  - Camera {device_id}: {status}")
            
        # Show the output directory structure
        room_dir = os.path.join(output_dir, room_name)
        print(f"\nOutput directory: {room_dir}")
        if os.path.exists(room_dir):
            camera_dirs = [d for d in os.listdir(room_dir) if os.path.isdir(os.path.join(room_dir, d))]
            if camera_dirs:
                print(f"Camera directories created: {', '.join(camera_dirs)}")
            else:
                print("No camera directories found in this room.")
            
        print(f"{'-'*50}\n")
        
        # Ask for confirmation before moving to the next room
        if room_name != sorted(cameras_by_room.keys())[-1]:  # If not the last room
            next_room = sorted([r for r in cameras_by_room.keys() if r > room_name])[0]
            input(f"Completed all cameras for {room_name}. Press Enter to continue to {next_room}...")
    
    try:
        # Keep the main thread alive until user interrupts
        print("\nAll cameras are now being monitored. Press Ctrl+C to stop...")
        print("\nMonitoring status will be updated every 30 seconds. Dead threads will be automatically restarted.")
        
        # Print initial status summary
        print("\nInitial Camera Status:")
        print("-" * 80)
        print(f"{'Room':<10} | {'Device ID':<10} | {'Status':<10} | {'Start Time':<20}")
        print("-" * 80)
        for device_id, status_info in sorted(camera_status.items(), key=lambda x: x[1]['room_name']):
            room_name = status_info['room_name']
            status = status_info['status']
            start_time = status_info['start_time'].strftime('%H:%M:%S') if status_info['start_time'] else 'N/A'
            print(f"{room_name:<10} | {device_id:<10} | {status:<10} | {start_time:<20}")
        print("-" * 80)
        
        status_check_interval = 30  # seconds
        last_status_time = time.time()
        
        while True:
            current_time = time.time()
            status_update_needed = False
            
            # Check if any threads have died and restart them
            for device_id, thread in list(active_threads.items()):
                if not thread.is_alive():
                    logger.warning(f"Thread for camera {device_id} died. Restarting...")
                    camera_status[device_id]["status"] = "Restarting"
                    status_update_needed = True
                    
                    # Find the corresponding URL and room name
                    rtsp_url = None
                    room_name = None
                    for url, did, room in camera_urls:
                        if did == device_id:
                            rtsp_url = url
                            room_name = room
                            break
                            
                    if rtsp_url:
                        try:
                            new_thread = threading.Thread(
                                target=process_camera_stream,
                                args=(rtsp_url, device_id, str(output_dir), falcon_model_path, egg_model_path, mating_model_path, eating_model_path, enable_recording),
                                name=f"Camera-{device_id}",
                                daemon=True
                            )
                            new_thread.start()
                            active_threads[device_id] = new_thread
                            camera_status[device_id]["status"] = "Running"
                            camera_status[device_id]["restart_time"] = datetime.now()
                            logger.info(f"Restarted thread for camera {device_id} in {room_name}")
                        except Exception as e:
                            camera_status[device_id]["status"] = "Failed"
                            camera_status[device_id]["error"] = str(e)
                            logger.error(f"Failed to restart camera {device_id} in {room_name}: {e}")
            
            # Print status update every interval
            if current_time - last_status_time >= status_check_interval or status_update_needed:
                print(f"\nCamera Status Update - {datetime.now().strftime('%Y-%m-%d %H:%M:%S')}:")
                print("-" * 80)
                print(f"{'Room':<10} | {'Device ID':<10} | {'Status':<10} | {'Start Time':<20}")
                print("-" * 80)
                
                # Count cameras by status
                status_counts = {"Running": 0, "Failed": 0, "Not Started": 0, "Restarting": 0}
                
                for device_id, status_info in sorted(camera_status.items(), key=lambda x: x[1]['room_name']):
                    room_name = status_info['room_name']
                    status = status_info['status']
                    start_time = status_info['start_time'].strftime('%H:%M:%S') if status_info['start_time'] else 'N/A'
                    
                    # Update status counts
                    if status in status_counts:
                        status_counts[status] += 1
                        
                    print(f"{room_name:<10} | {device_id:<10} | {status:<10} | {start_time:<20}")
                
                print("-" * 80)
                print("Status Summary:")
                for status, count in status_counts.items():
                    print(f"  {status}: {count} cameras")
                print("-" * 80)
                
                last_status_time = current_time
                
            time.sleep(1)  # Check frequently but update display less often
            
    except KeyboardInterrupt:
        logger.info("Keyboard interrupt received. Shutting down...")
        running = False
        
        # Generate camera status summary
        summary_log_path = Path(output_dir) / "camera_status_summary.log"
        with open(summary_log_path, 'w') as summary_file:
            summary_file.write(f"Camera Status Summary - {datetime.now().strftime('%Y-%m-%d %H:%M:%S')}\n")
            summary_file.write("=" * 80 + "\n\n")
            summary_file.write(f"Processing Mode: {'Parallel' if parallel_processing else 'Sequential'}\n")
            summary_file.write(f"Video Recording: {'Enabled' if enable_recording else 'Disabled'}\n\n")
            
            # Count cameras by status and room
            status_counts = {"Running": 0, "Failed": 0, "Not Started": 0, "Restarting": 0}
            room_status = {room: {"Running": 0, "Failed": 0, "Not Started": 0, "Restarting": 0} for room in target_rooms}
            
            for device_id, status_info in camera_status.items():
                status = status_info["status"]
                room = status_info["room_name"]
                
                # Update overall counts
                if status in status_counts:
                    status_counts[status] += 1
                
                # Update room-specific counts
                if room in room_status and status in room_status[room]:
                    room_status[room][status] += 1
            
            # Write overall status summary
            summary_file.write("Overall Status Summary:\n")
            summary_file.write("-" * 40 + "\n")
            for status, count in status_counts.items():
                summary_file.write(f"  {status}: {count} cameras\n")
            summary_file.write("\n")
            
            # Write room-by-room status summary
            summary_file.write("Room-by-Room Status Summary:\n")
            summary_file.write("-" * 40 + "\n")
            for room in sorted(target_rooms):
                summary_file.write(f"{room}:\n")
                for status, count in room_status[room].items():
                    if count > 0:  # Only show statuses with cameras
                        summary_file.write(f"  {status}: {count} cameras\n")
            summary_file.write("\n")
            
            # Write detailed status for each camera, grouped by room
            summary_file.write("Detailed Camera Status by Room:\n")
            summary_file.write("=" * 80 + "\n\n")
            
            # Group cameras by room
            cameras_by_room = {}
            for device_id, status_info in camera_status.items():
                room = status_info["room_name"]
                if room not in cameras_by_room:
                    cameras_by_room[room] = []
                cameras_by_room[room].append((device_id, status_info))
            
            # Write details for each room
            for room in sorted(cameras_by_room.keys()):
                room_dir = os.path.join(output_dir, room)
                summary_file.write(f"Room: {room}\n")
                summary_file.write(f"Directory: {room_dir}\n")
                
                # Check if room directory exists and list camera directories
                if os.path.exists(room_dir):
                    camera_dirs = [d for d in os.listdir(room_dir) 
                                  if os.path.isdir(os.path.join(room_dir, d))]
                    if camera_dirs:
                        summary_file.write(f"Camera directories: {', '.join(camera_dirs)}\n")
                
                summary_file.write("-" * 40 + "\n")
                
                for device_id, status_info in sorted(cameras_by_room[room]):
                    summary_file.write(f"Camera ID: {device_id}\n")
                    summary_file.write(f"  Status: {status_info['status']}\n")
                    summary_file.write(f"  RTSP URL: {status_info['rtsp_url']}\n")
                    
                    if status_info['start_time']:
                        summary_file.write(f"  Start Time: {status_info['start_time'].strftime('%Y-%m-%d %H:%M:%S')}\n")
                    else:
                        summary_file.write(f"  Start Time: Not started\n")
                        
                    if 'restart_time' in status_info and status_info['restart_time']:
                        summary_file.write(f"  Last Restart: {status_info['restart_time'].strftime('%Y-%m-%d %H:%M:%S')}\n")
                        
                    if status_info['error']:
                        summary_file.write(f"  Error: {status_info['error']}\n")
                    summary_file.write("\n")
                
                summary_file.write("=" * 40 + "\n\n")
        
        # Print a final summary to console
        print("\n" + "=" * 80)
        print(f"FINAL CAMERA STATUS SUMMARY - {datetime.now().strftime('%Y-%m-%d %H:%M:%S')}")
        print("=" * 80)
        
        # Print overall status
        print("\nOverall Status:")
        for status, count in status_counts.items():
            if count > 0:  # Only show statuses with cameras
                print(f"  {status}: {count} cameras")
        
        # Print room-by-room summary with directory information
        print("\nRoom-by-Room Status:")
        for room in sorted(target_rooms):
            room_has_cameras = any(room_status[room][status] > 0 for status in room_status[room])
            if room_has_cameras:
                room_dir = os.path.join(output_dir, room)
                print(f"  {room}: (Directory: {room_dir})")
                
                # Check if room directory exists and list camera directories
                if os.path.exists(room_dir):
                    camera_dirs = [d for d in os.listdir(room_dir) 
                                  if os.path.isdir(os.path.join(room_dir, d))]
                    if camera_dirs:
                        print(f"    Camera directories: {', '.join(camera_dirs)}")
                
                # Print status counts
                for status, count in room_status[room].items():
                    if count > 0:  # Only show statuses with cameras
                        print(f"    {status}: {count} cameras")
        
        logger.info(f"Camera status summary saved to {summary_log_path}")
        print(f"\nDetailed camera status summary saved to {summary_log_path}")
        
        # Wait for all threads to finish
        for device_id, thread in active_threads.items():
            if thread.is_alive():
                logger.info(f"Waiting for camera {device_id} thread to finish...")
                thread.join(timeout=5)
        
        logger.info("All camera monitoring stopped")
        return True
    
    except Exception as e:
        logger.error(f"Error in multi-camera monitoring: {e}")
        running = False
        return False

# Global flag to control threads
running = True
# Dictionary to store active threads
active_threads = {}

def test_rtsp_all_cameras_automated(output_dir=None, falcon_model_path=None, egg_model_path=None, mating_model_path=None, eating_model_path=None):
    """
    Fully automated version of test_rtsp_all_cameras that runs without user interaction
    Automatically handles camera connections, retries, and logging
    """
    # Use default paths if not provided
    if output_dir is None:
        output_dir = Path("test_output")
        output_dir.mkdir(exist_ok=True)
        
    try:
        from config import settings as _cfg
        if falcon_model_path is None:
            falcon_model_path = _cfg.FALCON_MODEL_PATH
        if egg_model_path is None:
            egg_model_path = _cfg.EGG_MODEL_PATH
        if mating_model_path is None:
            mating_model_path = _cfg.MATING_MODEL_PATH
        if eating_model_path is None:
            eating_model_path = _cfg.EATING_MODEL_PATH
    except Exception:
        if falcon_model_path is None:
            falcon_model_path = "yolo26l.pt" if os.path.exists("yolo26l.pt") else "yolo26n.pt"
        if egg_model_path is None:
            egg_model_path = "best100.pt"
        if mating_model_path is None:
            mating_model_path = "couple100best.pt"
        if eating_model_path is None:
            eating_model_path = "Eatingbest100.pt"
    
    # Always use sequential mode and disable recording
    enable_recording = False
    
    # Configure structured logging
    log_file = os.path.join(output_dir, "automated_cameras.log")
    file_handler = logging.FileHandler(log_file)
    file_handler.setFormatter(logging.Formatter('%(asctime)s - %(name)s - %(levelname)s - %(message)s'))
    logger.addHandler(file_handler)
    
    logger.info("===== STARTING FULLY AUTOMATED CAMERA MONITORING =====")
    logger.info(f"Output directory: {output_dir}")
    logger.info(f"Log file: {log_file}")
    logger.info(f"Camera processing mode: Sequential (automated)")
    logger.info(f"Video recording: Disabled")
    
    print("\n" + "=" * 60)
    print("FALCON CAMERA MONITORING SYSTEM - FULLY AUTOMATED")
    print("=" * 60)
    print(f"Starting automated monitoring for rooms 201-210")
    print(f"Log file: {log_file}")
    print("No user interaction required - cameras will start automatically")
    print("=" * 60 + "\n")
    
    # Create 'All Cameras' as the main folder
    all_cameras_dir = os.path.join(output_dir, "All Cameras")
    os.makedirs(all_cameras_dir, exist_ok=True)
    logger.info(f"Created main 'All Cameras' directory: {all_cameras_dir}")
    
    # Use this as the base directory for all camera operations
    output_dir = all_cameras_dir
    
    # Start the validation pipeline
    start_validation_pipeline(output_dir)
    global running
    running = True
    
    # Generate RTSP URLs from the ROOM_MAPPING dictionary, focusing on rooms 201-210
    camera_urls = []
    
    # Focus specifically on rooms 201-210
    target_rooms = [f"Room_{i}" for i in range(201, 211)]
    
    logger.info(f"Targeting rooms: {', '.join(target_rooms)}")
    
    # First, collect all cameras from ROOM_TO_CAMERAS to ensure we get both cameras per room
    for room_name in target_rooms:
        cameras = get_cameras_for_room(room_name)
        for device_id, ip in cameras:
            rtsp_url = f"rtsp://admin:admin1234@{ip}/Streaming/Channels/1"
            # Get original room name from ROOM_MAPPING and normalize it
            _, original_room_name = ROOM_MAPPING.get(ip, (device_id, room_name))
            normalized_room_name = normalize_room_name(original_room_name)
            camera_urls.append((rtsp_url, device_id, normalized_room_name))
            logger.info(f"Added camera {device_id} in {normalized_room_name} (original: {original_room_name})")
    
    # Remove any duplicate camera entries that might have been created
    unique_cameras = {}
    for rtsp_url, device_id, room_name in camera_urls:
        unique_cameras[(device_id, room_name)] = (rtsp_url, device_id, room_name)
    
    camera_urls = list(unique_cameras.values())
    
    # Sort by room number first, then by device ID
    def sort_key(item):
        # Extract room number from room name
        room_name = item[2]
        digits = "".join(filter(str.isdigit, room_name))
        room_num = int(digits) if digits else 999
        return (room_num, item[1])  # Sort by room number, then device ID
    
    camera_urls.sort(key=sort_key)
    
    # Initialize camera status tracking
    camera_status = {}
    for rtsp_url, device_id, room_name in camera_urls:
        camera_status[device_id] = {
            "status": "Not Started",
            "rtsp_url": rtsp_url,
            "room_name": room_name,
            "start_time": None,
            "reconnect_attempts": 0,
            "error": None
        }
    
    logger.info(f"Preparing to monitor {len(camera_urls)} cameras automatically")
    
    # Create room directories in advance inside All Cameras folder
    room_dirs = {}
    for room_name in target_rooms:
        room_dir = os.path.join(output_dir, room_name)
        os.makedirs(room_dir, exist_ok=True)
        room_dirs[room_name] = room_dir
        logger.info(f"Created room directory: {room_dir}")
    
    # Group cameras by room
    cameras_by_room = {}
    for rtsp_url, device_id, room_name in camera_urls:
        if room_name not in cameras_by_room:
            cameras_by_room[room_name] = []
        cameras_by_room[room_name].append((rtsp_url, device_id))
    
    # Track cameras by room for summary
    room_camera_status = {room: [] for room in target_rooms}
    
    # Initialize FileReportManager for summary logging across all rooms
    # IMPORTANT: base_dir must be the PROJECT ROOT (not output_dir).
    room_ids = [str(i) for i in range(201, 211)]
    frm = FileReportManager(base_dir=_PROJECT_ROOT, room_ids=room_ids)
    frm.initialize_directories()
    print(f"[DEBUG] FileReportManager base_dir='{_PROJECT_ROOT}' | "
          f"summary_dir='{frm.summary_dir}'")
    logger.info(f"FileReportManager initialized for rooms {', '.join(room_ids)}")
    
    # Process rooms in order (201-210)
    try:
        for room_name in sorted(cameras_by_room.keys()):
            room_cameras = cameras_by_room[room_name]
            
            # Use the already created room directory
            room_dir = room_dirs[room_name]
            logger.info(f"Processing room: {room_name}, directory: {room_dir}")
            
            print(f"\nStarting all cameras for {room_name} ({len(room_cameras)} cameras)")
            
            # Start all cameras in this room
            for i, (rtsp_url, device_id) in enumerate(room_cameras):
                print(f"Starting camera {i+1}/{len(room_cameras)}: {device_id} in {room_name}")
                
                try:
                    # Create device-specific output directory within the room directory
                    # Use proper room-device naming: Room_206_D31 (NOT just D31)
                    device_dir_name = f"{room_name}_{device_id}"
                    device_output_dir = os.path.join(room_dir, device_dir_name)
                    # NOTE: Do NOT create - folders should already exist from initialize_folder_structure.py
                    
                    # Try to connect with automatic reconnection
                    max_attempts = 3  # Try up to 3 times
                    connected = False
                    attempt = 1
                    
                    while attempt <= max_attempts and not connected:
                        try:
                            logger.info(f"Connection attempt {attempt} for camera {device_id} in {room_name}")
                            print(f"  Connection attempt {attempt} for camera {device_id}...")
                            
                            # Create a thread for this camera
                            thread = threading.Thread(
                                target=process_camera_stream,
                                args=(rtsp_url, device_id, str(device_output_dir), falcon_model_path, 
                                      egg_model_path, mating_model_path, eating_model_path, enable_recording),
                                kwargs={'file_report_manager': frm},
                                name=f"Camera-{device_id}",
                                daemon=True
                            )
                            
                            # Start the thread
                            thread.start()
                            active_threads[device_id] = thread
                            camera_status[device_id]["status"] = "Running"
                            camera_status[device_id]["start_time"] = datetime.now()
                            camera_status[device_id]["reconnect_attempts"] = attempt - 1
                            logger.info(f"Started thread for camera {device_id} in {room_name}")
                            
                            # Wait a bit to see if the connection is successful
                            time.sleep(5)
                            
                            # Check if thread is still alive
                            if thread.is_alive():
                                connected = True
                                print(f"  Camera {device_id} in {room_name} started successfully")
                                # Add to room tracking
                                room_camera_status[room_name].append((device_id, "Running"))
                            else:
                                logger.warning(f"Thread for camera {device_id} died immediately")
                                camera_status[device_id]["status"] = "Failed"
                                camera_status[device_id]["error"] = "Thread died immediately"
                                attempt += 1
                                
                        except Exception as e:
                            logger.error(f"Error starting camera {device_id}: {e}")
                            camera_status[device_id]["status"] = "Failed"
                            camera_status[device_id]["error"] = str(e)
                            attempt += 1
                    
                    if not connected:
                        logger.error(f"Failed to start camera {device_id} after {max_attempts} attempts")
                        print(f"  Failed to start camera {device_id} after {max_attempts} attempts")
                        # Add to room tracking
                        room_camera_status[room_name].append((device_id, "Failed"))
                    
                except Exception as e:
                    camera_status[device_id]["status"] = "Failed"
                    camera_status[device_id]["error"] = str(e)
                    logger.error(f"Failed to start camera {device_id} in {room_name}: {e}")
                    # Add to room tracking
                    room_camera_status[room_name].append((device_id, "Failed"))
            
            # Print summary for this room after all cameras have been started
            print(f"\nSummary for {room_name}:")
            for device_id, status in room_camera_status[room_name]:
                print(f"  - Camera {device_id}: {status}")
        
        # After all cameras are started, enter monitoring mode
        print("\nAll cameras are now being monitored. Press Ctrl+C to stop...")
        print("Monitoring status will be updated every 30 seconds. Dead threads will be automatically restarted.")
        
        # Print initial status summary
        print("\nInitial Camera Status:")
        print("-" * 80)
        print(f"{'Room':<10} | {'Device ID':<10} | {'Status':<10} | {'Start Time':<20}")
        print("-" * 80)
        
        for device_id, status_info in sorted(camera_status.items(), key=lambda x: x[1]['room_name']):
            room_name = status_info['room_name']
            status = status_info['status']
            start_time = status_info['start_time'].strftime('%H:%M:%S') if status_info['start_time'] else 'N/A'
            print(f"{room_name:<10} | {device_id:<10} | {status:<10} | {start_time:<20}")
        print("-" * 80)
        
        # Monitor and restart dead threads
        status_check_interval = 30  # seconds
        last_status_time = time.time()
        
        while running:
            current_time = time.time()
            status_update_needed = False
            
            # Check if any threads have died and restart them
            for device_id, thread in list(active_threads.items()):
                if not thread.is_alive():
                    logger.warning(f"Thread for camera {device_id} died. Restarting...")
                    camera_status[device_id]["status"] = "Restarting"
                    status_update_needed = True
                    
                    # Find the corresponding URL and room name
                    rtsp_url = None
                    room_name = None
                    for url, did, room in camera_urls:
                        if did == device_id:
                            rtsp_url = url
                            room_name = room
                            break
                            
                    if rtsp_url:
                        try:
                            # Get the output directory for this camera
                            room_dir = room_dirs.get(room_name, os.path.join(output_dir, room_name))
                            # Use proper room-device naming: Room_206_D31 (NOT just D31)
                            device_dir_name = f"{room_name}_{device_id}"
                            device_output_dir = os.path.join(room_dir, device_dir_name)
                            
                            new_thread = threading.Thread(
                                target=process_camera_stream,
                                args=(rtsp_url, device_id, str(device_output_dir), falcon_model_path, 
                                      egg_model_path, mating_model_path, eating_model_path, enable_recording),
                                name=f"Camera-{device_id}",
                                daemon=True
                            )
                            new_thread.start()
                            active_threads[device_id] = new_thread
                            camera_status[device_id]["status"] = "Running"
                            camera_status[device_id]["restart_time"] = datetime.now()
                            camera_status[device_id]["reconnect_attempts"] += 1
                            logger.info(f"Restarted thread for camera {device_id} in {room_name}")
                        except Exception as e:
                            camera_status[device_id]["status"] = "Failed"
                            camera_status[device_id]["error"] = str(e)
                            logger.error(f"Failed to restart camera {device_id} in {room_name}: {e}")
            
            # Print status update every interval
            if current_time - last_status_time >= status_check_interval or status_update_needed:
                print(f"\nCamera Status Update - {datetime.now().strftime('%Y-%m-%d %H:%M:%S')}:")
                print("-" * 80)
                print(f"{'Room':<10} | {'Device ID':<10} | {'Status':<10} | {'Start Time':<20}")
                print("-" * 80)
                
                # Count cameras by status
                status_counts = {"Running": 0, "Failed": 0, "Not Started": 0, "Restarting": 0}
                
                for device_id, status_info in sorted(camera_status.items(), key=lambda x: x[1]['room_name']):
                    room_name = status_info['room_name']
                    status = status_info['status']
                    start_time = status_info['start_time'].strftime('%H:%M:%S') if status_info['start_time'] else 'N/A'
                    
                    # Update status counts
                    if status in status_counts:
                        status_counts[status] += 1
                        
                    print(f"{room_name:<10} | {device_id:<10} | {status:<10} | {start_time:<20}")
                
                print("-" * 80)
                print("Status Summary:")
                for status, count in status_counts.items():
                    print(f"  {status}: {count} cameras")
                print("-" * 80)
                
                last_status_time = current_time
                
            time.sleep(1)  # Check frequently but update display less often
        
        # Generate camera status summary
        summary_log_path = Path(output_dir) / "automated_camera_status_summary.log"
        with open(summary_log_path, 'w') as summary_file:
            summary_file.write(f"Automated Camera Status Summary - {datetime.now().strftime('%Y-%m-%d %H:%M:%S')}\n")
            summary_file.write("=" * 80 + "\n\n")
            summary_file.write(f"Video Recording: Disabled\n\n")
            
            # Count cameras by status and room
            status_counts = {"Running": 0, "Failed": 0, "Not Started": 0, "Restarting": 0}
            room_status = {room: {"Running": 0, "Failed": 0, "Not Started": 0, "Restarting": 0} for room in target_rooms}
            
            for device_id, status_info in camera_status.items():
                status = status_info["status"]
                room = status_info["room_name"]
                
                # Update overall counts
                if status in status_counts:
                    status_counts[status] += 1
                
                # Update room-specific counts
                if room in room_status and status in room_status[room]:
                    room_status[room][status] += 1
            
            # Write overall status summary
            summary_file.write("Overall Status Summary:\n")
            summary_file.write("-" * 40 + "\n")
            for status, count in status_counts.items():
                summary_file.write(f"  {status}: {count} cameras\n")
            summary_file.write("\n")
            
            # Write room-by-room status summary
            summary_file.write("Room-by-Room Status Summary:\n")
            summary_file.write("-" * 40 + "\n")
            for room in sorted(target_rooms):
                summary_file.write(f"{room}:\n")
                for status, count in room_status[room].items():
                    if count > 0:  # Only show statuses with cameras
                        summary_file.write(f"  {status}: {count} cameras\n")
            summary_file.write("\n")
            
            # Write detailed status for each camera, grouped by room
            summary_file.write("Detailed Camera Status by Room:\n")
            summary_file.write("=" * 80 + "\n\n")
            
            # Group cameras by room
            cameras_by_room = {}
            for device_id, status_info in camera_status.items():
                room = status_info["room_name"]
                if room not in cameras_by_room:
                    cameras_by_room[room] = []
                cameras_by_room[room].append((device_id, status_info))
            
            # Write details for each room
            for room in sorted(cameras_by_room.keys()):
                room_dir = os.path.join(output_dir, room)
                summary_file.write(f"Room: {room}\n")
                summary_file.write(f"Directory: {room_dir}\n")
                
                # Check if room directory exists and list camera directories
                if os.path.exists(room_dir):
                    camera_dirs = [d for d in os.listdir(room_dir) 
                                  if os.path.isdir(os.path.join(room_dir, d))]
                    if camera_dirs:
                        summary_file.write(f"Camera directories: {', '.join(camera_dirs)}\n")
                
                summary_file.write("-" * 40 + "\n")
                
                for device_id, status_info in sorted(cameras_by_room[room]):
                    summary_file.write(f"Camera ID: {device_id}\n")
                    summary_file.write(f"  Status: {status_info['status']}\n")
                    summary_file.write(f"  RTSP URL: {status_info['rtsp_url']}\n")
                    
                    if status_info['start_time']:
                        summary_file.write(f"  Start Time: {status_info['start_time'].strftime('%Y-%m-%d %H:%M:%S')}\n")
                    else:
                        summary_file.write(f"  Start Time: Not started\n")
                        
                    if 'restart_time' in status_info and status_info['restart_time']:
                        summary_file.write(f"  Last Restart: {status_info['restart_time'].strftime('%Y-%m-%d %H:%M:%S')}\n")
                    
                    if status_info['reconnect_attempts'] > 0:
                        summary_file.write(f"  Reconnect Attempts: {status_info['reconnect_attempts']}\n")
                        
                    if status_info['error']:
                        summary_file.write(f"  Error: {status_info['error']}\n")
                    summary_file.write("\n")
                
                summary_file.write("=" * 40 + "\n\n")
        
        logger.info(f"Camera status summary saved to {summary_log_path}")
        print(f"\nDetailed camera status summary saved to {summary_log_path}")
        return True
        
    except KeyboardInterrupt:
        logger.info("Keyboard interrupt received. Shutting down...")
        running = False
        print("\n" + "=" * 80)
        print("AUTOMATED CAMERA MONITORING STOPPED BY USER")
        print("=" * 80)
        return True
        
    except Exception as e:
        logger.error(f"Error in automated camera monitoring: {e}")
        logger.error(traceback.format_exc())
        running = False
        print(f"\nError: {e}")
        return False

# Function to directly start the automated monitoring without menu
def test_simple_rooms_201_205(output_dir, falcon_model_path, egg_model_path, mating_model_path, eating_model_path):
    """
    Run the simpleRooms201-205 functionality for the first 5 rooms (201-205)
    This function integrates the functionality from simpleRooms201-205.py
    """
    # Create 'Simple Rooms 201-205' as the main folder
    simple_rooms_dir = os.path.join(output_dir, "Simple Rooms 201-205")
    os.makedirs(simple_rooms_dir, exist_ok=True)
    logger.info(f"Created 'Simple Rooms 201-205' directory: {simple_rooms_dir}")
    
    # Use this as the base directory for all camera operations
    output_dir = simple_rooms_dir
    
    # Start the validation pipeline
    start_validation_pipeline(output_dir)
    global running
    running = True
    
    # Focus specifically on rooms 201-205
    target_rooms = [f"Room_{i}" for i in range(201, 206)]  # Note: 206 is exclusive, so this is 201-205
    
    logger.info(f"Targeting rooms: {', '.join(target_rooms)}")
    print(f"\nStarting simple monitoring for rooms 201-205")
    
    # Initialize FileReportManager for summary logging across rooms 201-205
    # IMPORTANT: base_dir must be the PROJECT ROOT (not output_dir).
    room_ids = [str(i) for i in range(201, 206)]
    frm = FileReportManager(base_dir=_PROJECT_ROOT, room_ids=room_ids)
    frm.initialize_directories()
    print(f"[DEBUG] FileReportManager base_dir='{_PROJECT_ROOT}' | "
          f"summary_dir='{frm.summary_dir}'")
    logger.info(f"FileReportManager initialized for rooms {', '.join(room_ids)}")
    
    # Create room directories in advance
    room_dirs = {}
    for room_name in target_rooms:
        room_dir = os.path.join(output_dir, room_name)
        os.makedirs(room_dir, exist_ok=True)
        room_dirs[room_name] = room_dir
        logger.info(f"Created room directory: {room_dir}")
    
    # Process each room sequentially
    try:
        for room_name in target_rooms:
            # Get cameras for this room
            cameras = get_cameras_for_room(room_name)
            room_dir = room_dirs[room_name]
            
            logger.info(f"Processing room: {room_name}, directory: {room_dir}")
            print(f"\n{'='*50}")
            print(f"Processing {room_name} with {len(cameras)} cameras")
            print(f"{'='*50}")
            
            # Process each camera in the room
            for device_id, ip in cameras:
                # Create RTSP URL
                rtsp_url = f"rtsp://admin:admin1234@{ip}/Streaming/Channels/1"
                
                # Create device-specific output directory using proper room-device naming
                # Use Room_201_D29 (NOT just D29)
                device_dir_name = f"{room_name}_{device_id}"
                device_output_dir = os.path.join(room_dir, device_dir_name)
                # NOTE: Do NOT create - folders should already exist from initialize_folder_structure.py
                
                # Determine if this specific camera is a nest camera using ROOM_MAPPING.
                # room_name here is "Room_XXX" (from ROOM_TO_CAMERAS keys), so the old
                # check always produced disable_egg_detection=True for rooms 201-210.
                # We must look up the individual camera's true identity in ROOM_MAPPING.
                cam_ip = ip
                _, cam_true_room = ROOM_MAPPING.get(cam_ip, (device_id, room_name))
                is_nest_cam = cam_true_room.startswith("Nest_")
                disable_egg_detection = (room_name in ROOMS_WITHOUT_EGG_DETECTION) and not is_nest_cam
                
                if disable_egg_detection:
                    logger.info(f"Egg detection DISABLED for {room_name}/{device_id} (not a nest camera)")
                else:
                    logger.info(f"Egg detection ENABLED for {room_name}/{device_id} (nest camera: {cam_true_room})")
                
                # Process this camera
                print(f"\nProcessing camera {device_id} in {room_name} ({'Nest' if is_nest_cam else 'Room'} camera)...")
                logger.info(f"Processing camera {device_id} in {room_name}")
                
                try:
                    # Initialize falcon detector
                    detector = FalconDetector(
                        falcon_model_path=falcon_model_path,
                        egg_model_path=None if disable_egg_detection else egg_model_path,
                        mating_model_path=mating_model_path,
                        eating_model_path=eating_model_path,
                        output_dir=device_output_dir,
                        rtsp_url=rtsp_url,
                        use_category_folders=True,
                        file_report_manager=frm
                    )
                    
                    # Extract username and password from RTSP URL
                    username = "admin"
                    password = "admin1234"
                    
                    # Create a clean RTSP URL without credentials for OpenCV
                    base_url = f"rtsp://{ip}/Streaming/Channels/1"
                    
                    print(f"Connecting to camera {device_id}...")
                    
                    # Process the stream with a timeout
                    max_attempts = 2
                    for attempt in range(1, max_attempts + 1):
                        try:
                            print(f"Attempt {attempt}/{max_attempts}...")
                            detector.process_stream(
                                rtsp_url=base_url,
                                username=username,
                                password=password
                            )
                            break
                        except Exception as e:
                            logger.error(f"Attempt {attempt} failed for camera {device_id}: {e}")
                            if attempt < max_attempts:
                                print(f"Retrying in 5 seconds...")
                                time.sleep(5)
                            else:
                                print(f"Failed to connect to camera {device_id} after {max_attempts} attempts.")
                    
                except Exception as e:
                    logger.error(f"Error processing camera {device_id}: {e}")
                    print(f"Error processing camera {device_id}: {e}")
            
            print(f"\nCompleted processing for {room_name}")
            logger.info(f"Completed processing for {room_name}")
        
        print("\nAll rooms 201-205 have been processed.")
        logger.info("All rooms 201-205 have been processed.")
        return True
        
    except KeyboardInterrupt:
        logger.info("Keyboard interrupt received. Shutting down...")
        running = False
        return True
        
    except Exception as e:
        logger.error(f"Error in simple rooms monitoring: {e}")
        running = False
        return False

def start_automated_monitoring():
    """Entry point for directly starting automated monitoring without menu"""
    return test_rtsp_all_cameras_automated()


if __name__ == "__main__":
    # Initialize folder structure for all rooms and cameras
    print("Initializing folder structure...")
    room_numbers = [201, 202, 203, 204, 205, 206, 207, 208, 209, 210]
    folder_manager = initialize_folder_structure("test_output", room_numbers, ROOM_TO_CAMERAS)
    print("Folder structure initialized successfully!")
    
    # Initialize centralized logger for all room detections
    print("Initializing centralized logger...")
    centralized_logger = CentralizedLogger(base_dir="test_output")
    centralized_logger.log_init("Falcon Detection System Started - Centralized Logging Active")
    print(f"Centralized logger initialized: {centralized_logger.get_log_file_path()}")
    print()
    
    # Ask user which test to run
    print("Select a processing option:")
    print("1. Video file processing")
    print("2. RTSP stream processing")
    print("3. Fully automated all cameras (no user interaction)")
    print("4. Simple Rooms 201-205 monitoring")
    
    choice = input("Enter your choice (1, 2, 3, or 4): ")
    
    if choice == "1":
        test_video_processing()
    elif choice == "2":
        test_rtsp_stream()
    elif choice == "3":
        test_rtsp_all_cameras_automated()
    elif choice == "4":
        test_simple_rooms_201_205(Path("test_output"), "yolo26n.pt", "best100.pt", "couple100best.pt", "Eatingbest100.pt")
    else:
        print("Invalid choice. Please run the script again and select 1, 2, 3, or 4.")
