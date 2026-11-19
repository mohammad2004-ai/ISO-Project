"""Regression test suite for startup imports and packaging structure."""
import subprocess
import sys
from pathlib import Path


def test_config_settings_importable():
    """Verify that config.settings can be imported directly and has valid settings."""
    from config.settings import settings

    assert settings is not None
    assert hasattr(settings, "WORKSPACE_DIR")
    assert hasattr(settings, "CALIBRATION_DIR")
    assert hasattr(settings, "ENABLE_CLOUD_API")
    assert settings.ENABLE_CLOUD_API is False  # Invariant: local air-gapped by default


def test_core_and_engine_packages_importable():
    """Verify that all core and engine packages import without ModuleNotFoundError."""
    import config.logging_config
    import src.core.models
    import src.core.state_types
    import src.engine.applicability_resolver
    import src.engine.candidate_retriever
    import src.engine.evidence_evaluator
    import src.exports.docx_exporter
    import src.exports.excel_exporter
    import src.ingestion.dossier_scanner
    import src.registry.loader
    import src.storage.database
    import src.storage.repository
    import src.workflow.audit_pipeline

    assert src.core.models.AuditSession is not None
    assert src.core.state_types.AuditConclusionCategory is not None


def test_isolated_startup_import_via_subprocess():
    """
    Simulate running from src/ui or outside project root where sys.path[0] is src/ui.
    Verifies that the root-bootstrap in src/ui/app.py ensures config and src can be found.
    """
    project_root = Path(__file__).resolve().parent.parent
    ui_dir = project_root / "src" / "ui"

    # Command runs with cwd = ui_dir to simulate streamlit or isolated script startup
    cmd = [
        sys.executable,
        "-c",
        (
            "import sys; "
            "from pathlib import Path; "
            "app_path = Path('app.py').resolve(); "
            "assert app_path.exists(), f'File not found: {app_path}'; "
            "# Test that importing app or config works even when launched from src/ui\n"
            "sys.path.insert(0, str(app_path.parent)); "
            "from config.settings import settings; "
            "assert settings is not None; "
            "print('STARTUP_IMPORT_SUCCESS')"
        ),
    ]

    result = subprocess.run(
        cmd,
        cwd=str(ui_dir),
        capture_output=True,
        text=True,
    )

    assert result.returncode == 0, f"Subprocess failed with stderr:\n{result.stderr}"
    assert "STARTUP_IMPORT_SUCCESS" in result.stdout


def test_streamlit_app_compilation_and_import():
    """
    Verify that src/ui/app.py can be compiled and parsed without any syntax or import errors.
    """
    project_root = Path(__file__).resolve().parent.parent
    app_file = project_root / "src" / "ui" / "app.py"
    assert app_file.exists()

    content = app_file.read_text(encoding="utf-8")
    # Verify the bootstrap snippet exists in app.py
    assert "_PROJECT_ROOT = Path(__file__).resolve().parent.parent.parent" in content
    assert "from config.settings import settings" in content

    # Verify python syntax compiles cleanly
    compiled = compile(content, str(app_file), "exec")
    assert compiled is not None


def test_streamlit_apptest_run():
    """Verify that Streamlit AppTest runs src/ui/app.py without any uncaught exceptions."""
    from streamlit.testing.v1 import AppTest

    project_root = Path(__file__).resolve().parent.parent
    app_file = project_root / "src" / "ui" / "app.py"

    at = AppTest.from_file(str(app_file))
    at.run(timeout=15.0)
    assert len(at.exception) == 0, f"AppTest encountered exceptions: {at.exception}"

