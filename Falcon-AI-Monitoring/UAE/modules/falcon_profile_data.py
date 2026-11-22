"""
falcon_profile_data.py
======================
Centralized Falcon Profile Data Ingestion (Room-Centric Architecture).

Reads and parses biological records directly from:
    data/Falcon Profile.xlsx (specifically prioritizing the 'Alamaria' sheet)

Uses only Python stdlib (zipfile + xml.etree.ElementTree) — zero external dependencies.

Public API:
----------
    get_room_falcons(room_number: str | int) -> Dict[str, dict]
        Returns:
            {
                "male":   { ... bird profile fields ... },
                "female": { ... bird profile fields ... }
            }
        Returns {} for missing birds or rooms. Never raises.

    get_falcon_profile(ring_no: str) -> dict
        Lookup by Ring Number (backward-compatible). Never raises.

    get_room_ring_numbers() -> Dict[str, Dict[str, str]]
        Returns room -> {"male": ring_no, "female": ring_no} mapping directly from Excel.

    reload_profiles() -> int
        Re-scans data/Falcon Profile.xlsx and returns total records loaded.
"""

import os
import re
import zipfile
import xml.etree.ElementTree as ET
import logging
from datetime import datetime, timedelta
from typing import Dict, Any, Optional, Tuple

logger = logging.getLogger(__name__)

# ── Relative Excel Path Resolver (No hardcoded drive letters) ─────────────────
_MODULE_DIR = os.path.dirname(os.path.abspath(__file__))
_PROJECT_ROOT = os.path.dirname(_MODULE_DIR)

def _get_excel_path() -> str:
    """Finds Falcon Profile.xlsx using relative paths only."""
    candidates = [
        os.path.join(_PROJECT_ROOT, "data", "Falcon Profile.xlsx"),
        os.path.join("data", "Falcon Profile.xlsx"),
        os.path.join(_PROJECT_ROOT, "Falcon Profile.xlsx"),
        os.path.join("Falcon Profile.xlsx"),
    ]
    for c in candidates:
        if os.path.isfile(c):
            return os.path.abspath(c)
    return os.path.abspath(candidates[0])

# ══════════════════════════════════════════════════════════════════════════════
# VERIFIED FALLBACK DATA (Rooms 201-210)
# Used if Excel file is locked, missing, or undergoing edits.
# ══════════════════════════════════════════════════════════════════════════════

