from contextlib import closing
import sqlite3
from pathlib import Path
from typing import Optional, Union

from config.logging_config import logger
from config.settings import settings

DEFAULT_SQLITE_BUSY_TIMEOUT_MS = 10000


def configure_sqlite_wal_connection(
    conn: sqlite3.Connection,
    *,
    busy_timeout_ms: int = DEFAULT_SQLITE_BUSY_TIMEOUT_MS,
    enable_foreign_keys: bool = False,
    ensure_wal: bool = False,
    db_label: str = "SQLite database",
) -> None:
    """Applies connection-local SQLite PRAGMAs and optionally initializes/verifies WAL mode."""
    timeout_ms = int(busy_timeout_ms)
    if timeout_ms < 0:
        raise ValueError(f"Invalid busy_timeout_ms={busy_timeout_ms!r}: must be >= 0.")

    if enable_foreign_keys:
        conn.execute("PRAGMA foreign_keys = ON;")

    conn.execute(f"PRAGMA busy_timeout = {timeout_ms};")

    if ensure_wal:
        mode_row = conn.execute("PRAGMA journal_mode;").fetchone()
        current_mode = str(mode_row[0]).lower() if mode_row and mode_row[0] is not None else ""
        if current_mode != "wal":
            res_row = conn.execute("PRAGMA journal_mode = WAL;").fetchone()
            resulting_mode = str(res_row[0]).lower() if res_row and res_row[0] is not None else ""
        else:
            resulting_mode = current_mode
        if resulting_mode != "wal":
            raise sqlite3.OperationalError(
                f"Failed to enable SQLite WAL mode on {db_label}: expected 'wal', got {resulting_mode!r}."
            )

    conn.execute("PRAGMA busy_timeout = {0};".format(timeout_ms))
    conn.execute("PRAGMA synchronous = NORMAL;")


class DatabaseManager:
    """Manages SQLite database connections with controlled WAL initialization and schema setup."""

    def __init__(
        self,
        db_path: Optional[Union[str, Path]] = None,
        *,
        busy_timeout_ms: int = DEFAULT_SQLITE_BUSY_TIMEOUT_MS,
    ):
        self.db_path = Path(db_path or settings.DATABASE_PATH)
        timeout_ms = int(busy_timeout_ms)
        if timeout_ms < 0:
            raise ValueError(f"Invalid busy_timeout_ms={busy_timeout_ms!r}: must be >= 0.")
        self.busy_timeout_ms = timeout_ms
        # Ensure parent directory exists
        self.db_path.parent.mkdir(parents=True, exist_ok=True)
        self.init_database()

    def _open_raw_connection(self) -> sqlite3.Connection:
        conn = sqlite3.connect(
            str(self.db_path),
            timeout=max(0.001, self.busy_timeout_ms / 1000.0),
        )
        conn.row_factory = sqlite3.Row
        return conn

    def get_connection(self) -> sqlite3.Connection:
        """Returns an active SQLite connection with foreign_keys, busy_timeout, and synchronous=NORMAL."""
        conn = self._open_raw_connection()
        try:
            configure_sqlite_wal_connection(
                conn,
                busy_timeout_ms=self.busy_timeout_ms,
                enable_foreign_keys=True,
                ensure_wal=False,
                db_label=str(self.db_path),
            )
        except Exception:
            conn.close()
            raise
        return conn

    def init_database(self) -> None:
        """Initializes WAL mode (only if not already enabled) and executes schema.sql."""
        schema_path = Path(__file__).parent / "schema.sql"
        if not schema_path.is_file():
            logger.error(f"Schema file not found at {schema_path}")
            return

        with open(schema_path, "r", encoding="utf-8") as f:
            ddl = f.read()

        with closing(self._open_raw_connection()) as conn:
            configure_sqlite_wal_connection(
                conn,
                busy_timeout_ms=self.busy_timeout_ms,
                enable_foreign_keys=True,
                ensure_wal=True,
                db_label=str(self.db_path),
            )
            conn.executescript(ddl)
            conn.commit()
        logger.info(f"Database initialized successfully at {self.db_path}")


# Global database manager instance
db_manager = DatabaseManager()
