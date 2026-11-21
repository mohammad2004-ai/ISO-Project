"""Thread-safe cooperative cancellation and persistence-state tracking for R06-03."""
from datetime import datetime, timezone
import threading
import time
from typing import List, Optional


class AnalysisCancelledError(Exception):
    """Raised when an in-flight AI analysis is cooperatively cancelled."""

    def __init__(
        self,
        reason: str = "cancelled",
        correlation_id: str = "",
        session_id: str = "",
    ):
        self.reason = reason
        self.correlation_id = correlation_id
        self.session_id = session_id
        super().__init__(
            f"AI analysis cancelled (reason={reason}, corr={correlation_id}, session={session_id})."
        )


class CancellationContext:
    """Per-request cooperative cancellation and monotonic lifecycle tracker.

    Execution/cancellation state (`state`) and durable persistence outcome
    (`persistence_outcome`) are tracked separately:
      - `state`: ACTIVE -> CANCELLED | FAILED | COMMITTING -> COMPLETED | FAILED
      - `persistence_outcome`: NOT_ATTEMPTED | NOT_REQUESTED | COMMITTED | FAILED | ABORTED_BY_CANCELLATION
    """

    def __init__(
        self,
        *,
        correlation_id: str = "",
        session_id: str = "",
        deadline_monotonic: Optional[float] = None,
    ):
        self.correlation_id = correlation_id
        self.session_id = session_id
        self.deadline_monotonic = deadline_monotonic
        self.cancel_event = threading.Event()
        self._lock = threading.Lock()
        self._state = "ACTIVE"
        self._persistence_outcome = "NOT_ATTEMPTED"
        self._reason: Optional[str] = None
        self._cancelled_at_utc: Optional[datetime] = None
        self.cleanup_succeeded: Optional[bool] = None
        self.cleanup_errors: List[str] = []

    @property
    def state(self) -> str:
        with self._lock:
            return self._state

    @property
    def persistence_outcome(self) -> str:
        with self._lock:
            return self._persistence_outcome

    @property
    def reason(self) -> Optional[str]:
        with self._lock:
            return self._reason

    @property
    def cancelled_at_utc(self) -> Optional[datetime]:
        with self._lock:
            return self._cancelled_at_utc

    def cancel(self, reason: str = "cancelled") -> bool:
        """Idempotently transitions ACTIVE -> CANCELLED. Never overwrites COMMITTING/COMPLETED/FAILED."""
        with self._lock:
            if self._state != "ACTIVE":
                return False
            self._state = "CANCELLED"
            self._persistence_outcome = "ABORTED_BY_CANCELLATION"
            self._reason = reason
            self._cancelled_at_utc = datetime.now(timezone.utc)
            self.cancel_event.set()
            return True

    def is_cancelled(self) -> bool:
        with self._lock:
            if self._state == "CANCELLED":
                return True
            if (
                self._state == "ACTIVE"
                and self.deadline_monotonic is not None
                and time.monotonic() >= self.deadline_monotonic
            ):
                self._state = "CANCELLED"
                self._persistence_outcome = "ABORTED_BY_CANCELLATION"
                self._reason = "request_timeout"
                self._cancelled_at_utc = datetime.now(timezone.utc)
                self.cancel_event.set()
                return True
            return False

    def raise_if_cancelled(self) -> None:
        if self.is_cancelled():
            raise AnalysisCancelledError(
                reason=self.reason or "cancelled",
                correlation_id=self.correlation_id,
                session_id=self.session_id,
            )

    def try_begin_commit(self) -> bool:
        """Transitions ACTIVE -> COMMITTING if not cancelled/expired; returns False if cancelled."""
        with self._lock:
            if self._state == "ACTIVE" and self.deadline_monotonic is not None and time.monotonic() >= self.deadline_monotonic:
                self._state = "CANCELLED"
                self._persistence_outcome = "ABORTED_BY_CANCELLATION"
                self._reason = "request_timeout"
                self._cancelled_at_utc = datetime.now(timezone.utc)
                self.cancel_event.set()
                return False
            if self._state != "ACTIVE":
                return False
            self._state = "COMMITTING"
            return True

    def mark_committed(self, *, persisted: bool) -> None:
        """Transitions COMMITTING -> COMPLETED with explicit persistence outcome."""
        with self._lock:
            if self._state == "COMMITTING":
                self._state = "COMPLETED"
                self._persistence_outcome = "COMMITTED" if persisted else "NOT_REQUESTED"

    def mark_failed(self, *, during_persistence: bool) -> None:
        """Transitions ACTIVE/COMMITTING -> FAILED; keeps pre-persistence failures distinct."""
        with self._lock:
            if self._state in ("ACTIVE", "COMMITTING"):
                self._state = "FAILED"
                self._persistence_outcome = "FAILED" if during_persistence else "NOT_ATTEMPTED"

    def record_cleanup(self, succeeded: bool, errors: Optional[List[str]] = None) -> None:
        """Records checkpoint cleanup outcome without altering terminal execution state."""
        with self._lock:
            self.cleanup_succeeded = succeeded
            self.cleanup_errors = list(errors or [])
