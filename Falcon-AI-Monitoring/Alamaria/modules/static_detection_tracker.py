"""
Static Detection Tracker
========================

Prevents duplicate image saves when a detected object (e.g., Eggs, Falcons Together)
has NOT moved from its last known position.

Behaviour:
  - First detection at a new location → SAVE image + log normal detection.
  - Same object re-detected at the same location (within MOVE_THRESHOLD pixels)
    and the unattended interval has elapsed → LOG "Egg detected but unattended"
    (or the appropriate category message) WITHOUT saving a new image.
  - If the object genuinely moves, the position is reset and a fresh image is saved.

Usage in FalconDetector.save_annotated_image():
    tracker = StaticDetectionTracker()
    action = tracker.evaluate(category, cx, cy)
    if action == "SAVE":
        # save image and log normally
    elif action == "UNATTENDED":
        # log unattended message only (no save)
    # action == "SKIP" → too recent, do nothing
"""

import time
import logging
import math

logger = logging.getLogger(__name__)


# ── Tuneable parameters ────────────────────────────────────────────────────────
# How many pixels the centre of a bounding box must shift before the object
# is considered to have "moved" (reset the unattended timer).
MOVE_THRESHOLD_PX: int = 30

# How long (seconds) an object must stay at the same position before the
# "unattended" log message is written instead of saving a new image.
UNATTENDED_INTERVAL_SECS: float = 3600.0   # 1 hour

# How often (seconds) to write the "unattended" message while the object
# remains stationary (so the log doesn't flood — one message per interval).
UNATTENDED_LOG_COOLDOWN_SECS: float = 300.0  # every 5 minutes after the first hour

# How long (seconds) after a successful SAVE before another SAVE is allowed
# for the same category at the same position (prevents rapid bursts).
SAVE_COOLDOWN_SECS: float = 30.0
# ──────────────────────────────────────────────────────────────────────────────


# Human-readable messages per detection category
UNATTENDED_MESSAGES: dict = {
    "Eggs":              "Egg detected but unattended",
    "Falcons Together":  "Falcons together but unattended (no activity change)",
    "Falcon Moving":     "Falcon movement detected but position unchanged",
    "Falcon":            "Falcon detected but stationary",
    "Falcon Mating":     "Mating behaviour detected but position unchanged",
    "Falcon Eating":     "Falcon eating but position unchanged",
}
DEFAULT_UNATTENDED_MSG = "Object detected but unattended"


class _CategoryState:
    """Per-category state for a single camera / detector instance."""

    __slots__ = (
        "last_cx", "last_cy",       # last saved/logged centroid
        "first_seen_at",            # time.monotonic() when object first settled
        "last_save_at",             # time.monotonic() of the last image save
        "last_unattended_log_at",   # time.monotonic() of the last unattended log
    )

    def __init__(self):
        self.last_cx: float | None = None
        self.last_cy: float | None = None
        self.first_seen_at: float | None = None
        self.last_save_at: float | None = None
        self.last_unattended_log_at: float | None = None


class StaticDetectionTracker:
    """
    One instance should be created per FalconDetector (= per camera).
    Thread-safe for read-heavy use; uses a simple lock for state updates.
    """

    def __init__(
        self,
        move_threshold_px: int = MOVE_THRESHOLD_PX,
        unattended_interval_secs: float = UNATTENDED_INTERVAL_SECS,
        unattended_log_cooldown_secs: float = UNATTENDED_LOG_COOLDOWN_SECS,
        save_cooldown_secs: float = SAVE_COOLDOWN_SECS,
    ):
        self._move_threshold = move_threshold_px
        self._unattended_interval = unattended_interval_secs
        self._unattended_cooldown = unattended_log_cooldown_secs
        self._save_cooldown = save_cooldown_secs
        self._states: dict[str, _CategoryState] = {}

    # ── public ────────────────────────────────────────────────────────────────

    def evaluate(self, category: str, cx: float, cy: float) -> str:
        """
        Evaluate whether a new detection should be saved, logged as unattended,
        or skipped entirely.

        Parameters
        ----------
        category : str   Detection category (e.g. "Eggs", "Falcons Together")
        cx, cy   : float Centre-x and centre-y of the detection bounding box

        Returns
        -------
        "SAVE"       → Save image + log normally (object is new or has moved).
        "UNATTENDED" → Write unattended log only (object is stationary ≥ 1 h).
        "SKIP"       → Do nothing (cooldown not elapsed).
        """
        now = time.monotonic()
        state = self._states.setdefault(category, _CategoryState())

        # ── Has the object moved? ────────────────────────────────────────────
        moved = self._has_moved(state, cx, cy)

        if moved:
            # Reset state — treat as a brand-new detection
            self._reset(state, cx, cy, now)
            logger.debug(f"[StaticTracker] {category}: object moved → SAVE")
            return "SAVE"

        # ── Object has NOT moved ─────────────────────────────────────────────
        if state.first_seen_at is None:
            # First observation of this category (position not yet set)
            self._reset(state, cx, cy, now)
            logger.debug(f"[StaticTracker] {category}: first detection → SAVE")
            return "SAVE"

        elapsed = now - state.first_seen_at

        if elapsed < self._unattended_interval:
            # Within the unattended window — apply save-cooldown guard
            if state.last_save_at is None or (now - state.last_save_at) >= self._save_cooldown:
                state.last_save_at = now
                logger.debug(
                    f"[StaticTracker] {category}: same position, "
                    f"elapsed={elapsed:.0f}s < threshold → SAVE (cooldown ok)"
                )
                return "SAVE"
            # Save cooldown not elapsed
            logger.debug(f"[StaticTracker] {category}: save cooldown active → SKIP")
            return "SKIP"

        # ── Unattended threshold exceeded ─────────────────────────────────────
        can_log_unattended = (
            state.last_unattended_log_at is None
            or (now - state.last_unattended_log_at) >= self._unattended_cooldown
        )
        if can_log_unattended:
            state.last_unattended_log_at = now
            msg = UNATTENDED_MESSAGES.get(category, DEFAULT_UNATTENDED_MSG)
            logger.info(
                f"[StaticTracker] {category}: stationary for "
                f"{elapsed/3600:.1f}h → UNATTENDED — {msg}"
            )
            return "UNATTENDED"

        logger.debug(f"[StaticTracker] {category}: unattended cooldown active → SKIP")
        return "SKIP"

    def get_unattended_message(self, category: str) -> str:
        """Return the human-readable unattended message for a category."""
        return UNATTENDED_MESSAGES.get(category, DEFAULT_UNATTENDED_MSG)

    def reset_category(self, category: str) -> None:
        """Manually reset tracking state for a category (e.g. on stream reconnect)."""
        if category in self._states:
            del self._states[category]

    def reset_all(self) -> None:
        """Reset all tracking state (e.g. on stream reconnect)."""
        self._states.clear()

    # ── private ───────────────────────────────────────────────────────────────

    def _has_moved(self, state: _CategoryState, cx: float, cy: float) -> bool:
        if state.last_cx is None or state.last_cy is None:
            return False   # No reference point yet → treat as stationary
        dist = math.hypot(cx - state.last_cx, cy - state.last_cy)
        return dist > self._move_threshold

    def _reset(self, state: _CategoryState, cx: float, cy: float, now: float) -> None:
        state.last_cx = cx
        state.last_cy = cy
        state.first_seen_at = now
        state.last_save_at = now
        state.last_unattended_log_at = None
