# Python Test Suite Independence Architecture & Reproduction Guide

- **Fixture Module:** [`ai-service/tests/synthetic_fixtures.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/tests/synthetic_fixtures.py)
- **Pytest Fixtures:** [`ai-service/tests/conftest.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/tests/conftest.py)
- **Pytest Configuration:** [`ai-service/pyproject.toml`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/pyproject.toml)
- **Opt-In External Probes:** [`ai-service/tests/test_external_reference_corpus.py`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/tests/test_external_reference_corpus.py)

---

## 1. Synthetic Fixture Architecture & Temporary-Directory Isolation

1. **`tmp_path`-Scoped Per-Test Generation:** Both `reference_dir(tmp_path)` and `calibration_dir(tmp_path)` write strictly into pytest-managed `tmp_path` subdirectories (`tmp_path / "synthetic_reference_dossier"` and `tmp_path / "synthetic_calibration"`), leaving zero files in the git working tree, developer Desktop/Downloads, or runtime storage.
2. **Explicit Synthetic Identification & Reference Criterion Preservation:** Synthetic documents and fixture datasets are explicitly identified as synthetic, and watermarks (`[SYNTHETIC_TEST_FIXTURE]`, `"تجريبي"`, `"اصطناعي"`) are applied to representative generated content (including header metadata tables, introductory paragraphs, PDF text streams, CSV rows, and lock file placeholders). For the synthetic `ZU-CHK-COLLEGE-2026` checklist fixture, reference checklist criteria (`item_code`, `criteria_text_verbatim`, and `clause_reference`) are deliberately preserved verbatim from the committed YAML definition (`data_definitions/checklists/checklist_colleges_2026.yaml`) to maintain meaningful parsing and extraction assertions; preserving these committed reference strings does not make the generated DOCX an institutional document. Zero confidential university documents or production records are used.
3. **Representative Multi-Role Dossier Composition (`create_synthetic_reference_dossier`):**
   - `1` synthetic `~$` MS Office lock file (filtered out by `scan_and_ingest_directory`, rejected with `OfficeLockFileIgnoredError` by `parse_docx_file`).
   - `2` structured checklist `.docx` files (`CHECKLIST`), including a 2-table `ZU-CHK-COLLEGE-2026` workbook generated from committed YAML criteria in [`data_definitions/checklists/checklist_colleges_2026.yaml`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/data_definitions/checklists/checklist_colleges_2026.yaml).
   - `2` native searchable `.pdf` files (`REFERENCE_STANDARD`, `INSTRUCTION_MANUAL`) created with `pymupdf` (`deflate=True`).
   - `1` historical audit report `.pdf` (`AUDIT_REPORT`).
   - `1` website evaluation `.docx` (`WEBSITE_EVALUATION`).
   - `1` image-only raster `.pdf` (`OCR_REQUIRED`, created via `pymupdf.Pixmap` + `page.insert_image`, zero text operators).
   - `1` CSV metric file.
   - `9` synthetic operational evidence `.docx` files (`AUDIT_EVIDENCE`), bringing total valid ingested documents to **`17`** (`18` filesystem entries minus `1` `~$` lock file) and extracted locators to **`> 300`** spanning both tables and paragraphs.
4. **No Production Code Modified:** Application configuration (`config/settings.py`) and runtime document parsers/agents remain untouched. `test_calibration_dir_no_hardcoded_user_downloads` continues asserting workspace-relative defaults in `Settings`.

---

## 2. Pytest Markers & Opt-In External Fixture Contract

[`ai-service/pyproject.toml`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/pyproject.toml) registers the `external_fixtures` marker and excludes it by default:

```toml
[tool.pytest.ini_options]
testpaths = ["tests"]
python_files = ["test_*.py"]
addopts = ["-v", "-m", "not external_fixtures"]
markers = [
    "external_fixtures: Opt-in integration tests requiring external institutional reference or calibration files (set ZU_EXTERNAL_FIXTURES_ENABLED=true and ZU_REFERENCE_DIR / ZU_CALIBRATION_DIR).",
]
```

[`resolve_external_fixture_dir`](file:///c:/Users/moham/Desktop/ISO%20Frontend/ai-service/tests/synthetic_fixtures.py) enforces three fail-safe rules:

1. If `ZU_EXTERNAL_FIXTURES_ENABLED` is not set to `1|true|yes|on`, calls `pytest.skip(...)` with exact activation instructions.
2. If enabled, resolves `ZU_REFERENCE_DIR` / `ZU_CALIBRATION_DIR` (or `settings.REFERENCE_DIR` / `settings.CALIBRATION_DIR`). If the path does not exist, calls `pytest.skip(...)` reporting the exact missing path.
3. If enabled and the directory exists, asserts that non-lock files matching the required extensions (`.pdf`, `.docx`) are present before running corpus assertions.

---

## 3. Exact Commands to Reproduce Locally

From `ai-service/` using the project `.venv` Python interpreter:

```powershell
# 1. Default offline suite (Ollama stopped; excludes @pytest.mark.external_fixtures via pyproject.toml)
python.exe -m pytest -v

# 2. Targeted run of all remediated modules
python.exe -m pytest -v tests/test_ocr_classifier.py tests/test_pdf_parser.py tests/test_docx_parser.py tests/test_dossier_scanner.py tests/test_audit_pipeline.py tests/test_langgraph_multi_agent.py tests/test_multi_agent_system.py tests/test_external_reference_corpus.py

# 3. Verify opt-in external fixture tests skip cleanly when absent or disabled
python.exe -m pytest -v -m external_fixtures
$env:ZU_EXTERNAL_FIXTURES_ENABLED="true"; python.exe -m pytest -v -m external_fixtures; Remove-Item Env:ZU_EXTERNAL_FIXTURES_ENABLED

# 4. Run live Ollama (qwen3:4b-instruct) tests separately
python.exe run_live_ollama_pytest.py
```
