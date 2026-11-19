import os
import sys
from pathlib import Path
import pytest

# Ensure project root is on sys.path
PROJECT_ROOT = Path(__file__).parent.parent.resolve()
if str(PROJECT_ROOT) not in sys.path:
    sys.path.insert(0, str(PROJECT_ROOT))

from config.settings import settings
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


@pytest.fixture
def temp_db(tmp_path):
    """Provides a fresh isolated SQLite database for testing."""
    db_file = tmp_path / "test_zu_audit.db"
    manager = DatabaseManager(db_path=db_file)
    repo = AuditRepository(manager=manager)
    return manager, repo


@pytest.fixture
def reference_dir():
    """Returns the path to the workspace reference files directory."""
    return settings.REFERENCE_DIR


@pytest.fixture
def calibration_dir():
    """Returns the path to the external calibration files directory."""
    return settings.CALIBRATION_DIR
