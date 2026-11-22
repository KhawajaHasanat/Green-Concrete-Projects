"""
site_config.py — Central Site Configuration Manager
===================================================

Controls two system-wide settings:
  1. SUMMARY_ENABLED  – global on/off switch for all summary reports and alerts.
  2. ACTIVE_SITE      – the currently deployed site config block.
"""

import logging
_log = logging.getLogger(__name__)

# ════════════════════════════════════════════════════════════════════════════
# ① SUMMARY TOGGLE  ← change only this line to enable / disable summaries
# ════════════════════════════════════════════════════════════════════════════
SUMMARY_ENABLED: bool = False  # True = summaries ON  |  False = summaries OFF


# ════════════════════════════════════════════════════════════════════════════
# ② SITE CONFIGS
# ════════════════════════════════════════════════════════════════════════════

# ── Saudi Arabia (legacy production site) ─────────────────────────────────
SAUDI_ARABIA_SITE_CONFIG: dict = {
    "SITE_NAME":    "Saudi Arabia HQ",
    "CREDENTIALS":  {"username": "admin", "password": "Password786"},
    "PORT":         554,
    "STREAM_PATH":  "/Streaming/Channels/101",
    "CAMERAS": [
        {"id":  1,  "ip": "192.168.1.7",   "label": "Nest 35",         "status": "Working"},
        {"id":  2,  "ip": "192.168.1.11",  "label": "Door 10",         "status": "Working"},
        {"id":  3,  "ip": "192.168.1.32",  "label": "Camera 01",       "status": "Working"},
        {"id":  4,  "ip": "192.168.1.45",  "label": "Room 12",         "status": "Working"},
        {"id":  5,  "ip": "192.168.1.64",  "label": "Door 11",         "status": "Working"},
        {"id":  6,  "ip": "192.168.1.70",  "label": "Camera 01",       "status": "Working"},
        {"id":  7,  "ip": "192.168.1.74",  "label": "Camera 01",       "status": "Working"},
        {"id":  8,  "ip": "192.168.1.75",  "label": "Room 10",         "status": "Working"},
        {"id":  9,  "ip": "192.168.1.110", "label": "Nest 104",        "status": "Working"},
        {"id": 10,  "ip": "192.168.1.111", "label": "Old Room Street",  "status": "Working"},
        {"id": 12,  "ip": "192.168.1.12",  "label": "Room 16",         "status": "Working"},
        {"id": 18,  "ip": "192.168.1.28",  "label": "Room 13",         "status": "Working"},
        {"id": 26,  "ip": "192.168.1.43",  "label": "Room 103",        "status": "Working"},
        {"id": 38,  "ip": "192.168.1.67",  "label": "Room 104",        "status": "Working"},
        {"id": 43,  "ip": "192.168.1.77",  "label": "Room 17",         "status": "Working"},
    ],
}

