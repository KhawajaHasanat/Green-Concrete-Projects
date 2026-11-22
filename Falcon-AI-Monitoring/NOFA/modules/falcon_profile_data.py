"""
falcon_profile_data.py
======================
Dedicated module for Falcon Profile data ingestion.

Reads profile data from:
    <project_root>/Falcon Profile.xlsx

Uses only Python stdlib (zipfile + xml.etree.ElementTree) — zero new
pip dependencies required.

Lookup key: RingNo (case-insensitive, whitespace-stripped).

Public API
----------
    get_falcon_profile(ring_no: str) -> dict
        Returns:
            {
                "breed":    str,
                "origin":   str,
                "farm":     str,
                "specie":   str,   # full scientific name, e.g. "FALCO CHERRUG"
                "location": str,
            }
        Never raises — returns {} if not found.

Fallback
--------
    If the Excel file is missing or fails to parse, FALLBACK_PROFILES
    (hardcoded from verified Excel data for rooms 201-210) is used
    transparently. The dashboard never breaks.
"""

import os
import re
import zipfile
import xml.etree.ElementTree as ET
import logging
from typing import Dict

logger = logging.getLogger(__name__)

# ── Locate Excel file relative to this module ─────────────────────────────────
_MODULE_DIR  = os.path.dirname(os.path.abspath(__file__))
_PROJECT_ROOT = os.path.dirname(_MODULE_DIR)
_DATA_XLSX    = os.path.join(_PROJECT_ROOT, "data", "Falcon Profile.xlsx")
_XLSX_PATH    = _DATA_XLSX if os.path.isfile(_DATA_XLSX) else os.path.join(_PROJECT_ROOT, "Falcon Profile.xlsx")


# ══════════════════════════════════════════════════════════════════════════════
# FALLBACK DATA  (verified against Excel on 2026-08-27 — 1,428 records)
# Key = RingNo UPPERCASE stripped
# ══════════════════════════════════════════════════════════════════════════════

