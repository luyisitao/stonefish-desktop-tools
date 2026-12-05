from dataclasses import dataclass


SCAN_INTERVAL = 10.0
CAPTURE_SECONDS = 1.0
SAMPLE_INTERVAL = 0.12
MAX_SCAN_GAP = 1.5 * SCAN_INTERVAL


@dataclass(frozen=True)
class Presence:
    state: str
    remaining: float = 0.0
    can_lock: bool = False


class PresenceTracker:
    """Treat completed scans as evidence; intentional camera-off time is neutral."""

    def __init__(self):
        self.confirmed_person = False
        self.absent_since = None
        self.last_scan = None

    def update(self, evidence, started, delay):
        if self.last_scan is not None and started - self.last_scan > MAX_SCAN_GAP:
            self.absent_since = None
        self.last_scan = started
        if evidence is None:
            self.absent_since = None
            return Presence("unknown")
        if evidence:
            self.confirmed_person = True
            self.absent_since = None
            return Presence("present")
        if self.absent_since is None:
            self.absent_since = started
        if not self.confirmed_person:
            return Presence("absent")
        remaining = delay - (started - self.absent_since)
        if remaining > 0:
            return Presence("leaving", remaining)
        return Presence("absent", can_lock=True)


class ReturnTracker:
    def __init__(self):
        self.locked = None
        self.away = False

    def set_locked(self, locked, absent_when_locked=False):
        if locked is None:
            return
        if self.locked is not locked:
            self.away = bool(locked and absent_when_locked)
        self.locked = locked

    def update(self, evidence):
        if not self.locked or evidence is None:
            return False
        if evidence is False:
            self.away = True
            return False
        returned = self.away
        self.away = False
        return returned


class RestTimer:
    def __init__(self, duration=20 * 60):
        self.duration = duration
        self.elapsed = 0.0
        self.last_present = None

    def update(self, present, started):
        if present is not True:
            self.elapsed = 0.0
            self.last_present = None
            return False
        if self.last_present is not None:
            gap = started - self.last_present
            self.elapsed = self.elapsed + gap if 0 <= gap <= MAX_SCAN_GAP else 0.0
        self.last_present = started
        if self.elapsed < self.duration:
            return False
        self.elapsed = 0.0
        return True


def next_scan(started, now):
    """Hold the start-to-start interval and skip slots missed while suspended."""
    intervals = max(1, int((now - started) // SCAN_INTERVAL) + 1)
    return started + SCAN_INTERVAL * intervals
