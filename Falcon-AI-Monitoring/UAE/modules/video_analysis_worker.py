"""
Offline Video File Analysis Worker
==================================
Runs YOLO models and behavioral inference on local video files in a background thread.
Supports selective model execution (Falcon tracking, Eggs, Mating, Eating),
real-time frame streaming, progress tracking, and output video generation.
"""

import os
import os
import time
import copy
import json
import threading
from datetime import datetime
from pathlib import Path
from typing import Dict, Any, Optional, List
import cv2
import numpy as np
import logging
from ultralytics import YOLO
import torch

from config import settings
from modules.falcon_detector import EMERGENCY_STOP_EVENT
from modules import dashboard_overlay_v2
from modules.gpu_utils import optimize_model_for_gpu, get_device

logger = logging.getLogger("VideoAnalysisWorker")

class VideoAnalysisWorker:
    """Thread-safe worker managing video file analysis tasks with dashboard rendering and dual-format image extraction."""

    def __init__(self):
        self._lock = threading.Lock()
        self.is_running = False
        self.progress_pct = 0
        self.current_frame_idx = 0
        self.total_frames = 0
        self.current_live_frame_jpg: Optional[bytes] = None
        self.output_video_path: Optional[str] = None
        self.output_images_dir: Optional[str] = None
        self.dashboard_images_dir: Optional[str] = None
        self.pure_images_dir: Optional[str] = None
        self.extracted_images_count: int = 0
        self.status_message = "Idle"
        self.error_message: Optional[str] = None
        self.cancel_requested = False
        self._active_cap = None
        self.last_detection_counts: Dict[str, int] = {
            "Together": 0, "Eggs": 0, "Mating": 0, "Moving": 0, "Eating": 0
        }

        # Model cache to ensure instantaneous startup after first load
        self._model_cache: Dict[str, Any] = {}

    def get_status(self) -> Dict[str, Any]:
        """Returns current worker status snapshot."""
        with self._lock:
            return {
                "is_running": self.is_running,
                "progress_pct": self.progress_pct,
                "current_frame": self.current_frame_idx,
                "total_frames": self.total_frames,
                "status_message": self.status_message,
                "output_video_path": self.output_video_path,
                "output_images_dir": self.output_images_dir,
                "dashboard_images_dir": self.dashboard_images_dir,
                "pure_images_dir": self.pure_images_dir,
                "extracted_images_count": self.extracted_images_count,
                "error_message": self.error_message,
                "detection_counts": self.last_detection_counts.copy()
            }

    def get_live_frame(self) -> Optional[bytes]:
        """Returns the latest processed frame in JPEG bytes for live footage display."""
        with self._lock:
            return self.current_live_frame_jpg

    def _get_or_load_model(self, model_path: Optional[str]) -> Optional[Any]:
        """Loads and caches YOLO model instance, optimizing for GPU."""
        if not model_path or not os.path.exists(model_path):
            return None
        if model_path not in self._model_cache:
            logger.info(f"Loading YOLO model into cache: {model_path}")
            model = YOLO(model_path)
            model = optimize_model_for_gpu(model)
            self._model_cache[model_path] = model
        return self._model_cache[model_path]

    def _build_v2_data(
        self,
        room_number: str,
        active_event: str,
        confidence: float,
        frame_idx: int,
        total_frames: int,
        num_falcons: int
    ) -> Dict[str, Any]:
        """Builds structured v2_data dictionary for dashboard overlay."""
        v2_data = copy.deepcopy(dashboard_overlay_v2.STATIC_DATA)
        clean_num = "".join(filter(str.isdigit, str(room_number))) or "205"
        v2_data["room"] = clean_num

        # Event label
        v2_data["event"] = {
            "label": active_event,
            "bbox": (0.22, 0.07, 0.72, 0.88)
        }

        # Dynamic male / female attributes based on event
        conf_val = max(1, min(100, int(round(confidence))))
        is_together = active_event in ["Falcon Mating", "Falcons Together"]
        is_eating = active_event == "Falcon Eating"
        is_moving = active_event in ["Moving", "Falcon Moving"]

        male_active = is_together or is_eating or is_moving or (num_falcons >= 1)
        female_active = is_together or is_eating or (num_falcons >= 2)

        v2_data["male"]["status"] = "ACTIVE" if male_active else "RESTING"
        v2_data["male"]["behavior"] = "Active Courtship" if is_together else ("Feeding" if is_eating else ("Active" if male_active else "Resting"))
        v2_data["male"]["confidence"] = conf_val
        v2_data["male"]["activity_levels"] = [min(95, max(20, conf_val - 15 + (i * 3) % 25)) for i in range(10)]

        v2_data["female"]["status"] = "ACTIVE" if female_active else "RESTING"
        v2_data["female"]["behavior"] = "Receptive Posture" if is_together else ("Feeding" if is_eating else ("Perched" if female_active else "Nesting"))
        v2_data["female"]["confidence"] = max(1, min(100, conf_val - 2))
        v2_data["female"]["activity_levels"] = [min(95, max(20, conf_val - 20 + (i * 4) % 20)) for i in range(10)]

        # Time active and progress
        progress_pct = min(100, int((frame_idx / max(1, total_frames)) * 100))
        if "mating_progress" in v2_data:
            v2_data["mating_progress"]["percent"] = progress_pct

        v2_data["footer"] = {
            "monitoring_date": datetime.now().strftime("%Y-%m-%d"),
            "time": datetime.now().strftime("%H:%M:%S"),
            "camera": f"Offline Video Analysis (Room {clean_num})"
        }

        return v2_data

    def start_analysis(
        self,
        video_path: str,
        room_number: str = "205",
        output_dir: Optional[str] = None,
        detect_together: bool = False,
        detect_egg: bool = False,
        detect_mating: bool = True,
        detect_eating: bool = True,
        detect_moving: bool = False,
        extract_images: bool = False,
        render_dashboard: bool = True
    ) -> bool:
        """Starts asynchronous analysis of a video file with behavior, dashboard rendering, and image extraction options."""
        with self._lock:
            if self.is_running:
                logger.warning("Analysis already in progress.")
                return False

            if not os.path.exists(video_path):
                self.error_message = f"File not found: {video_path}"
                return False

            self.is_running = True
            self.progress_pct = 0
            self.current_frame_idx = 0
            self.total_frames = 0
            self.current_live_frame_jpg = None
            self.output_video_path = None
            self.output_images_dir = None
            self.dashboard_images_dir = None
            self.pure_images_dir = None
            self.extracted_images_count = 0
            self.status_message = "Initializing AI Models & Video Decoder..."
            self.error_message = None
            self.cancel_requested = False
            self.last_detection_counts = {
                "Together": 0, "Eggs": 0, "Mating": 0, "Moving": 0, "Eating": 0
            }

        thread = threading.Thread(
            target=self._run_analysis_pipeline,
            args=(
                video_path,
                str(room_number),
                output_dir,
                detect_together,
                detect_egg,
                detect_mating,
                detect_eating,
                detect_moving,
                extract_images,
                render_dashboard
            ),
            daemon=True
        )
        thread.start()
        return True

    def stop_analysis(self):
        """Requests immediate cancellation of running analysis and unblocks video reader."""
        with self._lock:
            if self.is_running:
                self.cancel_requested = True
                self.status_message = "Stopping..."
                if hasattr(self, '_active_cap') and self._active_cap is not None:
                    try:
                        self._active_cap.release()
                    except Exception:
                        pass

    def _run_analysis_pipeline(
        self,
        video_path: str,
        room_number: str,
        output_dir: Optional[str],
        detect_together: bool,
        detect_egg: bool,
        detect_mating: bool,
        detect_eating: bool,
        detect_moving: bool,
        extract_images: bool,
        render_dashboard: bool
    ):
        """Internal worker thread method executing YOLO inference, dashboard composite rendering, and dual image extraction."""
        cap = None
        writer = None
        try:
            logger.info(f"Starting video analysis: {video_path} for Room {room_number} (extract_images={extract_images}, render_dashboard={render_dashboard})")
            cap = cv2.VideoCapture(video_path)
            self._active_cap = cap
            if not cap.isOpened():
                raise RuntimeError(f"Could not open video file: {video_path}")

            width = int(cap.get(cv2.CAP_PROP_FRAME_WIDTH))
            height = int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))
            fps = cap.get(cv2.CAP_PROP_FPS) or 25.0
            total_frames = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))

            with self._lock:
                self.total_frames = max(1, total_frames)
                self.status_message = f"Processing video ({width}x{height} @ {fps:.1f} fps)..."

            # Prepare output paths
            room_num_only = "".join(filter(str.isdigit, str(room_number))) or "205"
            clean_room = f"Room_{room_num_only}"
            out_base = Path(settings.OUTPUT_DIR) / clean_room
            out_base.mkdir(parents=True, exist_ok=True)

            if output_dir and output_dir.strip():
                target_base = Path(output_dir.strip('\'" \t\r\n'))
                videos_out = target_base
            else:
                target_base = out_base
                videos_out = Path(settings.OUTPUT_DIR) / "All Room Detection Videos"

            target_base.mkdir(parents=True, exist_ok=True)
            videos_out.mkdir(parents=True, exist_ok=True)

            # Directories for dual image extraction (Formats A & B)
            dashboard_images_base = target_base / "Images_With_Dashboard"
            pure_images_base = target_base / "Images_Without_Dashboard"

            ts_str = datetime.now().strftime("%Y%m%d_%H%M%S")
            video_filename = f"{clean_room}_{ts_str}_Detection.mp4"
            final_video_path = videos_out / video_filename

            # Setup video writer dimensions:
            # 1920x928 for Dashboard V2 Composite, 1280x720 for Pure Annotated Camera Frame
            norm_w, norm_h = 1280, 720
            if render_dashboard:
                vid_w, vid_h = 1920, 928
            else:
                vid_w, vid_h = norm_w, norm_h

            fourcc = cv2.VideoWriter_fourcc(*'mp4v')
            writer = cv2.VideoWriter(str(final_video_path), fourcc, fps, (vid_w, vid_h))

            # Retrieve models from cache
            falcon_model = self._get_or_load_model(settings.FALCON_MODEL_PATH) if (detect_together or detect_moving) else None
            egg_model = self._get_or_load_model(settings.EGG_MODEL_PATH) if detect_egg else None
            mating_model = self._get_or_load_model(settings.MATING_MODEL_PATH) if detect_mating else None
            eating_model = self._get_or_load_model(settings.EATING_MODEL_PATH) if detect_eating else None

            total_falcons_together = 0
            total_eggs = 0
            total_mating = 0
            total_eating = 0
            total_moving = 0
            images_extracted_count = 0

            frame_idx = 0
            while True:
                if self.cancel_requested or EMERGENCY_STOP_EVENT.is_set():
                    logger.info("Video analysis cancelled or stopped.")
                    break

                ret, frame = cap.read()
                if not ret:
                    break

                frame_idx += 1

                # Normalize frame to standard HD (1280x720)
                if frame.shape[1] != norm_w or frame.shape[0] != norm_h:
                    interp = cv2.INTER_AREA if (frame.shape[1] > norm_w) else cv2.INTER_LINEAR
                    frame = cv2.resize(frame, (norm_w, norm_h), interpolation=interp)

                # Process frame through detection models
                annotated_frame = frame.copy()
                active_event: Optional[str] = None
                event_conf: float = 0.0
                num_falcons = 0
                box_details: List[Dict[str, Any]] = []
                device_str = str(get_device())

                try:
                    # Falcon tracking & detection
                    if falcon_model is not None:
                        f_res = falcon_model.track(
                            frame,
                            device=device_str,
                            persist=True,
                            tracker="botsort.yaml",
                            conf=0.35,
                            verbose=False
                        )
                        if f_res and len(f_res):
                            annotated_frame = f_res[0].plot()
                            if f_res[0].boxes is not None and len(f_res[0].boxes):
                                num_falcons = len(f_res[0].boxes)
                                for b in f_res[0].boxes:
                                    xy = b.xyxy[0].cpu().numpy().astype(int)
                                    c = float(b.conf[0].item()) if b.conf is not None else 0.8
                                    box_details.append({"class": "Falcon", "box": xy.tolist(), "confidence": c})
                                if num_falcons >= 2 and detect_together:
                                    total_falcons_together += 1
                                    if active_event is None:
                                        active_event = "Falcons Together"
                                        event_conf = max([b["confidence"] for b in box_details] or [0.85]) * 100.0
                                elif num_falcons >= 1 and detect_moving:
                                    total_moving += 1
                                    if active_event is None:
                                        active_event = "Moving"
                                        event_conf = box_details[0]["confidence"] * 100.0

                    # Egg detection (only if explicitly enabled)
                    if egg_model is not None:
                        e_res = egg_model(frame, device=device_str, conf=0.4, verbose=False)
                        if e_res and len(e_res) and len(e_res[0].boxes):
                            annotated_frame = e_res[0].plot(img=annotated_frame)
                            total_eggs += len(e_res[0].boxes)
                            for b in e_res[0].boxes:
                                xy = b.xyxy[0].cpu().numpy().astype(int)
                                c = float(b.conf[0].item()) if b.conf is not None else 0.8
                                box_details.append({"class": "Eggs", "box": xy.tolist(), "confidence": c})
                            if active_event is None:
                                active_event = "Eggs"
                                event_conf = float(e_res[0].boxes[0].conf[0].item()) * 100.0

                    # Eating detection
                    if eating_model is not None:
                        eat_res = eating_model(frame, device=device_str, conf=0.45, verbose=False)
                        if eat_res and len(eat_res) and len(eat_res[0].boxes):
                            annotated_frame = eat_res[0].plot(img=annotated_frame)
                            total_eating += len(eat_res[0].boxes)
                            c = float(eat_res[0].boxes[0].conf[0].item()) if eat_res[0].boxes[0].conf is not None else 0.85
                            for b in eat_res[0].boxes:
                                xy = b.xyxy[0].cpu().numpy().astype(int)
                                box_details.append({"class": "Eating", "box": xy.tolist(), "confidence": c})
                            active_event = "Falcon Eating"
                            event_conf = c * 100.0

                    # Mating detection (highest precedence)
                    if mating_model is not None:
                        m_res = mating_model(frame, device=device_str, conf=0.45, verbose=False)
                        if m_res and len(m_res) and len(m_res[0].boxes):
                            annotated_frame = m_res[0].plot(img=annotated_frame)
                            total_mating += len(m_res[0].boxes)
                            c = float(m_res[0].boxes[0].conf[0].item()) if m_res[0].boxes[0].conf is not None else 0.9
                            for b in m_res[0].boxes:
                                xy = b.xyxy[0].cpu().numpy().astype(int)
                                box_details.append({"class": "Mating", "box": xy.tolist(), "confidence": c})
                            active_event = "Falcon Mating"
                            event_conf = c * 100.0

                except Exception as ex:
                    logger.error(f"Error in model inference for frame {frame_idx}: {ex}")

                # Build Dashboard V2 overlay data
                display_event = active_event or "Falcon Monitoring"
                v2_data = self._build_v2_data(
                    room_number=room_num_only,
                    active_event=display_event,
                    confidence=event_conf if event_conf > 0 else 88.0,
                    frame_idx=frame_idx,
                    total_frames=total_frames,
                    num_falcons=num_falcons
                )

                # Render dashboard composite if requested
                if render_dashboard:
                    frame_to_write = dashboard_overlay_v2.render_dashboard_v2(annotated_frame, v2_data)
                else:
                    frame_to_write = annotated_frame

                # Extract detection images if enabled and an event occurred on this frame
                if extract_images and active_event:
                    images_extracted_count += 1

                    # 1. Format A (With Dashboard): 1920x928 composite
                    # Folder: {dashboard_images_base}/{Category}/ and {dashboard_images_base}/All Detection {room_number}/
                    cat_folder_dash = dashboard_images_base / active_event
                    all_det_folder_dash = dashboard_images_base / f"All Detection {room_num_only}"
                    cat_folder_dash.mkdir(parents=True, exist_ok=True)
                    all_det_folder_dash.mkdir(parents=True, exist_ok=True)

                    cat_abbr_map = {
                        "Falcon Mating": "Mating",
                        "Falcon Eating": "Eating",
                        "Falcons Together": "Together",
                        "Moving": "Moving",
                        "Falcon Moving": "Moving",
                        "Eggs": "Eggs"
                    }
                    cat_abbr = cat_abbr_map.get(active_event, active_event.replace(" ", ""))
                    filename_dash = f"{room_num_only}-{ts_str}_f{frame_idx:05d}-{cat_abbr}.jpg"

                    dash_img = frame_to_write if render_dashboard else dashboard_overlay_v2.render_dashboard_v2(annotated_frame, v2_data)
                    cv2.imwrite(str(cat_folder_dash / filename_dash), dash_img, [cv2.IMWRITE_JPEG_QUALITY, 90])
                    cv2.imwrite(str(all_det_folder_dash / filename_dash), dash_img, [cv2.IMWRITE_JPEG_QUALITY, 90])

                    # 2. Format B (Without Dashboard): 1280x720 pure annotated camera frame
                    # Folder: {pure_images_base}/{clean_room}/Video_Input/{clean_cat}/
                    clean_cat = active_event.replace(" ", "_")
                    pure_cat_dir = pure_images_base / clean_room / "Video_Input" / clean_cat
                    pure_cat_dir.mkdir(parents=True, exist_ok=True)

                    filename_pure = f"{clean_room}_Video_{ts_str}_f{frame_idx:05d}_{clean_cat}.jpg"
                    pure_img_path = pure_cat_dir / filename_pure
                    cv2.imwrite(str(pure_img_path), annotated_frame, [cv2.IMWRITE_JPEG_QUALITY, 90])

                    # Sidecar JSON metadata
                    json_meta_path = pure_cat_dir / f"{clean_room}_Video_{ts_str}_f{frame_idx:05d}_{clean_cat}.json"
                    meta_payload = {
                        "timestamp": datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
                        "room": clean_room,
                        "camera_id": "Video_Input",
                        "category": active_event,
                        "frame_index": frame_idx,
                        "total_frames": total_frames,
                        "confidence_percent": round(event_conf, 1),
                        "image_file": filename_pure,
                        "detection_details": {
                            "detections": box_details,
                            "num_falcons": num_falcons
                        }
                    }
                    try:
                        with open(json_meta_path, "w", encoding="utf-8") as mfp:
                            json.dump(meta_payload, mfp, indent=2)
                    except Exception as _je:
                        logger.debug(f"JSON metadata notice: {_je}")

                # Write frame to video output
                if writer and writer.isOpened():
                    writer.write(frame_to_write)

                # Store live frame for real-time UI preview (downscaled to max 1280 wide if composite for fast streaming)
                if frame_to_write.shape[1] > 1280:
                    preview_frame = cv2.resize(frame_to_write, (1280, int(1280 * frame_to_write.shape[0] / frame_to_write.shape[1])), interpolation=cv2.INTER_AREA)
                else:
                    preview_frame = frame_to_write

                success, jpg_buf = cv2.imencode('.jpg', preview_frame, [cv2.IMWRITE_JPEG_QUALITY, 75])
                if success:
                    with self._lock:
                        self.current_live_frame_jpg = jpg_buf.tobytes()

                # Update progress
                pct = min(100, int((frame_idx / total_frames) * 100))
                with self._lock:
                    self.current_frame_idx = frame_idx
                    self.progress_pct = pct
                    self.extracted_images_count = images_extracted_count
                    self.last_detection_counts = {
                        "Together": total_falcons_together,
                        "Eggs": total_eggs,
                        "Mating": total_mating,
                        "Moving": total_moving,
                        "Eating": total_eating
                    }
                    self.status_message = f"Analyzing frame {frame_idx}/{total_frames} ({pct}%)..."

            logger.info("Video processing loop finished.")

            with self._lock:
                self.progress_pct = 100
                self.current_frame_idx = frame_idx
                self.output_video_path = os.path.abspath(str(final_video_path))
                self.output_images_dir = os.path.abspath(str(out_base))
                self.dashboard_images_dir = os.path.abspath(str(dashboard_images_base)) if extract_images else None
                self.pure_images_dir = os.path.abspath(str(pure_images_base)) if extract_images else None
                self.extracted_images_count = images_extracted_count
                self.last_detection_counts = {
                    "Together": total_falcons_together,
                    "Eggs": total_eggs,
                    "Mating": total_mating,
                    "Moving": total_moving,
                    "Eating": total_eating
                }
                self.status_message = "Analysis Completed Successfully"

        except Exception as e:
            logger.error(f"Error during video analysis: {e}", exc_info=True)
            with self._lock:
                self.error_message = str(e)
                self.status_message = "Analysis Failed"

        finally:
            self._active_cap = None
            if cap is not None:
                try:
                    cap.release()
                except Exception:
                    pass
            if writer is not None:
                try:
                    writer.release()
                except Exception:
                    pass
            with self._lock:
                self.is_running = False

# Global singleton worker instance
video_worker = VideoAnalysisWorker()

