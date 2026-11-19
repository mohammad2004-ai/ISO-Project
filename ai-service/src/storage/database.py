import sqlite3
from pathlib import Path
from typing import Optional, Union

from config.logging_config import logger
from config.settings import settings


class DatabaseManager:
    """Manages SQLite database connections with WAL mode and schema initialization."""

    def __init__(self, db_path: Optional[Union[str, Path]] = None):
        self.db_path = Path(db_path or settings.DATABASE_PATH)
        # Ensure parent directory exists
        self.db_path.parent.mkdir(parents=True, exist_ok=True)
        self.init_database()

    def get_connection(self) -> sqlite3.Connection:
        """Returns an active SQLite connection with foreign keys and WAL mode configured."""
        conn = sqlite3.connect(str(self.db_path))
        conn.row_factory = sqlite3.Row
        conn.execute("PRAGMA foreign_keys = ON;")
        if settings.SQLITE_WAL_MODE:
            conn.execute("PRAGMA journal_mode = WAL;")
        return conn

    def init_database(self) -> None:
        """Executes schema.sql to ensure all tables and indices exist."""
        schema_path = Path(__file__).parent / "schema.sql"
        if not schema_path.is_file():
            logger.error(f"Schema file not found at {schema_path}")
            return

        with open(schema_path, "r", encoding="utf-8") as f:
            ddl = f.read()

        with self.get_connection() as conn:
            conn.executescript(ddl)
            conn.commit()
        logger.info(f"Database initialized successfully at {self.db_path}")


# Global database manager instance
db_manager = DatabaseManager()