# ── UAE (Active deployment) ───────────────────────────────────────────────
UAE_SITE_CONFIG: dict = {
    "SITE_NAME":    "UAE Site",
    "CREDENTIALS":  {"username": "admin", "password": "Password786"},
    "PORT":         554,
    "STREAM_PATH":  "/Streaming/Channels/101",
    "CAMERAS": [
        {"id":  1,  "ip": "192.168.10.12",  "label": "Room 186",      "status": "Working"},
        {"id":  2,  "ip": "192.168.10.14",  "label": "Main Outside",  "status": "Working"},
        {"id":  3,  "ip": "192.168.10.16",  "label": "Room 185",      "status": "Working"},
        {"id":  4,  "ip": "192.168.10.17",  "label": "Room 184",      "status": "Working"},
        {"id":  5,  "ip": "192.168.10.18",  "label": "Room 187",      "status": "Working"},
        {"id":  6,  "ip": "192.168.10.19",  "label": "Room 195",      "status": "Working"},
        {"id":  7,  "ip": "192.168.10.20",  "label": "Room 188",      "status": "Working"},
        {"id":  8,  "ip": "192.168.10.21",  "label": "Room 192",      "status": "Working"},
        {"id":  9,  "ip": "192.168.10.22",  "label": "Corridor 01",   "status": "Working"},
        {"id": 10,  "ip": "192.168.10.28",  "label": "Walking Area",  "status": "Working"},
        {"id": 11,  "ip": "192.168.10.30",  "label": "Room 191",      "status": "Working"},
        {"id": 12,  "ip": "192.168.10.31",  "label": "Room 193",      "status": "Working"},
        {"id": 13,  "ip": "192.168.10.32",  "label": "Room 190",      "status": "Working"},
        {"id": 14,  "ip": "192.168.10.35",  "label": "Room 194",      "status": "Working"},
        {"id": 15,  "ip": "192.168.10.36",  "label": "NEST 191",      "status": "Not Working"},  # Direct IP 401; works via NVR .106 Ch 201
        {"id": 16,  "ip": "192.168.10.37",  "label": "Room 164",      "status": "Working"},
        {"id": 17,  "ip": "192.168.10.38",  "label": "Room 166",      "status": "Working"},
        {"id": 18,  "ip": "192.168.10.40",  "label": "NEST 192",      "status": "Working"},
        {"id": 19,  "ip": "192.168.10.42",  "label": "Room 167",      "status": "Working"},
        {"id": 20,  "ip": "192.168.10.43",  "label": "Room 165",      "status": "Working"},
        {"id": 21,  "ip": "192.168.10.45",  "label": "Room 163",      "status": "Working"},
        {"id": 22,  "ip": "192.168.10.46",  "label": "Room 168",      "status": "Working"},
        {"id": 23,  "ip": "192.168.10.48",  "label": "NEST 196",      "status": "Working"},
        {"id": 24,  "ip": "192.168.10.50",  "label": "Room 162",      "status": "Working"},
        {"id": 25,  "ip": "192.168.10.51",  "label": "NEST 195",      "status": "Working"},
        {"id": 26,  "ip": "192.168.10.53",  "label": "NEST 193",      "status": "Working"},
        {"id": 27,  "ip": "192.168.10.55",  "label": "Room 160",      "status": "Working"},
        {"id": 28,  "ip": "192.168.10.56",  "label": "NEST 190",      "status": "Working"},
        {"id": 29,  "ip": "192.168.10.57",  "label": "NEST 194",      "status": "Working"},
        {"id": 30,  "ip": "192.168.10.59",  "label": "Room 178",      "status": "Working"},
        {"id": 31,  "ip": "192.168.10.61",  "label": "Room 169",      "status": "Working"},
        {"id": 32,  "ip": "192.168.10.62",  "label": "Room 158",      "status": "Working"},
        {"id": 33,  "ip": "192.168.10.63",  "label": "Room 170",      "status": "Working"},
        {"id": 34,  "ip": "192.168.10.65",  "label": "Room 171",      "status": "Working"},
        {"id": 35,  "ip": "192.168.10.66",  "label": "Room 161",      "status": "Working"},
        {"id": 36,  "ip": "192.168.10.69",  "label": "Room 196",      "status": "Working"},
        {"id": 37,  "ip": "192.168.10.70",  "label": "NEST 189",      "status": "Working"},
        {"id": 38,  "ip": "192.168.10.71",  "label": "NEST 170",      "status": "Working"},
        {"id": 39,  "ip": "192.168.10.73",  "label": "NEST 165",      "status": "Working"},
        {"id": 40,  "ip": "192.168.10.74",  "label": "Nest 174",      "status": "Working"},
        {"id": 41,  "ip": "192.168.10.75",  "label": "NEST 171",      "status": "Working"},
        {"id": 42,  "ip": "192.168.10.76",  "label": "NEST 184",      "status": "Working"},
        {"id": 43,  "ip": "192.168.10.78",  "label": "NEST 164",      "status": "Working"},
        {"id": 44,  "ip": "192.168.10.80",  "label": "NEST 187",      "status": "Working"},
        {"id": 45,  "ip": "192.168.10.81",  "label": "NEST 188",      "status": "Working"},
        {"id": 46,  "ip": "192.168.10.82",  "label": "NEST 169",      "status": "Working"},
        {"id": 47,  "ip": "192.168.10.83",  "label": "NEST 173",      "status": "Working"},
        {"id": 48,  "ip": "192.168.10.85",  "label": "NEST 161",      "status": "Working"},
        {"id": 49,  "ip": "192.168.10.87",  "label": "NEST 162",      "status": "Working"},
        {"id": 50,  "ip": "192.168.10.88",  "label": "NEST 172",      "status": "Working"},
        {"id": 51,  "ip": "192.168.10.89",  "label": "NEST 163",      "status": "Working"},
        {"id": 52,  "ip": "192.168.10.91",  "label": "NEST 186",      "status": "Working"},
        {"id": 53,  "ip": "192.168.10.92",  "label": "NEST 166",      "status": "Working"},
        {"id": 54,  "ip": "192.168.10.93",  "label": "NEST 183",      "status": "Working"},
        {"id": 55,  "ip": "192.168.10.95",  "label": "NEST 167",      "status": "Working"},
        {"id": 56,  "ip": "192.168.10.98",  "label": "NEST 185",      "status": "Working"},
        {"id": 57,  "ip": "192.168.10.99",  "label": "NEST 168",      "status": "Working"},
        {"id": 58,  "ip": "192.168.10.107", "label": "NEST 176",      "status": "Working"},
        {"id": 59,  "ip": "192.168.10.110", "label": "NEST 158",      "status": "Working", "password": "P@$$w0rd"},
    ],
}

