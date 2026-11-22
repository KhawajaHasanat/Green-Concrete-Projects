"""
Room mapping module for the falcon detection system.
Maps IP addresses to room names and groups cameras by room.
Dynamically loads from config/cameras.json with resilient fallback.
"""

import os
import json
import logging
from pathlib import Path

logger = logging.getLogger(__name__)

# Locate config/cameras.json
_MODULE_DIR = Path(__file__).resolve().parent
_PROJECT_ROOT = _MODULE_DIR.parent
_CAMERAS_JSON = _PROJECT_ROOT / "config" / "cameras.json"

def load_camera_mappings():
    """
    Load ROOM_MAPPING and ROOM_TO_CAMERAS dynamically from cameras.json.
    """
    mapping = {}
    to_cameras = {}
    
    if _CAMERAS_JSON.is_file():
        try:
            with open(_CAMERAS_JSON, "r", encoding="utf-8") as f:
                data = json.load(f)
            cameras = data.get("cameras", {})
            for ip, info in cameras.items():
                dev_id = info.get("device_id")
                r_name = info.get("room_name")
                mapping[ip] = (dev_id, r_name)
                
                # Derive group key for room-level grouping
                if r_name.startswith("Nest_"):
                    group_key = f"Room_{r_name[5:]}"
                elif r_name.startswith("Room_"):
                    group_key = r_name
                else:
                    group_key = r_name
                
                if group_key not in to_cameras:
                    to_cameras[group_key] = []
                to_cameras[group_key].append((dev_id, ip))
                
            return mapping, to_cameras
        except Exception as e:
            logger.error(f"Failed to load {_CAMERAS_JSON}: {e}")

    return {}, {}

ROOM_MAPPING, ROOM_TO_CAMERAS = load_camera_mappings()

def get_room_info(ip_address):
    """
    Get room information based on IP address.
    
    Args:
        ip_address (str): IP address of the camera
        
    Returns:
        tuple: (device_id, room_name) or (None, "Unknown Location") if not found
    """
    if not ip_address:
        return None, "Unknown Location"
        
    # Extract just the IP address without port if it has one
    if ':' in ip_address:
        ip_address = ip_address.split(':')[0]
    
    # Handle cases where the IP might have a prefix like "rtsp://"
    if '/' in ip_address:
        parts = ip_address.split('/')
        for part in parts:
            if part.startswith('192.168.'):
                ip_address = part
                break
    
    return ROOM_MAPPING.get(ip_address, (None, "Unknown Location"))

def extract_ip_from_rtsp_url(rtsp_url):
    """
    Extract IP address from an RTSP URL.
    
    Args:
        rtsp_url (str): RTSP URL
        
    Returns:
        str: IP address or None if not found
    """
    if not rtsp_url:
        return None
    try:
        if '@' in rtsp_url:
            host_part = rtsp_url.split('@')[-1]
            ip_address = host_part.split('/')[0]
            if ':' in ip_address:
                ip_address = ip_address.split(':')[0]
            return ip_address
        else:
            protocol_removed = rtsp_url.split('://')[-1]
            ip_address = protocol_removed.split('/')[0]
            if ':' in ip_address:
                ip_address = ip_address.split(':')[0]
            return ip_address
    except Exception as e:
        logger.error(f"Error extracting IP from RTSP URL: {e}")
        return None

def get_room_info_from_rtsp(rtsp_url):
    """
    Get room information based on RTSP URL.
    
    Args:
        rtsp_url (str): RTSP URL
        
    Returns:
        tuple: (device_id, room_name) or (None, "Unknown Location") if not found
    """
    ip_address = extract_ip_from_rtsp_url(rtsp_url)
    if ip_address:
        return get_room_info(ip_address)
    return None, "Unknown Location"

def resolve_room_name(room_identifier):
    """
    Resolve room identifier to standard group name (e.g. '01' -> 'Room_01', 'Catching_Room_Block_A' -> 'Catching_Room_Block_A').
    """
    if not room_identifier:
        return "Unknown_Room"
    s = str(room_identifier).strip().replace(" ", "_")
    if s in ROOM_TO_CAMERAS:
        return s
    digits = "".join(filter(str.isdigit, s))
    if digits:
        val = int(digits)
        candidates = [f"Room_{val:02d}", f"Room_{val}", f"Nest_{val:02d}", f"Nest_{val}"]
        for c in candidates:
            if c in ROOM_TO_CAMERAS:
                return c
        return f"Room_{val:02d}"
    return s

def get_cameras_for_room(room_name):
    """
    Get all cameras for a specific room.
    Supports formats: "1", "01", "Room_1", "Room_01", "Catching_Room_Block_A", etc.
    
    Args:
        room_name (str or int): Room identifier
        
    Returns:
        list: List of (device_id, ip_address) tuples for the room, or empty list if not found
    """
    if room_name is None:
        return []
        
    s = str(room_name).strip().replace(" ", "_")
    
    # Direct match
    if s in ROOM_TO_CAMERAS:
        return ROOM_TO_CAMERAS[s]
        
    # Check if numeric (e.g. 1 or "01")
    digits = "".join(filter(str.isdigit, s))
    if digits:
        val = int(digits)
        candidates = [f"Room_{val:02d}", f"Room_{val}", f"Nest_{val:02d}", f"Nest_{val}"]
        for c in candidates:
            if c in ROOM_TO_CAMERAS:
                return ROOM_TO_CAMERAS[c]
                
    # Partial match
    s_lower = s.lower()
    for room, cameras in ROOM_TO_CAMERAS.items():
        if s_lower in room.lower() or room.lower() in s_lower:
            return cameras
            
    return []