FALLBACK_ROOM_DATA: Dict[str, Dict[str, dict]] = {
    "201": {
        "male": {
            "room_no": "201", "ring_no": "ZG 14.0 19 0419", "bird_id": "561", "gender": "Male",
            "breed": "Saker", "origin": "GERMANY", "color": "Light", "genetics": "—",
            "farm": "FALCON CENTER", "dob": "2019-05-09",
            "picture_url": "images/falcon/ZG 14.0 19 0419.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        },
        "female": {
            "room_no": "201", "ring_no": "ZG 14.0 20 0390", "bird_id": "562", "gender": "Female",
            "breed": "Saker", "origin": "GERMANY", "color": "Light", "genetics": "—",
            "farm": "FALCON CENTER", "dob": "2020-05-14",
            "picture_url": "images/falcon/ZG 14.0 20 0390.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        }
    },
    "202": {
        "female": {
            "room_no": "202", "ring_no": "12415 UAEG", "bird_id": "571", "gender": "Female",
            "breed": "Saker", "origin": "UAE", "color": "Light", "genetics": "—",
            "farm": "BINJARRA FALCONS", "dob": "2023-04-10",
            "picture_url": "images/falcon/ZG 14.0 23 0030.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        },
        "male": {
            "room_no": "202", "ring_no": "13508 UAE", "bird_id": "566", "gender": "Male",
            "breed": "Saker", "origin": "UAE", "color": "Light", "genetics": "—",
            "farm": "BINJARRA R", "dob": "2023-08-10",
            "picture_url": "images/falcon/13508 UAE.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        }
    },
    "203": {
        "female": {
            "room_no": "203", "ring_no": "12409 UAEG", "bird_id": "426", "gender": "Female",
            "breed": "Peregrine", "origin": "UAE", "color": "Grey", "genetics": "—",
            "farm": "NAD AL SHIBA", "dob": "2019-04-27",
            "picture_url": "images/falcon/12 ROYL19W.jpg",
            "specie": "FALCO PEREGRINES", "location": "Alamaria"
        }
    },
    "204": {
        "female": {
            "room_no": "204", "ring_no": "12411 UAEG", "bird_id": "527", "gender": "Female",
            "breed": "Saker", "origin": "UAE", "color": "Light", "genetics": "—",
            "farm": "BINJARRA FALCONS", "dob": "2024-05-01",
            "picture_url": "images/falcon/NL 2449 BFC 14 0 24 063.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        },
        "male": {
            "room_no": "204", "ring_no": "FALCON CENTER 24 1814 WN2", "bird_id": "379", "gender": "Male",
            "breed": "Saker", "origin": "GERMANY", "color": "Light", "genetics": "—",
            "farm": "FALCON CENTER", "dob": "2024-04-25",
            "picture_url": "images/falcon/FALCON CENTER 24 1814 WN2.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        }
    },
    "205": {
        "female": {
            "room_no": "205", "ring_no": "13441 UAEG", "bird_id": "569", "gender": "Female",
            "breed": "Saker", "origin": "UAE", "color": "Light", "genetics": "—",
            "farm": "BINJARRA FALCONS", "dob": "2023-04-01",
            "picture_url": "images/falcon/13441 UAEG.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        },
        "male": {
            "room_no": "205", "ring_no": "12416 UAEG", "bird_id": "580", "gender": "Male",
            "breed": "Saker", "origin": "UAE", "color": "Light", "genetics": "—",
            "farm": "BINJARRA FALCONS", "dob": "2023-05-17",
            "picture_url": "images/falcon/12416 UAEG.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        }
    },
    "206": {
        "female": {
            "room_no": "206", "ring_no": "13466 UAEG", "bird_id": "570", "gender": "Female",
            "breed": "Saker", "origin": "UAE", "color": "Light", "genetics": "—",
            "farm": "BINJARRA FALCONS", "dob": "2023-05-17",
            "picture_url": "images/falcon/13466 UAEG.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        },
        "male": {
            "room_no": "206", "ring_no": "12385 UAEG", "bird_id": "2226", "gender": "Male",
            "breed": "Saker", "origin": "UAE", "color": "Light", "genetics": "—",
            "farm": "BINJARRA W", "dob": "2023-04-01",
            "picture_url": "images/falcon/12385 UAEG.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        }
    },
    "207": {
        "female": {
            "room_no": "207", "ring_no": "12402 UAEG", "bird_id": "565", "gender": "Female",
            "breed": "Saker", "origin": "UAE", "color": "Light", "genetics": "—",
            "farm": "BINJARRA FALCONS", "dob": "2023-04-01",
            "picture_url": "images/falcon/RO FALCON S 52.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        },
        "male": {
            "room_no": "207", "ring_no": "12398 UAEG", "bird_id": "578", "gender": "Male",
            "breed": "Saker", "origin": "UAE", "color": "Light", "genetics": "—",
            "farm": "BINJARRA FALCONS", "dob": "2023-06-08",
            "picture_url": "images/falcon/FALCON CENTER 23 1808 UN15.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        }
    },
    "208": {
        "female": {
            "room_no": "208", "ring_no": "12382 UAEG", "bird_id": "572", "gender": "Female",
            "breed": "Saker", "origin": "UAE", "color": "Light", "genetics": "—",
            "farm": "BINJARRA FALCONS", "dob": "2023-04-01",
            "picture_url": "images/falcon/ECWPF 173.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        },
        "male": {
            "room_no": "208", "ring_no": "12417 UAEG", "bird_id": "577", "gender": "Male",
            "breed": "Saker", "origin": "UAE", "color": "Light", "genetics": "—",
            "farm": "BINJARRA FALCONS", "dob": "2023-05-17",
            "picture_url": "images/falcon/ZG 14.0 23 0396.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        }
    },
    "209": {
        "male": {
            "room_no": "209", "ring_no": "5731 UAEG", "bird_id": "1941", "gender": "Male",
            "breed": "Gyr", "origin": "UAE", "color": "White", "genetics": "—",
            "farm": "PRO FALCONS", "dob": "2023-04-01",
            "picture_url": "images/falcon/5731 UAEG.jpg",
            "specie": "FALCO RUSTICOLUS", "location": "Alamaria"
        },
        "female": {
            "room_no": "209", "ring_no": "RX089186", "bird_id": "2288", "gender": "Female",
            "breed": "Gyr", "origin": "USA", "color": "White", "genetics": "—",
            "farm": "MOGLICH", "dob": "2023-04-01",
            "picture_url": "images/falcon/RX089186.jpg",
            "specie": "FALCO RUSTICOLUS", "location": "Alamaria"
        }
    },
    "210": {
        "male": {
            "room_no": "210", "ring_no": "RUPF 23 76", "bird_id": "575", "gender": "Male",
            "breed": "Saker", "origin": "RUSSIA", "color": "Black", "genetics": "—",
            "farm": "PETER", "dob": "2023-06-09",
            "picture_url": "images/falcon/RUPF 23 76.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        },
        "female": {
            "room_no": "210", "ring_no": "RUPF 23 73", "bird_id": "211", "gender": "Female",
            "breed": "Saker", "origin": "RUSSIA", "color": "Black", "genetics": "—",
            "farm": "PETER", "dob": "2023-05-25",
            "picture_url": "images/falcon/RUPF 23 73.jpg",
            "specie": "FALCO CHERRUG", "location": "Alamaria"
        }
    }
}

# ══════════════════════════════════════════════════════════════════════════════
# XML & EXCEL PARSING HELPERS
# ══════════════════════════════════════════════════════════════════════════════

def _parse_dob(val: Any) -> str:
    """Formats date of birth into clean YYYY-MM-DD string."""
    if not val or str(val).strip().upper() in ("NULL", "NONE", "---", ""):
        return "—"
    s = str(val).strip()
    try:
        f = float(s)
        # Excel date serial (starts from 1899-12-30)
        dt = datetime(1899, 12, 30) + timedelta(days=f)
        return dt.strftime("%Y-%m-%d")
    except (ValueError, TypeError):
        m = re.match(r"(\d{4}-\d{2}-\d{2})", s)
        return m.group(1) if m else s

def _clean_str(val: Any, default: str = "—") -> str:
    """Cleans null values and whitespace."""
    if val is None:
        return default
    s = str(val).strip()
    if s.upper() in ("NULL", "NONE", "", "---"):
        return default
    return s

def _clean_id(val: Any) -> str:
    """Converts numeric ID (e.g. 561.0) to integer string '561'."""
    if not val:
        return "—"
    try:
        return str(int(float(val)))
    except (ValueError, TypeError):
        return str(val).strip()

def _derive_specie(breed: str) -> str:
    """Returns scientific name based on breed."""
    b = breed.lower()
    if "saker" in b:
        return "FALCO CHERRUG"
    elif "peregrine" in b:
        return "FALCO PEREGRINES"
    elif "gyr" in b:
        return "FALCO RUSTICOLUS"
    return breed.upper() if breed else "—"


def _load_excel() -> Tuple[Dict[str, Dict[str, dict]], Dict[str, dict]]:
    """
    Parses data/Falcon Profile.xlsx using stdlib zipfile and xml parser.
    Returns:
        (rooms_dict, rings_dict)
    """
    xlsx_path = _get_excel_path()
    if not os.path.exists(xlsx_path):
        logger.warning(f"falcon_profile_data: '{xlsx_path}' not found — using fallback data.")
        return FALLBACK_ROOM_DATA, _build_ring_index(FALLBACK_ROOM_DATA)

    try:
        ns = {
            "ns": "http://schemas.openxmlformats.org/spreadsheetml/2006/main",
            "r": "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
        }

        with zipfile.ZipFile(xlsx_path, 'r') as z:
            # 1. Read shared strings
            strings = []
            if "xl/sharedStrings.xml" in z.namelist():
                ss_root = ET.fromstring(z.read("xl/sharedStrings.xml").decode("utf-8"))
                strings = [
                    "".join((t.text or "") for t in si.findall(".//ns:t", ns))
                    for si in ss_root.findall("ns:si", ns)
                ]

            # 2. Determine preferred worksheet based on active site
            preferred_names = ["uae", "alamaria"]
            try:
                from modules.site_config import ACTIVE_SITE
                site_name = ACTIVE_SITE.get("SITE_NAME", "").lower()
                if "uae" in site_name:
                    preferred_names = ["uae", "alamaria"]
                elif "saudi" in site_name or "alamaria" in site_name:
                    preferred_names = ["alamaria", "uae"]
            except Exception:
                preferred_names = ["uae", "alamaria"]

            wb_root = ET.fromstring(z.read("xl/workbook.xml").decode("utf-8"))
            wb_rels = ET.fromstring(z.read("xl/_rels/workbook.xml.rels").decode("utf-8"))
            rel_map = {r.get("Id"): r.get("Target") for r in wb_rels}

            target_sheet_file = None
            detected_sheet_name = "UAE"
            sheet_candidates = {}
            for s in wb_root.findall(".//ns:sheet", ns):
                name = s.get("name", "").strip()
                rid = s.get("{http://schemas.openxmlformats.org/officeDocument/2006/relationships}id")
                target = rel_map.get(rid, "")
                sheet_path = f"xl/{target}" if not target.startswith("xl/") else target
                sheet_candidates[name.lower()] = (name, sheet_path)

            for pref in preferred_names:
                if pref in sheet_candidates:
                    detected_sheet_name, target_sheet_file = sheet_candidates[pref]
                    break

            if not target_sheet_file and sheet_candidates:
                detected_sheet_name, target_sheet_file = next(iter(sheet_candidates.values()))

            if not target_sheet_file or target_sheet_file not in z.namelist():
                target_sheet_file = "xl/worksheets/sheet1.xml"

            if target_sheet_file not in z.namelist():
                logger.warning(f"falcon_profile_data: Worksheet not found in {xlsx_path} — using fallback.")
                return FALLBACK_ROOM_DATA, _build_ring_index(FALLBACK_ROOM_DATA)

            sh_root = ET.fromstring(z.read(target_sheet_file).decode("utf-8"))
            rows = sh_root.findall(".//ns:row", ns)
            if not rows:
                return FALLBACK_ROOM_DATA, _build_ring_index(FALLBACK_ROOM_DATA)

            def _cval(c) -> str:
                t = c.get("t", "")
                v = c.find("ns:v", ns)
                if v is None or v.text is None:
                    return ""
                return strings[int(v.text)] if t == "s" and int(v.text) < len(strings) else (v.text or "")

            def _cidx(col_letters: str) -> int:
                idx = 0
                for ch in col_letters:
                    idx = idx * 26 + (ord(ch) - 64)
                return idx - 1

            # Header row index mapping
            hdr = {}
            for c in rows[0].findall("ns:c", ns):
                m = re.match(r"([A-Z]+)", c.get("r", ""))
                if m:
                    hdr[_cidx(m.group(1))] = _cval(c).strip()

            col_map = {v.lower(): k for k, v in hdr.items() if v}

            rooms_result: Dict[str, Dict[str, dict]] = {}
            rings_result: Dict[str, dict] = {}

            for r in rows[1:]:
                rd = {}
                for c in r.findall("ns:c", ns):
                    m = re.match(r"([A-Z]+)", c.get("r", ""))
                    if m:
                        rd[_cidx(m.group(1))] = _cval(c)

                raw_room = rd.get(col_map.get("roomno", -1), "")
                room_no = _clean_id(raw_room)
                if not room_no or room_no == "—":
                    continue

                raw_gender = rd.get(col_map.get("gender", -1), "").strip().lower()
                g_key = "male" if ("male" in raw_gender and "female" not in raw_gender) else "female"

                ring_no = rd.get(col_map.get("ringno", -1), "").strip()
                bird_id = _clean_id(rd.get(col_map.get("birdid", -1), ""))
                breed   = _clean_str(rd.get(col_map.get("breed", -1), ""))
                origin  = _clean_str(rd.get(col_map.get("origin", -1), ""))
                color   = _clean_str(rd.get(col_map.get("color", -1), ""))
                genetics= _clean_str(rd.get(col_map.get("genetics", -1), ""))
                farm    = _clean_str(rd.get(col_map.get("farm", -1), ""))
                dob     = _parse_dob(rd.get(col_map.get("dob", -1), ""))
                pic_url = rd.get(col_map.get("pictureurl", -1), "").strip()

                bird_profile = {
                    "room_no":     room_no,
                    "ring_no":     ring_no,
                    "bird_id":     bird_id,
                    "gender":      "Male" if g_key == "male" else "Female",
                    "breed":       breed,
                    "origin":      origin,
                    "color":       color,
                    "genetics":    genetics,
                    "farm":        farm,
                    "dob":         dob,
                    "picture_url": pic_url,
                    "specie":      _derive_specie(breed),
                    "location":    "UAE Aviary" if detected_sheet_name.lower() == "uae" else "Alamaria",
                }

                if room_no not in rooms_result:
                    rooms_result[room_no] = {}
                rooms_result[room_no][g_key] = bird_profile

                if ring_no:
                    rings_result[ring_no.strip().upper()] = bird_profile

            logger.info(f"falcon_profile_data: loaded {len(rooms_result)} rooms and {len(rings_result)} birds from Excel ({xlsx_path}).")
            return (rooms_result if rooms_result else FALLBACK_ROOM_DATA), (rings_result if rings_result else _build_ring_index(FALLBACK_ROOM_DATA))

    except Exception as exc:
        logger.warning(f"falcon_profile_data: Excel parse error ({exc}) — safely defaulting to fallback records.")
        return FALLBACK_ROOM_DATA, _build_ring_index(FALLBACK_ROOM_DATA)


def _build_ring_index(rooms_dict: Dict[str, Dict[str, dict]]) -> Dict[str, dict]:
    """Builds ring_no -> bird dict index from room data."""
    rings = {}
    for r_num, birds in rooms_dict.items():
        for g, b in birds.items():
            r_no = b.get("ring_no", "").strip().upper()
            if r_no and r_no not in ("NONE", "---", ""):
                rings[r_no] = b
    return rings


# ── Load and index at startup ─────────────────────────────────────────────────
_ROOM_PROFILES, _RING_PROFILES = _load_excel()


# ══════════════════════════════════════════════════════════════════════════════
# PUBLIC INTERFACE
# ══════════════════════════════════════════════════════════════════════════════

def get_room_falcons(room_number: Any) -> Dict[str, dict]:
    """
    Returns dictionary with 'male' and/or 'female' profile dictionaries for a room.

    Args:
        room_number: e.g. 201, "201", "Room_201", "Nest_201"

    Returns:
        {
            "male":   { ... profile fields ... },
            "female": { ... profile fields ... }
        }
    """
    r_str = str(room_number).strip()
    m = re.search(r"(\d+)", r_str)
    clean_room = m.group(1) if m else r_str

    data = _ROOM_PROFILES.get(clean_room) or FALLBACK_ROOM_DATA.get(clean_room) or {}
    return data.copy()


def get_falcon_profile(ring_no: str) -> dict:
    """
    Return profile dict for a given ring number (backward-compatible).

    Args:
        ring_no: e.g. "12416 UAEG", "RUPF 23 76"

    Returns:
        dict with keys: breed, origin, farm, specie, location, dob, color, bird_id
    """
    key = str(ring_no).strip().upper()
    if not key or key in ("NONE", "---", "N/A", ""):
        return {}
    return _RING_PROFILES.get(key) or _build_ring_index(FALLBACK_ROOM_DATA).get(key) or {}


def get_room_ring_numbers() -> Dict[str, Dict[str, str]]:
    """
    Returns active room-to-ring mapping:
        {"201": {"male": "ZG 14.0 19 0419", "female": "ZG 14.0 20 0390"}, ...}
    """
    result = {}
    for r_num, birds in _ROOM_PROFILES.items():
        m_ring = birds.get("male", {}).get("ring_no", "None")
        f_ring = birds.get("female", {}).get("ring_no", "None")
        result[r_num] = {
            "male": m_ring if m_ring else "None",
            "female": f_ring if f_ring else "None",
        }
    return result


def reload_profiles() -> int:
    """
    Forces reloading of the Excel file into memory.
    Returns total rooms loaded.
    """
    global _ROOM_PROFILES, _RING_PROFILES
    _ROOM_PROFILES, _RING_PROFILES = _load_excel()
    return len(_ROOM_PROFILES)
