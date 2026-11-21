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
from tests.synthetic_fixtures import (
    create_synthetic_calibration_dir,
    create_synthetic_reference_dossier,
    resolve_external_fixture_dir,
)


@pytest.fixture
def temp_db(tmp_path):
    """Provides a fresh isolated SQLite database for testing."""
    db_file = tmp_path / "test_zu_audit.db"
    manager = DatabaseManager(db_path=db_file)
    repo = AuditRepository(manager=manager)
    return manager, repo


@pytest.fixture
def reference_dir(tmp_path):
    """Creates an isolated deterministic synthetic reference dossier in tmp_path."""
    return create_synthetic_reference_dossier(tmp_path / "synthetic_reference_dossier")


@pytest.fixture
def calibration_dir(tmp_path):
    """Creates an isolated deterministic synthetic calibration directory with a raster PDF."""
    return create_synthetic_calibration_dir(tmp_path / "synthetic_calibration")


@pytest.fixture
def external_reference_dir():
    """Opt-in fixture for real external reference dossier verification (disabled by default)."""
    return resolve_external_fixture_dir("ZU_REFERENCE_DIR", settings.REFERENCE_DIR)


@pytest.fixture
def external_calibration_dir():
    """Opt-in fixture for real external scanned PDF calibration verification (disabled by default)."""
    return resolve_external_fixture_dir(
        "ZU_CALIBRATION_DIR",
        settings.CALIBRATION_DIR,
        required_extensions=(".pdf",),
    )