# ════════════════════════════════════════════════════════════════════════════
# ③ ACTIVE SITE
# ════════════════════════════════════════════════════════════════════════════
ACTIVE_SITE: dict = UAE_SITE_CONFIG


# ════════════════════════════════════════════════════════════════════════════
# ④ HELPER FUNCTIONS
# ════════════════════════════════════════════════════════════════════════════

def build_rtsp_url(ip: str, site: dict | None = None) -> str:
    """Build an RTSP URL from the active site config."""
    cfg = site or ACTIVE_SITE
    creds = cfg["CREDENTIALS"]
    pwd = creds["password"]
    # Check for camera-specific password override
    for cam in cfg.get("CAMERAS", []):
        if cam.get("ip") == ip and "password" in cam:
            pwd = cam["password"]
            break
    return (
        f"rtsp://{creds['username']}:{pwd}"
        f"@{ip}:{cfg['PORT']}{cfg['STREAM_PATH']}"
    )


def get_working_cameras(site: dict | None = None) -> list[dict]:
    """Return only cameras whose status is 'Working' from the active site config."""
    cfg = site or ACTIVE_SITE
    working = [cam for cam in cfg["CAMERAS"] if cam.get("status") == "Working"]
    non_working = [cam for cam in cfg["CAMERAS"] if cam.get("status") != "Working"]
    if non_working:
        for cam in non_working:
            _log.warning(
                "[SiteConfig] Camera id=%s label='%s' ip=%s has status='%s' — will NOT be streamed.",
                cam["id"], cam["label"], cam["ip"], cam.get("status", "Unknown"),
            )
    return working


def get_site_name(site: dict | None = None) -> str:
    """Return the SITE_NAME of the active site config."""
    return (site or ACTIVE_SITE).get("SITE_NAME", "Unknown Site")


def validate_site_config(site: dict | None = None) -> None:
    """Validate active site configuration."""
    cfg = site or ACTIVE_SITE
    name = cfg.get("SITE_NAME", "<unnamed>")
    errors: list[str] = []

    creds = cfg.get("CREDENTIALS", {})
    if not creds.get("username") or creds["username"] in ("YOUR_USER", ""):
        errors.append("CREDENTIALS.username is not set.")
    if not creds.get("password") or creds["password"] in ("YOUR_PASS", ""):
        errors.append("CREDENTIALS.password is not set.")

    port = cfg.get("PORT")
    if not port or int(port) <= 0:
        errors.append(f"PORT is invalid: {port!r}")

    cameras = cfg.get("CAMERAS", [])
    placeholder_cams = [
        cam for cam in cameras
        if not cam.get("ip") or cam["ip"] in ("UAE_IP_HERE", "")
    ]
    if placeholder_cams:
        ids = [cam["id"] for cam in placeholder_cams]
        errors.append(f"Cameras with unfilled IPs (ids={ids}).")

    working_cams = [cam for cam in cameras if cam.get("status") == "Working"]
    if not working_cams:
        errors.append("No cameras have status='Working'.")

    if errors:
        bullet_list = "\n  • ".join(errors)
        raise ValueError(
            f"[SiteConfig] Validation FAILED for site '{name}':\n  • {bullet_list}"
        )


def is_summary_enabled() -> bool:
    """Convenience accessor for the SUMMARY_ENABLED flag."""
    return SUMMARY_ENABLED


# Run validation at import
try:
    validate_site_config(ACTIVE_SITE)
    _log.info("[SiteConfig] Active site '%s' validated successfully.", ACTIVE_SITE.get("SITE_NAME"))
except ValueError as _e:
    _log.error(str(_e))