FALLBACK_PROFILES: Dict[str, dict] = {
    # ── Room 201 ──────────────────────────────────────────────────────────────
    "ZG 14.0 20 0390": {
        "breed": "Saker", "origin": "GERMANY", "farm": "—",
        "specie": "FALCO CHERRUG", "location": "UAE",
    },
    "ZG 14.0 19 0419": {
        "breed": "Saker", "origin": "GERMANY", "farm": "—",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    # ── Room 202 ──────────────────────────────────────────────────────────────
    "12415 UAEG": {
        "breed": "Saker", "origin": "UAE", "farm": "FALCON CENTER",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    "13508 UAE": {
        "breed": "Saker", "origin": "UAE", "farm": "BINJARRA FALCONS",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    # ── Room 203 ──────────────────────────────────────────────────────────────
    "12409 UAEG": {
        "breed": "Peregrine", "origin": "UAE", "farm": "NAD AL SHIBA",
        "specie": "FALCO PEREGRINES", "location": "Alamaria",
    },
    # Room 203 male has no ring — handled by get_falcon_profile() returning {}
    # ── Room 204 ──────────────────────────────────────────────────────────────
    "12411 UAEG": {
        "breed": "Saker", "origin": "UAE", "farm": "—",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    "FALCON CENTER 24 1814 WN2": {
        "breed": "Saker", "origin": "GERMANY", "farm": "FALCON CENTER",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    # ── Room 205 ──────────────────────────────────────────────────────────────
    "13441 UAEG": {
        "breed": "Saker", "origin": "UAE", "farm": "BINJARRA FALCONS",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    "12416 UAEG": {
        "breed": "Saker", "origin": "UAE", "farm": "FALCON CENTER",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    # ── Room 206 ──────────────────────────────────────────────────────────────
    "13466 UAEG": {
        "breed": "Saker", "origin": "UAE", "farm": "BINJARRA FALCONS",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    "12385 UAEG": {
        "breed": "Saker", "origin": "UAE", "farm": "BINJARRA W",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    # ── Room 207 ──────────────────────────────────────────────────────────────
    "12402 UAEG": {
        "breed": "Saker", "origin": "UAE", "farm": "RO FALCONS",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    "12398 UAEG": {
        "breed": "Saker", "origin": "UAE", "farm": "FALCON CENTER",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    # ── Room 208 ──────────────────────────────────────────────────────────────
    "12382 UAEG": {
        "breed": "Saker", "origin": "UAE", "farm": "ECWP",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    "12417 UAEG": {
        "breed": "Saker", "origin": "UAE", "farm": "FALCON CENTER",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    # ── Room 209 ──────────────────────────────────────────────────────────────
    "RX089186": {
        "breed": "Gyr", "origin": "USA", "farm": "MOGLICH",
        "specie": "FALCO RUSTICOLUS", "location": "Alamaria",
    },
    "5731 UAEG": {
        "breed": "Gyr", "origin": "UAE", "farm": "PRO FALCONS",
        "specie": "FALCO RUSTICOLUS", "location": "Alamaria",
    },
    # ── Room 210 ──────────────────────────────────────────────────────────────
    "RUPF 23 73": {
        "breed": "Saker", "origin": "RUSSIA", "farm": "PETER",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
    "RUPF 23 76": {
        "breed": "Saker", "origin": "RUSSIA", "farm": "PETER",
        "specie": "FALCO CHERRUG", "location": "Alamaria",
    },
}


# ══════════════════════════════════════════════════════════════════════════════
# EXCEL PARSER  (stdlib only — no pandas / openpyxl required)
# ══════════════════════════════════════════════════════════════════════════════

def _load_excel() -> Dict[str, dict]:
    """
    Parse Falcon Profile.xlsx and return ring_no(upper) → profile dict.
    Returns empty dict on any failure (fallback takes over).
    """
    if not os.path.exists(_XLSX_PATH):
        logger.warning("falcon_profile_data: %s not found — using fallback.", _XLSX_PATH)
        return {}

    try:
        ns = {"ns": "http://schemas.openxmlformats.org/spreadsheetml/2006/main"}

        with zipfile.ZipFile(_XLSX_PATH) as z:
            # Shared string table
            ss_root = ET.fromstring(z.read("xl/sharedStrings.xml").decode("utf-8"))
            strings = [
                "".join((t.text or "") for t in si.findall(".//ns:t", ns))
                for si in ss_root.findall("ns:si", ns)
            ]

            # First worksheet
            sh_root = ET.fromstring(z.read("xl/worksheets/sheet1.xml").decode("utf-8"))

        def _cval(cell_elem) -> str:
            t = cell_elem.get("t", "")
            v = cell_elem.find("ns:v", ns)
            if v is None or v.text is None:
                return ""
            return strings[int(v.text)] if t == "s" else v.text

        def _cidx(col_letters: str) -> int:
            idx = 0
            for ch in col_letters:
                idx = idx * 26 + (ord(ch) - 64)
            return idx - 1

        all_rows = sh_root.findall(".//ns:row", ns)
        if not all_rows:
            return {}

        # Build column-name → index map from header row
        hdr: Dict[int, str] = {}
        for c in all_rows[0].findall("ns:c", ns):
            m = re.match(r"([A-Z]+)", c.get("r", ""))
            if m:
                hdr[_cidx(m.group(1))] = _cval(c)

        want = {"RingNo", "Breed", "Origin", "Farm", "Specie", "Location"}
        kcols = {v: k for k, v in hdr.items() if v in want}

        result: Dict[str, dict] = {}
        for row in all_rows[1:]:
            rd: Dict[int, str] = {}
            for c in row.findall("ns:c", ns):
                m = re.match(r"([A-Z]+)", c.get("r", ""))
                if m:
                    rd[_cidx(m.group(1))] = _cval(c)

            ring = rd.get(kcols.get("RingNo", -1), "").strip()
            if not ring:
                continue

            farm = rd.get(kcols.get("Farm", -1), "").strip()
            if not farm or farm.upper() == "NULL":
                farm = "—"

            result[ring.upper()] = {
                "breed":    rd.get(kcols.get("Breed",    -1), "").strip(),
                "origin":   rd.get(kcols.get("Origin",   -1), "").strip(),
                "farm":     farm,
                "specie":   rd.get(kcols.get("Specie",   -1), "").strip(),
                "location": rd.get(kcols.get("Location", -1), "").strip(),
            }

        logger.info("falcon_profile_data: loaded %d ring records from Excel.", len(result))
        return result

    except Exception as exc:
        logger.warning("falcon_profile_data: Excel parse failed (%s) — using fallback.", exc)
        return {}


# ── Load once at module import ────────────────────────────────────────────────
_EXCEL_PROFILES: Dict[str, dict] = _load_excel()


# ══════════════════════════════════════════════════════════════════════════════
# PUBLIC API
# ══════════════════════════════════════════════════════════════════════════════

def get_falcon_profile(ring_no: str) -> dict:
    """
    Return profile dict for a given ring number.

    Lookup order:
        1. Live Excel data (loaded at import)
        2. Hardcoded FALLBACK_PROFILES

    Returns {} if the ring is not found in either source.
    Never raises an exception.

    Args:
        ring_no: Ring number string as stored in ROOM_RING_NUMBERS
                 (e.g. "12416 UAEG", "RUPF 23 76").

    Returns:
        dict with keys: breed, origin, farm, specie, location
    """
    key = ring_no.strip().upper()
    if not key or key in ("NONE", "---", "N/A", ""):
        return {}
    return _EXCEL_PROFILES.get(key) or FALLBACK_PROFILES.get(key) or {}


def reload_profiles() -> int:
    """
    Force-reload the Excel file (e.g. after the file is updated at runtime).
    Returns the number of records loaded.
    """
    global _EXCEL_PROFILES
    _EXCEL_PROFILES = _load_excel()
    return len(_EXCEL_PROFILES)
