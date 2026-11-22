"""
Room mapping module for the falcon detection system.
Maps IP addresses to room names and groups cameras by room.
"""

import logging

logger = logging.getLogger(__name__)

# Room mapping dictionary: IP address -> (Device ID, Room Name)
ROOM_MAPPING = {
    "192.168.15.22": ("D1", "Parking_01"),
    "192.168.15.25": ("D2", "Room_207"),
    "192.168.15.20": ("D3", "Clinic_02"),
    "192.168.15.34": ("D4", "Room_204"),
    "192.168.15.13": ("D5", "Parking_02"),
    "192.168.15.26": ("D6", "Nest_205"),
    "192.168.15.19": ("D7", "Street_01"),
    "192.168.15.4": ("D8", "Room_208"),
    "192.168.15.8": ("D9", "Street_02"),
    "192.168.15.29": ("D10", "Room_201"),
    "192.168.15.17": ("D11", "Nest_210"),
    "192.168.15.10": ("D12", "Nest_202"),
    "192.168.15.5": ("D13", "Room_205"),
    "192.168.15.18": ("D14", "Nest_203"),
    "192.168.15.33": ("D15", "Room_209"),
    "192.168.15.2": ("D16", "Nest_207"),
    "192.168.15.21": ("D17", "Playing_Room_01"),
    "192.168.15.32": ("D18", "Nest_204"),
    "192.168.15.31": ("D19", "Room_202"),
    "192.168.15.9": ("D20", "Playing_Room_04"),
    "192.168.15.14": ("D21", "Nest_209"),
    "192.168.15.28": ("D22", "Lab_Room"),
    "192.168.15.16": ("D23", "Room_203"),
    "192.168.15.11": ("D24", "Parking_03"),
    "192.168.15.7": ("D25", "Playing_Room_03"),
    "192.168.15.6": ("D26", "Clinic_02"),
    "192.168.15.24": ("D27", "Playing_Room_02"),
    "192.168.15.23": ("D28", "Room_206"),
    "192.168.15.12": ("D29", "Nest_201"),
    "192.168.15.15": ("D30", "Nest_208"),
    "192.168.15.27": ("D31", "Nest_206"),
    "192.168.15.30": ("D32", "Room_210")
}

def get_room_info(ip_address):
    """
    Get room information based on IP address.
    
    Args:
        ip_address (str): IP address of the camera
        
    Returns:
        tuple: (device_id, room_name) or (None, "Unknown Location") if not found
    """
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
    try:
        # Handle URLs with credentials
        if '@' in rtsp_url:
            # Split by @ and take the last part which should have the IP
            host_part = rtsp_url.split('@')[-1]
            # Extract the IP address
            ip_address = host_part.split('/')[0]
            # Remove port if present
            if ':' in ip_address:
                ip_address = ip_address.split(':')[0]
            return ip_address
        else:
            # For URLs without credentials
            protocol_removed = rtsp_url.split('://')[-1]
            ip_address = protocol_removed.split('/')[0]
            # Remove port if present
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

# Room to cameras mapping: Room Name -> List of (Device ID, IP)
ROOM_TO_CAMERAS = {
    "Room_201": [("D10", "192.168.15.29"), ("D29", "192.168.15.12")],
    "Room_202": [("D12", "192.168.15.10"), ("D19", "192.168.15.31")],
    "Room_203": [("D23", "192.168.15.16"), ("D14", "192.168.15.18")],
    "Room_204": [("D4", "192.168.15.34"), ("D18", "192.168.15.32")],
    "Room_205": [("D6", "192.168.15.26"), ("D13", "192.168.15.5")],
    "Room_206": [("D28", "192.168.15.23"), ("D31", "192.168.15.27")],
    "Room_207": [("D2", "192.168.15.25"), ("D16", "192.168.15.2")],
    "Room_208": [("D8", "192.168.15.4"), ("D30", "192.168.15.15")],
    "Room_209": [("D15", "192.168.15.33"), ("D21", "192.168.15.14")],
    "Room_210": [("D11", "192.168.15.17"), ("D32", "192.168.15.30")],
    "Street_01": [("D7", "192.168.15.19"), ("D9", "192.168.15.8")],
    "Clinic_01": [("D3", "192.168.15.20"), ("D26", "192.168.15.6")],
    "Parking_01": [("D1", "192.168.15.22")],
    "Parking_02": [("D5", "192.168.15.13")],
    "Parking_03": [("D24", "192.168.15.11")],
    "Playing_Room_01": [("D17", "192.168.15.21")],
    "Playing_Room_02": [("D27", "192.168.15.24")],
    "Playing_Room_03": [("D25", "192.168.15.7")],
    "Playing_Room_04": [("D20", "192.168.15.9")],
    "Lab_Room": [("D22", "192.168.15.28")]
}

def get_cameras_for_room(room_name):
    """
    Get all cameras for a specific room.
    
    Args:
        room_name (str): Room name (e.g., "Room_201", "Parking_01")
        
    Returns:
        list: List of (device_id, ip_address) tuples for the room, or empty list if not found
    """
    # Normalize room name for comparison
    normalized_room = room_name.replace(" ", "_")
    if not normalized_room.startswith("Room_") and normalized_room.isdigit():
        normalized_room = f"Room_{normalized_room}"
    
    # Try exact match first
    if normalized_room in ROOM_TO_CAMERAS:
        return ROOM_TO_CAMERAS[normalized_room]
    
    # Try partial match
    for room, cameras in ROOM_TO_CAMERAS.items():
        if normalized_room in room:
            return cameras
    
    return []
