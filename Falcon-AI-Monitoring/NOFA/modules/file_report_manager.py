"""
File Management & Reporting Engine for the Falcon Detection System.

Manages, writes, updates, and validates all summary files that reflect
real-time tracker and detection data for each monitored room.

Directory structure (under <base_dir>/summary/):
    room_{ROOM_ID}/
    ├── tracker_room_{ROOM_ID}.txt
    ├── detection_room_{ROOM_ID}.txt
    ├── Hourly/
    │   └── {DD-MM-YYYY}/
    │       └── room_{ROOM_ID}_report_{HH}AM_PM_{HH}AM_PM.txt
    └── Daily/
        └── room_{ROOM_ID}_daily_report_{DD-MM-YYYY}.txt

Public API
----------
    manager = FileReportManager(base_dir, room_ids)
    manager.initialize_directories()           # Part 1 — call on startup
    manager.update_tracker(room_id, data)      # Part 2 — overwrite tracker file
    manager.append_detection_event(room_id, event)  # Part 3 — append + recalc
    manager.write_hourly_report(...)           # Part 4 — end-of-hour snapshot
    manager.write_daily_report(room_id)        # Part 5 — midnight / on-demand
    manager.push_update(room_id, ...)          # Part 6 — synchronized update
"""

import os
import re
import shutil
import tempfile
import threading
from dataclasses import dataclass, field
from datetime import datetime
from pathlib import Path
from typing import List, Optional
import logging

logger = logging.getLogger(__name__)

# ─── DATA STRUCTURES ──────────────────────────────────────────────────────────

@dataclass
class BirdBehavior:
    """Behavior tracking data for one bird (Male or Female)."""
    resting_pct:      float = 0.0
    resting_duration: tuple = (0, 0)   # (minutes, seconds)
    moving_pct:       float = 0.0
    moving_duration:  tuple = (0, 0)
    flying_pct:       float = 0.0
    flying_duration:  tuple = (0, 0)
    eating_times:     List[str] = field(default_factory=list)  # ["HH:MM AM/PM", …]
    water_times:      List[str] = field(default_factory=list)


@dataclass
class TrackerData:
    """Complete tracker state snapshot for one room."""
    male:             BirdBehavior = field(default_factory=BirdBehavior)
    female:           BirdBehavior = field(default_factory=BirdBehavior)
    mating_times:     List[str]    = field(default_factory=list)
    parent_presence:  str          = "None"  # "Both"|"Male_Only"|"Female_Only"|"None"


@dataclass
class DetectionEvent:
    """A single detection event to log."""
    event_type:  str   # "EATING" | "MATING" | "TOGETHER" | "EGG"
    timestamp:   str   # "HH:MM:SS AM/PM"
    image_path:  str   # absolute path to saved image


# ─── MANAGER ──────────────────────────────────────────────────────────────────

