"""
Decoupled Detection Image Exporter Module
=========================================
Exports annotated detection images and JSON metadata independently
of the heavy dashboard overlay, respecting granular user switches.
"""

import os
import json
import time
from datetime import datetime
from pathlib import Path
from typing import Optional, Dict, Any
import cv2
import logging

logger = logging.getLogger("ImageExporter")

class DetectionImageExporter:
    """
    Exports clean detection images and JSON metadata
    into organized directory structures with circular buffer management.
    """
    def __init__(
        self,
        base_output_folder: str = "detections/images",
        save_images: bool = True,
        save_metadata: bool = True,
        max_images_per_category: int = 50
    ):
        self.base_output_folder = Path(base_output_folder)
        self.save_images = save_images
        self.save_metadata = save_metadata
        self.max_images_per_category = max_images_per_category

    def export(
        self,
        frame,
        category: str,
        room_name: str,
        camera_id: str,
        detection_info: Dict[str, Any] = None
    ) -> Optional[str]:
        """
        Saves annotated image and sidecar JSON metadata.
        Returns the saved image file path, or None if disabled.
        """
        if not self.save_images or frame is None:
            return None

        clean_room = room_name.replace(" ", "_")
        clean_cat = category.replace(" ", "_")
        
        target_dir = self.base_output_folder / clean_room / camera_id / clean_cat
        target_dir.mkdir(parents=True, exist_ok=True)

        # Circular rotation
        self._enforce_limit(target_dir, self.max_images_per_category)

        time_str = datetime.now().strftime("%Y%m%d_%H%M%S")
        base_filename = f"{clean_room}_{camera_id}_{time_str}_{clean_cat}"
        img_path = target_dir / f"{base_filename}.jpg"

        # Save JPEG image
        success = cv2.imwrite(str(img_path), frame, [cv2.IMWRITE_JPEG_QUALITY, 90])
        if not success:
            logger.error(f"Failed to write image: {img_path}")
            return None

        # Save optional metadata sidecar for external UI / API access
        if self.save_metadata:
            meta_path = target_dir / f"{base_filename}.json"
            payload = {
                "timestamp": datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
                "room": room_name,
                "camera_id": camera_id,
                "category": category,
                "image_file": img_path.name,
                "detection_details": detection_info or {}
            }
            try:
                with open(meta_path, "w", encoding="utf-8") as fp:
                    json.dump(payload, fp, indent=2)
            except Exception as e:
                logger.warning(f"Failed to write metadata sidecar: {e}")

        logger.info(f"Exported detection image: {img_path}")
        return str(img_path)

    def _enforce_limit(self, directory: Path, limit: int):
        """Enforces FIFO circular limit in directory."""
        try:
            files = sorted(directory.glob("*.jpg"), key=os.path.getmtime)
            if len(files) >= limit:
                for f in files[:len(files) - limit + 1]:
                    try:
                        f.unlink()
                        # Also unlink matching json if exists
                        json_f = f.with_suffix(".json")
                        if json_f.exists():
                            json_f.unlink()
                    except Exception:
                        pass
        except Exception:
            pass