class FileReportManager:
    """
    File Management & Reporting Engine — handles all Parts 1-7.

    Thread-safe: all write operations are protected by a reentrant lock and
    performed atomically (temp-file + rename) with one automatic retry.
    """

    VALID_EVENT_TYPES = frozenset({"EATING", "MATING", "TOGETHER", "EGG", "FLYING"})
    _SEP = "--------------------------------"

    def __init__(self, base_dir: str, room_ids: List) -> None:
        """
        Args:
            base_dir : Project root, e.g.
                       D:\\Ai Bot\\Falcon_Detection_System_2025-11-27 - Copy
            room_ids : Iterable of room identifiers, e.g. [201, 202] or ["201"]
        """
        self.base_dir    = Path(base_dir)
        self.summary_dir = self.base_dir / "summary"
        self.room_ids    = [str(r) for r in room_ids]
        self._lock       = threading.RLock()
        
        from modules.system_config import FALCON_ENABLE_REPORTS
        self.enabled = FALCON_ENABLE_REPORTS

    # =========================================================================
    # PART 1 — DIRECTORY INITIALIZATION & VALIDATION
    # =========================================================================

    def initialize_directories(self) -> None:
        """
        Check and create required directory structure for every active room.
        Must run before anything else (called once on system startup).
        """
        if not self.enabled:
            return

        all_exist = True

        for room_id in self.room_ids:
            room_dir   = self._room_dir(room_id)
            hourly_dir = room_dir / "Hourly"
            daily_dir  = room_dir / "Daily"
            tracker_f  = self._tracker_path(room_id)
            detect_f   = self._detection_path(room_id)

            for d in (self.summary_dir, room_dir, hourly_dir, daily_dir):
                if not d.exists():
                    d.mkdir(parents=True, exist_ok=True)
                    print(f"[INIT] Created: {d}")
                    all_exist = False

            if not tracker_f.exists():
                self._write_atomic(tracker_f, self._empty_tracker_template(room_id))
                print(f"[INIT] Created: {tracker_f}")
                all_exist = False

            if not detect_f.exists():
                self._write_atomic(detect_f, self._empty_detection_template(room_id))
                print(f"[INIT] Created: {detect_f}")
                all_exist = False
            else:
                # Repair stale detection files that were written with the old
                # 4-column SUMMARY format (pre-FLYING column).
                try:
                    content = detect_f.read_text(encoding="utf-8")
                    if "Flying:" not in content:
                        print(f"[INIT] Repairing stale detection file (missing Flying column): {detect_f}")
                        self._write_atomic(detect_f, self._empty_detection_template(room_id))
                        all_exist = False
                except Exception as exc:
                    logger.warning(f"[INIT] Could not inspect detection file {detect_f}: {exc}")

        if all_exist:
            print("[INIT] All directories validated OK")

    # =========================================================================
    # PART 2 — TRACKER FILE
    # =========================================================================

    def update_tracker(self, room_id: str, data: TrackerData) -> None:
        """Overwrite tracker_room_{ROOM_ID}.txt with the latest live state."""
        room_id = str(room_id)
        with self._lock:
            if not self.enabled:
                return
            self._safe_write(
                self._tracker_path(room_id),
                self._format_tracker(room_id, data),
                overwrite=True,
            )

    def _format_tracker(self, room_id: str, data: TrackerData) -> str:
        ts  = datetime.now().strftime("%d-%m-%Y %I:%M:%S %p")
        m   = data.male
        f   = data.female

        def _fmt(lst: List[str]) -> str:
            return ", ".join(lst) if lst else ""

        return (
            f"TRACKER | ROOM:{room_id} | {ts}\n"
            "\n"
            "Male:\n"
            f"Resting:{m.resting_pct:.0f}% ({m.resting_duration[0]}m,{m.resting_duration[1]:02d}s) | "
            f"Moving:{m.moving_pct:.0f}% ({m.moving_duration[0]}m,{m.moving_duration[1]:02d}s) | "
            f"Flying:{m.flying_pct:.0f}% ({m.flying_duration[0]}m,{m.flying_duration[1]:02d}s)\n"
            f"Eating:{len(m.eating_times)} [{_fmt(m.eating_times)}]\n"
            f"Water_Intake:{len(m.water_times)} [{_fmt(m.water_times)}]\n"
            "\n"
            "Female:\n"
            f"Resting:{f.resting_pct:.0f}% ({f.resting_duration[0]}m,{f.resting_duration[1]:02d}s) | "
            f"Moving:{f.moving_pct:.0f}% ({f.moving_duration[0]}m,{f.moving_duration[1]:02d}s) | "
            f"Flying:{f.flying_pct:.0f}% ({f.flying_duration[0]}m,{f.flying_duration[1]:02d}s)\n"
            f"Eating:{len(f.eating_times)} | [{_fmt(f.eating_times)}]\n"
            f"Water_Intake:{len(f.water_times)} | [{_fmt(f.water_times)}]\n"
            "\n"
            f"Mating:{len(data.mating_times)} | [{_fmt(data.mating_times)}]\n"
            "\n"
            f"Parent_Presence: {data.parent_presence}\n"
        )

    # =========================================================================
    # PART 3 — DETECTION FILE
    # =========================================================================

    def append_detection_event(self, room_id: str, event: DetectionEvent) -> None:
        """
        Append event to detection_room_{ROOM_ID}.txt and regenerate summary
        header to keep counts always accurate.
        """
        if not self.enabled:
            return

        room_id = str(room_id)
        path    = self._detection_path(room_id)

        events = self._load_detection_events(path)

        key = (event.event_type, event.timestamp, event.image_path)
        if key not in {(e.event_type, e.timestamp, e.image_path) for e in events}:
            events.append(event)

        self._safe_write(path, self._format_detection(room_id, events), overwrite=True)

    def _format_detection(self, room_id: str, events: List[DetectionEvent]) -> str:
        ts      = datetime.now().strftime("%d-%m-%Y %I:%M:%S %p")
        by_type = {"EATING": [], "MATING": [], "TOGETHER": [], "EGG": [], "FLYING": []}

        for e in events:
            t = e.event_type.upper()
            if t in by_type:
                by_type[t].append(e)

        lines = [
            f"DETECTION | ROOM:{room_id} | {ts}",
            "",
            "SUMMARY:",
            (f"Eating: {len(by_type['EATING'])} | Mating: {len(by_type['MATING'])} | "
             f"Together: {len(by_type['TOGETHER'])} | Eggs: {len(by_type['EGG'])} | Flying: {len(by_type['FLYING'])}"),
            "",
            self._SEP,
            "EVENT_TYPE | TIMESTAMP | IMAGE_PATH",
            "",
        ]

        for etype in ("EATING", "MATING", "TOGETHER", "EGG", "FLYING"):
            for e in by_type[etype]:
                lines.append(f"{e.event_type} | {e.timestamp} | {e.image_path}")
            if by_type[etype]:
                lines.append("")
            lines.append(self._SEP)
            lines.append("")

        return "\n".join(lines)

    def _load_detection_events(self, path: Path) -> List[DetectionEvent]:
        """Parse an existing detection file and return its events."""
        events: List[DetectionEvent] = []
        if not path.exists():
            return events
        try:
            with open(path, "r", encoding="utf-8") as fh:
                for line in fh:
                    parts = line.rstrip().split(" | ", 2)
                    if len(parts) == 3 and parts[0].strip().upper() in self.VALID_EVENT_TYPES:
                        events.append(DetectionEvent(
                            event_type=parts[0].strip().upper(),
                            timestamp=parts[1].strip(),
                            image_path=parts[2].strip(),
                        ))
        except Exception as exc:
            logger.error(f"[ERROR] Failed to read: {path} | Reason: {exc}")
        return events

    # =========================================================================
    # PART 4 — HOURLY REPORT
    # =========================================================================

    def write_hourly_report(
        self,
        room_id:      str,
        tracker_data: TrackerData,
        events:       List[DetectionEvent],
        hour_start:   Optional[datetime] = None,
    ) -> None:
        """
        Auto-generate / overwrite the hourly report for the given hour window.
        Triggered at end of each hour or when push_update() is called.
        """
        room_id = str(room_id)
        if hour_start is None:
            now        = datetime.now()
            hour_start = now.replace(minute=0, second=0, microsecond=0)

        date_str    = hour_start.strftime("%d-%m-%Y")
        start_label = hour_start.strftime("%I%p").lstrip("0")   # e.g. "2AM"
        end_h       = (hour_start.hour + 1) % 24
        end_dt      = hour_start.replace(hour=end_h)
        end_label   = end_dt.strftime("%I%p").lstrip("0")       # e.g. "3AM"

        with self._lock:
            if not self.enabled:
                return
            hourly_date_dir = self._room_dir(room_id) / "Hourly" / date_str
            hourly_date_dir.mkdir(parents=True, exist_ok=True)

            fname = f"room_{room_id}_report_{start_label}_{end_label}.txt"
            self._safe_write(
                hourly_date_dir / fname,
                self._format_hourly(room_id, tracker_data, events, hour_start, end_dt),
                overwrite=True,
            )

    def _format_hourly(
        self,
        room_id:    str,
        data:       TrackerData,
        events:     List[DetectionEvent],
        hour_start: datetime,
        hour_end:   datetime,
    ) -> str:
        ts        = datetime.now().strftime("%d-%m-%Y %I:%M:%S %p")
        win_start = hour_start.strftime("%I:%M %p")
        win_end   = hour_end.strftime("%I:%M %p")
        eq        = "=" * 60
        return (
            f"HOURLY REPORT | ROOM:{room_id} | {ts}\n"
            f"Window: {win_start} - {win_end}\n"
            "\n"
            f"{eq}\n"
            "TRACKER SNAPSHOT\n"
            f"{eq}\n"
            f"{self._format_tracker(room_id, data)}\n"
            f"{eq}\n"
            "DETECTION LOG\n"
            f"{eq}\n"
            f"{self._format_detection(room_id, events)}\n"
        )

    # =========================================================================
    # PART 5 — DAILY REPORT
    # =========================================================================

    def write_daily_report(
        self,
        room_id: str,
        date:    Optional[datetime] = None,
    ) -> None:
        """
        Generate / update the daily report by aggregating all hourly files.
        Triggered at midnight or on-demand.
        """
        room_id = str(room_id)
        if date is None:
            date = datetime.now()

        date_str  = date.strftime("%d-%m-%Y")
        daily_dir = self._room_dir(room_id) / "Daily"
        daily_dir.mkdir(parents=True, exist_ok=True)
        path = daily_dir / f"room_{room_id}_daily_report_{date_str}.txt"

        hourly_date_dir = self._room_dir(room_id) / "Hourly" / date_str
        all_events:    List[DetectionEvent] = []
        hourly_blocks: List[str]            = []

        if hourly_date_dir.exists():
            for hf in sorted(hourly_date_dir.iterdir()):
                if hf.is_file() and hf.suffix == ".txt":
                    try:
                        hourly_blocks.append(hf.read_text(encoding="utf-8"))
                        all_events.extend(self._load_detection_events(hf))
                    except Exception as exc:
                        logger.error(f"[ERROR] Failed to read hourly file: {hf} | Reason: {exc}")

        # Deduplicate while preserving order
        seen:         set                   = set()
        unique:       List[DetectionEvent]  = []
        for e in all_events:
            key = (e.event_type, e.timestamp, e.image_path)
            if key not in seen:
                seen.add(key)
                unique.append(e)

        by_type = {"EATING": [], "MATING": [], "TOGETHER": [], "EGG": [], "FLYING": []}
        for e in unique:
            if e.event_type in by_type:
                by_type[e.event_type].append(e)

        ts = datetime.now().strftime("%d-%m-%Y %I:%M:%S %p")
        eq = "=" * 60

        lines = [
            f"DAILY REPORT | ROOM:{room_id} | {ts}",
            f"Date: {date_str}",
            "",
            "SUMMARY:",
            (f"Eating: {len(by_type['EATING'])} | Mating: {len(by_type['MATING'])} | "
             f"Together: {len(by_type['TOGETHER'])} | Eggs: {len(by_type['EGG'])} | Flying: {len(by_type['FLYING'])}"),
            "",
            eq,
            "COMPLETE IMAGE LOG",
            eq,
            "",
        ]

        for etype in ("EATING", "MATING", "TOGETHER", "EGG", "FLYING"):
            evts = by_type[etype]
            if evts:
                lines.append(f"--- {etype} ({len(evts)}) ---")
                for e in evts:
                    lines.append(f"{e.event_type} | {e.timestamp} | {e.image_path}")
                lines.append("")

        if hourly_blocks:
            lines += [eq, "HOURLY BREAKDOWN", eq, ""]
            for block in hourly_blocks:
                lines.append(block)
                lines.append("-" * 60)

        self._safe_write(path, "\n".join(lines), overwrite=True)

    # =========================================================================
    # PART 6 — SYNCHRONIZED UPDATE
    # =========================================================================

    def push_update(
        self,
        room_id:         str,
        tracker_data:    Optional[TrackerData]    = None,
        detection_event: Optional[DetectionEvent] = None,
    ) -> None:
        """
        Master update entry-point — call every time the tracker or detection
        system pushes new data.  Updates all four files in order and validates.

        Order:
          1. tracker_room_{ID}.txt      (overwrite)
          2. detection_room_{ID}.txt    (append + recalc summary)
          3. Hourly file                (overwrite current window)
          4. Daily file                 (recalculate running totals)
          5. Validate counts consistency
        """
        room_id = str(room_id)
        now     = datetime.now()

        with self._lock:
            if not self.enabled:
                return
            if tracker_data is not None:
                self.update_tracker(room_id, tracker_data)

            if detection_event is not None:
                self.append_detection_event(room_id, detection_event)

            hour_start  = now.replace(minute=0, second=0, microsecond=0)
            hourly_evts = self._events_for_hour(room_id, hour_start)
            self.write_hourly_report(
                room_id,
                tracker_data or TrackerData(),
                hourly_evts,
                hour_start,
            )

            self.write_daily_report(room_id, now)

            self._validate_consistency(room_id)

    # =========================================================================
    # INTERNAL HELPERS
    # =========================================================================

    def _events_for_hour(
        self, room_id: str, hour_start: datetime
    ) -> List[DetectionEvent]:
        """Return detection events that fall within the given 1-hour window."""
        all_evts = self._load_detection_events(self._detection_path(room_id))
        filtered: List[DetectionEvent] = []
        for e in all_evts:
            try:
                et = datetime.strptime(e.timestamp, "%I:%M:%S %p").replace(
                    year=hour_start.year,
                    month=hour_start.month,
                    day=hour_start.day,
                )
                if hour_start.hour <= et.hour < hour_start.hour + 1:
                    filtered.append(e)
            except ValueError:
                filtered.append(e)
        return filtered

    def _validate_consistency(self, room_id: str) -> None:
        """Verify SUMMARY counts in detection file match actual event counts."""
        path = self._detection_path(room_id)
        if not path.exists():
            return
        events = self._load_detection_events(path)
        actual: dict = {"EATING": 0, "MATING": 0, "TOGETHER": 0, "EGG": 0, "FLYING": 0}
        for e in events:
            if e.event_type in actual:
                actual[e.event_type] += 1
        try:
            content = path.read_text(encoding="utf-8")
            m = re.search(
                r"Eating:\s*(\d+)\s*\|\s*Mating:\s*(\d+)\s*\|\s*Together:\s*(\d+)\s*\|\s*Eggs:\s*(\d+)\s*\|\s*Flying:\s*(\d+)",
                content,
            )
            if m:
                s = (int(m.group(1)), int(m.group(2)), int(m.group(3)), int(m.group(4)), int(m.group(5)))
                a = (actual["EATING"], actual["MATING"], actual["TOGETHER"], actual["EGG"], actual["FLYING"])
                if s != a:
                    logger.warning(
                        f"[WARN] Room {room_id} count mismatch — Summary:{s}  Actual:{a}"
                    )
                else:
                    logger.debug(f"[OK] Room {room_id} counts consistent {a}")
        except Exception as exc:
            logger.error(f"[ERROR] Validation failed room {room_id} | Reason: {exc}")

    def _room_dir(self, room_id: str) -> Path:
        return self.summary_dir / f"room_{room_id}"

    def _tracker_path(self, room_id: str) -> Path:
        return self._room_dir(room_id) / f"tracker_room_{room_id}.txt"

    def _detection_path(self, room_id: str) -> Path:
        return self._room_dir(room_id) / f"detection_room_{room_id}.txt"

    def _empty_tracker_template(self, room_id: str) -> str:
        return self._format_tracker(room_id, TrackerData())

    def _empty_detection_template(self, room_id: str) -> str:
        return self._format_detection(room_id, [])

    def _safe_write(self, path: Path, content: str, overwrite: bool = True) -> bool:
        """
        Atomic write: write to a temp file then rename over the target.
        Retries once on failure.  Returns True on success.
        """
        path = Path(path)
        path.parent.mkdir(parents=True, exist_ok=True)

        for attempt in range(2):
            tmp_path: Optional[Path] = None
            try:
                fd, tmp_str = tempfile.mkstemp(dir=path.parent, suffix=".tmp")
                tmp_path    = Path(tmp_str)
                with os.fdopen(fd, "w", encoding="utf-8") as fh:
                    fh.write(content)
                if path.exists() and not overwrite:
                    tmp_path.unlink(missing_ok=True)
                    return True
                print(f"[DEBUG] Writing to: {path}")
                shutil.move(str(tmp_path), str(path))
                return True
            except Exception as exc:
                if tmp_path and tmp_path.exists():
                    try:
                        tmp_path.unlink()
                    except Exception:
                        pass
                if attempt == 0:
                    logger.warning(
                        f"[WARN] Write attempt 1 failed: {path} — {exc}. Retrying…"
                    )
                else:
                    logger.error(f"[ERROR] Failed to write: {path} | Reason: {exc}")
        return False

    def _write_atomic(self, path: Path, content: str) -> None:
        self._safe_write(path, content, overwrite=True)
