"""Deterministic tests for R06-04: Bounded Document Extraction Governance."""
import base64
import builtins
import hashlib
import io
import sqlite3
import tempfile
import zipfile
from pathlib import Path

import docx
import httpx
import pymupdf
import pytest
from fastapi.testclient import TestClient
from langgraph.checkpoint.sqlite import SqliteSaver

from config.settings import ConfigurationError, Settings, settings, validate_startup_configuration
from src.agents.orchestrator import LeadOrchestratorAgent
from src.api.server import (
    EvidenceInputPayload,
    SERVICE_TOKEN_HEADER,
    _build_manifest_and_locators,
    _decode_and_extract_evidence_bytes,
    create_app,
)
from src.core.cancellation import AnalysisCancelledError, CancellationContext
from src.core.exceptions import (
    DocumentIdentityConflictError,
    ExtractionLimitExceededError,
    IngestionError,
)
from src.core.extraction_limits import ExtractionLimits
from src.core.state_types import IntakeExtractionStatus
from src.ingestion.docx_parser import parse_docx_file
from src.ingestion.ocr_classifier import classify_pdf_text_capability
from src.ingestion.pdf_parser import parse_pdf_file
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository

TEST_TOKEN = "r06-04-extraction-governance-token"
AUTH_HEADERS = {SERVICE_TOKEN_HEADER: TEST_TOKEN}


def _make_pdf_bytes(pages: int, *, lines_per_page: int = 1, scanned: bool = False) -> bytes:
    doc = pymupdf.open()
    for p in range(pages):
        page = doc.new_page()
        if scanned:
            # 1x1 tiny pixmap without text
            pix = pymupdf.Pixmap(pymupdf.csRGB, pymupdf.IRect(0, 0, 2, 2), False)
            pix.clear_with(240)
            page.insert_image(pymupdf.Rect(10, 10, 50, 50), pixmap=pix)
        else:
            for i in range(lines_per_page):
                page.insert_text(
                    (72, 72 + i * 24),
                    f"Page {p + 1} line {i + 1}: Health Center ISO 21001 compliance evidence.",
                )
    raw = doc.tobytes()
    doc.close()
    return raw


def _make_docx_bytes(
    tmp_path: Path,
    name: str = "sample.docx",
    *,
    paragraphs: tuple[str, ...] = ("Approved infection control protocol.",),
    rows: int = 0,
    cols: int = 0,
    merge_first_row: bool = False,
) -> bytes:
    p = tmp_path / name
    doc = docx.Document()
    for txt in paragraphs:
        doc.add_paragraph(txt)
    if rows > 0 and cols > 0:
        tbl = doc.add_table(rows=rows, cols=cols)
        for r in range(rows):
            for c in range(cols):
                tbl.cell(r, c).text = f"Cell R{r}C{c}"
        if merge_first_row and cols >= 2:
            tbl.cell(0, 0).merge(tbl.cell(0, 1))
            tbl.cell(0, 0).text = "Merged header cell"
    doc.save(str(p))
    return p.read_bytes()


def _repack_docx_with_entries(
    base_docx: bytes,
    target_path: Path,
    extra_entries: dict[str, bytes] | None = None,
    *,
    compress_type: int = zipfile.ZIP_DEFLATED,
    force_zip64: bool = False,
) -> None:
    with zipfile.ZipFile(io.BytesIO(base_docx), "r") as src:
        with zipfile.ZipFile(target_path, "w", compression=compress_type) as dst:
            for item in src.infolist():
                payload = src.read(item.filename)
                zi = zipfile.ZipInfo(item.filename, date_time=item.date_time)
                zi.compress_type = compress_type
                dst.writestr(zi, payload, compress_type=compress_type)
            for name, payload in (extra_entries or {}).items():
                zi = zipfile.ZipInfo(name)
                zi.compress_type = compress_type
                if force_zip64:
                    with dst.open(zi, "w", force_zip64=True) as mf:
                        mf.write(payload)
                else:
                    dst.writestr(zi, payload, compress_type=compress_type)


def _ev_b64(doc_id: str, filename: str, raw: bytes, mime: str | None = None) -> EvidenceInputPayload:
    return EvidenceInputPayload(
        document_id=doc_id,
        original_filename=filename,
        sha256_hash=hashlib.sha256(raw).hexdigest(),
        content_base64=base64.b64encode(raw).decode("ascii"),
        mime_type=mime,
    )


def _build_app(tmp_path: Path, *, cfg_updates: dict | None = None):
    db_path = tmp_path / "r0604_repo.db"
    cp_path = tmp_path / "r0604_cp.db"
    repo = AuditRepository(manager=DatabaseManager(db_path=str(db_path)))
    updates = {
        "OLLAMA_HOST": "http://127.0.0.1:19999",
        "MAX_CONCURRENT_ANALYSES": 1,
        "MAX_WAITING_ANALYSES": 2,
        "INTERNAL_SERVICE_TOKEN": TEST_TOKEN,
    }
    if cfg_updates:
        updates.update(cfg_updates)
    cfg = Settings(**updates)
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(cp_path),
        config=cfg,
        service_token=TEST_TOKEN,
    )
    return app, repo, db_path, cp_path


# ---------------------------------------------------------------------------
# 1. Settings & Cross-Field Validation
# ---------------------------------------------------------------------------


def test_extraction_limit_settings_validation_and_env_mapping():
    limits = ExtractionLimits.from_settings(settings)
    assert limits.max_payload_bytes == settings.MAX_EVIDENCE_PAYLOAD_BYTES
    assert limits.max_pdf_pages == 150
    assert limits.max_docx_zip_entries == 1000
    assert limits.max_docx_uncompressed_bytes == 52428800

    invalid_cases = [
        {"MAX_PDF_PAGES_PER_DOCUMENT": 0},
        {"MAX_PDF_BLOCKS_PER_DOCUMENT": 5},
        {"MAX_PDF_STREAM_DECOMPRESSED_BYTES": 2000000, "MAX_PDF_TOTAL_DECOMPRESSED_BYTES": 1000000},
        {"MAX_DOCX_ZIP_ENTRIES": 5},
        {"MAX_DOCX_UNCOMPRESSED_BYTES": 1024},
        {"MAX_LOCATOR_CHARS": 20000, "MAX_EXTRACTED_CHARS_PER_DOCUMENT": 10000},
        {"MAX_EXTRACTED_CHARS_PER_DOCUMENT": 3000000, "MAX_REQUEST_EXTRACTED_CHARS": 2000000},
        {"MAX_LOCATORS_PER_DOCUMENT": 20000, "MAX_REQUEST_LOCATORS": 15000},
    ]
    for updates in invalid_cases:
        cfg = settings.model_copy(update=updates)
        with pytest.raises(ConfigurationError):
            validate_startup_configuration(cfg, check_definitions_dir=False)


# ---------------------------------------------------------------------------
# 2. Upload Format & Disguised Archive Validation
# ---------------------------------------------------------------------------


def test_upload_format_validation_accepts_pdf_docx_txt_and_rejects_archives(tmp_path):
    pdf_bytes = _make_pdf_bytes(1)
    docx_bytes = _make_docx_bytes(tmp_path)
    txt_bytes = b"Approved clinic sterilization log 2026."

    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w") as zf:
        zf.writestr("notes.txt", b"Plain standalone archive")
    zip_bytes = buf.getvalue()

    evidences = [
        _ev_b64("DOC-PDF", "ok.pdf", pdf_bytes, "application/pdf"),
        _ev_b64(
            "DOC-DOCX",
            "ok.docx",
            docx_bytes,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ),
        _ev_b64("DOC-TXT", "ok.txt", txt_bytes, "text/plain"),
        _ev_b64("DOC-ZIP", "archive.zip", zip_bytes, "application/zip"),
        _ev_b64("DOC-RENAMED-ZIP", "disguised.docx", zip_bytes),
        _ev_b64("DOC-RAR", "packed.rar", b"Rar!\x1a\x07\x00" + b"payload"),
        _ev_b64("DOC-7Z", "packed.docx", b"7z\xbc\xaf\x27\x1c" + b"payload"),
        _ev_b64("DOC-ZIP-IN-PDF", "fake.pdf", zip_bytes, "application/pdf"),
        _ev_b64("DOC-ZIP-IN-TXT", "fake.txt", zip_bytes, "text/plain"),
    ]

    manifest, locators, _, warnings = _build_manifest_and_locators("S-FMT", evidences)
    by_id = {d.document_id: d for d in manifest.documents}

    assert by_id["DOC-PDF"].intake_status == IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED
    assert by_id["DOC-DOCX"].intake_status == IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED
    assert by_id["DOC-TXT"].intake_status == IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED

    for bad_id in ("DOC-ZIP", "DOC-RENAMED-ZIP", "DOC-RAR", "DOC-7Z", "DOC-ZIP-IN-PDF", "DOC-ZIP-IN-TXT"):
        assert by_id[bad_id].intake_status == IntakeExtractionStatus.EXTRACTION_FAILED
        assert not any(loc.document_id == bad_id for loc in locators)
        assert len(by_id[bad_id].file_hash_sha256) == 64

    assert warnings


# ---------------------------------------------------------------------------
# 3. PDF Bounds, Early-Exit Classifier & Resource Closure
# ---------------------------------------------------------------------------


def test_pdf_raw_file_bound_blocks_before_reading_file(tmp_path, monkeypatch):
    pdf_path = tmp_path / "big.pdf"
    pdf_path.write_bytes(_make_pdf_bytes(1))

    open_reads = {"called": False}
    orig_open = builtins.open

    def _spy_open(file, mode="r", *args, **kwargs):
        if str(file) == str(pdf_path) and "b" in mode:
            open_reads["called"] = True
        return orig_open(file, mode, *args, **kwargs)

    monkeypatch.setattr(builtins, "open", _spy_open)
    tiny_limit = ExtractionLimits(max_payload_bytes=len(pdf_path.read_bytes()) - 1)

    with pytest.raises(ExtractionLimitExceededError) as exc_info:
        classify_pdf_text_capability(pdf_path, limits=tiny_limit)
    assert exc_info.value.reason_code == "EXTRACTION_LIMIT_PDF_FILE_SIZE"
    assert open_reads["called"] is False

    with pytest.raises(ExtractionLimitExceededError) as exc_info2:
        parse_pdf_file(pdf_path, limits=tiny_limit)
    assert exc_info2.value.reason_code == "EXTRACTION_LIMIT_PDF_FILE_SIZE"
    assert open_reads["called"] is False


def test_pdf_page_block_char_locator_limits_ocr_and_cleanup(tmp_path):
    # Page limit exact boundary (2 vs 3 pages)
    pdf2 = tmp_path / "p2.pdf"
    pdf3 = tmp_path / "p3.pdf"
    pdf2.write_bytes(_make_pdf_bytes(2))
    pdf3.write_bytes(_make_pdf_bytes(3))

    lim2 = ExtractionLimits(max_pdf_pages=2)
    locs, pc, _, _, status, _ = parse_pdf_file(pdf2, limits=lim2)
    assert pc == 2 and len(locs) == 2 and status == IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED

    with pytest.raises(ExtractionLimitExceededError) as exc_p:
        parse_pdf_file(pdf3, limits=lim2)
    assert exc_p.value.reason_code == "EXTRACTION_LIMIT_PDF_PAGES"
    pdf3.unlink()  # PyMuPDF document closed

    # Scanned PDF preserves OCR_REQUIRED within page cap, and fails if over page cap
    scan2 = tmp_path / "scan2.pdf"
    scan3 = tmp_path / "scan3.pdf"
    scan2.write_bytes(_make_pdf_bytes(2, scanned=True))
    scan3.write_bytes(_make_pdf_bytes(3, scanned=True))

    locs_s, pc_s, _, _, status_s, _ = parse_pdf_file(scan2, limits=lim2)
    assert locs_s == [] and pc_s == 2 and status_s == IntakeExtractionStatus.OCR_REQUIRED

    with pytest.raises(ExtractionLimitExceededError) as exc_sp:
        parse_pdf_file(scan3, limits=lim2)
    assert exc_sp.value.reason_code == "EXTRACTION_LIMIT_PDF_PAGES"
    scan3.unlink()

    # Block, locator-char, extracted-char, locator-count limits
    blocks_pdf = tmp_path / "blocks.pdf"
    blocks_pdf.write_bytes(_make_pdf_bytes(1, lines_per_page=5))

    with pytest.raises(ExtractionLimitExceededError) as exc_b:
        parse_pdf_file(blocks_pdf, limits=ExtractionLimits(max_pdf_blocks=2))
    assert exc_b.value.reason_code == "EXTRACTION_LIMIT_PDF_BLOCKS"

    with pytest.raises(ExtractionLimitExceededError) as exc_lc:
        parse_pdf_file(blocks_pdf, limits=ExtractionLimits(max_locator_chars=10))
    assert exc_lc.value.reason_code == "EXTRACTION_LIMIT_LOCATOR_CHARS"

    with pytest.raises(ExtractionLimitExceededError) as exc_dc:
        parse_pdf_file(blocks_pdf, limits=ExtractionLimits(max_extracted_chars_per_doc=80))
    assert exc_dc.value.reason_code == "EXTRACTION_LIMIT_DOCUMENT_CHARS"

    with pytest.raises(ExtractionLimitExceededError) as exc_dl:
        parse_pdf_file(blocks_pdf, limits=ExtractionLimits(max_locators_per_doc=2))
    assert exc_dl.value.reason_code == "EXTRACTION_LIMIT_DOCUMENT_LOCATORS"

    blocks_pdf.unlink()


def test_pdf_classifier_early_exit_and_non_fatal_stream_heuristic(tmp_path):
    pdf_path = tmp_path / "early.pdf"
    pdf_path.write_bytes(_make_pdf_bytes(5))

    # Even with tiny stream heuristic caps, classification succeeds non-fatally
    is_search, total_streams, _, status, _ = classify_pdf_text_capability(
        pdf_path,
        limits=ExtractionLimits(
            max_pdf_pages=10,
            max_pdf_streams_inspected=1,
            max_pdf_stream_decompressed_bytes=32,
            max_pdf_total_decompressed_bytes=32,
        ),
    )
    assert is_search is True
    assert status == IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED
    assert total_streams <= 1

    ctx = CancellationContext(correlation_id="C-PDF", session_id="S-PDF")
    ctx.cancel("explicit_cancel")
    with pytest.raises(AnalysisCancelledError):
        classify_pdf_text_capability(pdf_path, cancellation=ctx)


# ---------------------------------------------------------------------------
# 4. DOCX Preflight, ZIP Limits, Compression/Encryption/CRC & Traversal
# ---------------------------------------------------------------------------


def test_docx_zip_preflight_limits_zip64_crc_and_stream_cleanup(tmp_path, monkeypatch):
    base_docx = _make_docx_bytes(tmp_path, "base.docx")

    # Track zipfile.ZipFile and member stream closure across failures
    opened_files = []
    orig_open = builtins.open

    def _spy_open(file, mode="r", *args, **kwargs):
        f = orig_open(file, mode, *args, **kwargs)
        if str(file).startswith(str(tmp_path)) and "b" in mode:
            opened_files.append(f)
        return f

    monkeypatch.setattr(builtins, "open", _spy_open)

    # 1. Raw file size limit before ZIP opening
    p_raw = tmp_path / "raw_cap.docx"
    p_raw.write_bytes(base_docx)
    with pytest.raises(ExtractionLimitExceededError) as exc_raw:
        parse_docx_file(p_raw, limits=ExtractionLimits(max_payload_bytes=len(base_docx) - 1))
    assert exc_raw.value.reason_code == "EXTRACTION_LIMIT_DOCX_FILE_SIZE"

    # 2. Entry count limit
    p_entries = tmp_path / "entries.docx"
    _repack_docx_with_entries(base_docx, p_entries, {f"word/extra_{i}.xml": b"<x/>" for i in range(10)})
    with pytest.raises(ExtractionLimitExceededError) as exc_ent:
        parse_docx_file(p_entries, limits=ExtractionLimits(max_docx_zip_entries=8))
    assert exc_ent.value.reason_code == "EXTRACTION_LIMIT_DOCX_ZIP_ENTRIES"

    # 3. Single member uncompressed limit
    p_big_entry = tmp_path / "big_entry.docx"
    _repack_docx_with_entries(base_docx, p_big_entry, {"word/blob.xml": b"A" * 100000})
    with pytest.raises(ExtractionLimitExceededError) as exc_be:
        parse_docx_file(p_big_entry, limits=ExtractionLimits(max_docx_uncompressed_bytes=90000))
    assert exc_be.value.reason_code == "EXTRACTION_LIMIT_DOCX_UNCOMPRESSED_SIZE"

    # 4. Aggregate uncompressed limit across multiple smaller entries
    p_agg = tmp_path / "agg_entry.docx"
    _repack_docx_with_entries(
        base_docx,
        p_agg,
        {"word/b1.xml": b"B" * 30000, "word/b2.xml": b"C" * 30000},
    )
    with pytest.raises(ExtractionLimitExceededError) as exc_ag:
        parse_docx_file(p_agg, limits=ExtractionLimits(max_docx_uncompressed_bytes=55000))
    assert exc_ag.value.reason_code == "EXTRACTION_LIMIT_DOCX_UNCOMPRESSED_SIZE"

    # 5. Unsupported compression method (ZIP_BZIP2 / method 12)
    p_bzip = tmp_path / "bzip.docx"
    _repack_docx_with_entries(base_docx, p_bzip, {"word/b.xml": b"hello"}, compress_type=zipfile.ZIP_BZIP2)
    with pytest.raises(IngestionError):
        parse_docx_file(p_bzip)

    # 6. Encrypted member rejection
    p_enc = tmp_path / "enc.docx"
    p_enc.write_bytes(base_docx)
    orig_infolist = zipfile.ZipFile.infolist

    def _encrypted_infolist(self):
        infos = orig_infolist(self)
        infos[0].flag_bits |= 0x1
        return infos

    monkeypatch.setattr(zipfile.ZipFile, "infolist", _encrypted_infolist)
    with pytest.raises(IngestionError, match="encrypted"):
        parse_docx_file(p_enc)
    monkeypatch.undo()

    # 7. Duplicate member name rejection
    p_dup = tmp_path / "dup.docx"
    with zipfile.ZipFile(io.BytesIO(base_docx), "r") as src, zipfile.ZipFile(p_dup, "w") as dst:
        for item in src.infolist():
            dst.writestr(item.filename, src.read(item.filename))
        dst.writestr("word/document.xml", src.read("word/document.xml"))
    with pytest.raises(IngestionError, match="duplicate"):
        parse_docx_file(p_dup)

    # 8. NUL-containing filename rejection
    p_nul = tmp_path / "nul.docx"
    p_nul.write_bytes(base_docx)
    monkeypatch.setattr(zipfile.ZipFile, "infolist", lambda self: [
        _with_orig_name(i, "bad\x00name") if idx == 0 else i
        for idx, i in enumerate(orig_infolist(self))
    ])
    with pytest.raises(IngestionError, match="NUL"):
        parse_docx_file(p_nul)
    monkeypatch.undo()

    # 9. Valid ZIP64 DOCX within limits succeeds
    p_z64 = tmp_path / "zip64.docx"
    _repack_docx_with_entries(base_docx, p_z64, {"word/z64.xml": b"Z" * 1024}, force_zip64=True)
    locs_z64, _, _, _ = parse_docx_file(p_z64, document_id="DOC-Z64")
    assert len(locs_z64) == 1

    # 10. Corrupt member CRC rejected during member reading
    p_crc = tmp_path / "bad_crc.docx"
    p_crc.write_bytes(base_docx)
    monkeypatch.setattr(zipfile.ZipFile, "infolist", lambda self: [
        _with_bad_crc(i) if i.filename == "word/document.xml" else i
        for i in orig_infolist(self)
    ])
    with pytest.raises(IngestionError):
        parse_docx_file(p_crc)
    monkeypatch.undo()

    # 11. Local-header filename/signature mismatch rejected by stdlib zipfile
    p_lhm = tmp_path / "local_mismatch.docx"
    mutated = bytearray(base_docx)
    idx_doc = mutated.find(b"word/document.xml")
    assert idx_doc > 0
    mutated[idx_doc] = ord("x")
    p_lhm.write_bytes(bytes(mutated))
    with pytest.raises(IngestionError):
        parse_docx_file(p_lhm)

    # 12. Observed member read exceeds limit even if declared file_size was below threshold
    p_obs = tmp_path / "observed_over.docx"
    p_obs.write_bytes(base_docx)

    class _OverStream:
        def __init__(self):
            self._calls = 0

        def __enter__(self):
            return self

        def __exit__(self, *args):
            return False

        def read(self, n):
            self._calls += 1
            return b"X" * n if self._calls <= 2 else b""

    with monkeypatch.context() as mp:
        mp.setattr(zipfile.ZipFile, "open", lambda self, info, mode="r": _OverStream())
        with pytest.raises(ExtractionLimitExceededError) as exc_obs:
            parse_docx_file(p_obs, limits=ExtractionLimits(max_docx_uncompressed_bytes=70000))
        assert exc_obs.value.reason_code == "EXTRACTION_LIMIT_DOCX_UNCOMPRESSED_SIZE"

    # 13. Cancellation during preflight member scanning stops extraction cleanly
    ctx = CancellationContext(correlation_id="C-ZIP", session_id="S-ZIP")
    ctx.cancel("explicit_cancel")
    with pytest.raises(AnalysisCancelledError):
        parse_docx_file(p_z64, cancellation=ctx)

    # Verify no archive member was extracted to disk and all opened streams were closed
    assert not (tmp_path / "word").exists()
    assert not (tmp_path / "[Content_Types].xml").exists()
    assert opened_files and all(f.closed for f in opened_files)


def _with_orig_name(info: zipfile.ZipInfo, orig_name: str) -> zipfile.ZipInfo:
    info.orig_filename = orig_name
    return info


def _with_bad_crc(info: zipfile.ZipInfo) -> zipfile.ZipInfo:
    info.CRC ^= 0xFFFFFFFF
    return info


def test_docx_nested_tables_merged_cells_and_structural_limits(tmp_path):
    # Flat DOCX merged-cell deduplication + structural limits
    flat_docx = tmp_path / "merged.docx"
    raw_flat = _make_docx_bytes(
        tmp_path,
        "merged.docx",
        paragraphs=("P1", "P2"),
        rows=2,
        cols=2,
        merge_first_row=True,
    )
    locs, tbl_count, para_count, _ = parse_docx_file(flat_docx, document_id="DOC-M")
    assert tbl_count == 1
    assert para_count == 2
    tbl_locs = [l for l in locs if l.table_index is not None]
    # 2x2 table with row 0 merged has 3 unique cells, not 4
    assert len(tbl_locs) == 3
    assert tbl_locs[0].table_index == 0 and tbl_locs[0].row_index == 0 and tbl_locs[0].cell_index == 0

    # Nested table receives globally unique depth-first table_index (parent=0, nested=1)
    nested_docx = tmp_path / "nested.docx"
    ndoc = docx.Document()
    outer = ndoc.add_table(rows=1, cols=2)
    outer.cell(0, 0).text = "Outer cell"
    inner = outer.cell(0, 1).add_table(rows=1, cols=1)
    inner.cell(0, 0).text = "Inner cell"
    outer2 = ndoc.add_table(rows=1, cols=1)
    outer2.cell(0, 0).text = "Second outer"
    ndoc.save(str(nested_docx))

    n_locs, n_tbl_count, _, _ = parse_docx_file(nested_docx, document_id="DOC-N")
    assert n_tbl_count == 3
    assert [l.table_index for l in n_locs] == [0, 1, 2]
    assert [l.verbatim_text for l in n_locs] == ["Outer cell", "Inner cell", "Second outer"]

    # Paragraph limit (counts top-level + cell paragraphs), table, row, unique-cell limits
    with pytest.raises(ExtractionLimitExceededError) as exc_dp:
        parse_docx_file(flat_docx, limits=ExtractionLimits(max_docx_paragraphs=3))
    assert exc_dp.value.reason_code == "EXTRACTION_LIMIT_DOCX_PARAGRAPHS"

    with pytest.raises(ExtractionLimitExceededError) as exc_dt:
        parse_docx_file(nested_docx, limits=ExtractionLimits(max_docx_tables=2))
    assert exc_dt.value.reason_code == "EXTRACTION_LIMIT_DOCX_TABLES"

    with pytest.raises(ExtractionLimitExceededError) as exc_dr:
        parse_docx_file(flat_docx, limits=ExtractionLimits(max_docx_rows=1))
    assert exc_dr.value.reason_code == "EXTRACTION_LIMIT_DOCX_ROWS"

    with pytest.raises(ExtractionLimitExceededError) as exc_dc:
        parse_docx_file(flat_docx, limits=ExtractionLimits(max_docx_unique_cells=2))
    assert exc_dc.value.reason_code == "EXTRACTION_LIMIT_DOCX_CELLS"


# ---------------------------------------------------------------------------
# 5. Text Streaming, Direct ev.text, Duplicate document_id & Aggregate Limits
# ---------------------------------------------------------------------------


def test_text_streaming_and_direct_text_limits():
    # Base64 text line & locator limits
    lines_raw = "\n".join(f"Evidence line {i}" for i in range(1, 6)).encode("utf-8")
    ev_txt = _ev_b64("DOC-TXT", "lines.txt", lines_raw, "text/plain")

    with pytest.raises(ExtractionLimitExceededError) as exc_tl:
        _build_manifest_and_locators(
            "S-TL",
            [ev_txt],
            limits=ExtractionLimits(max_text_lines=4),
            fail_on_extraction_limit=True,
        )
    assert exc_tl.value.reason_code == "EXTRACTION_LIMIT_TEXT_LINES"

    # Direct ev.text preserves single-locator granularity and enforces limits
    direct_multi = "Line 1\nLine 2\nLine 3"
    ev_direct = EvidenceInputPayload(
        document_id="DOC-DIR",
        original_filename="note.txt",
        sha256_hash=hashlib.sha256(direct_multi.encode("utf-8")).hexdigest(),
        text=direct_multi,
        paragraph_index=7,
    )
    manifest, locs, _, _ = _build_manifest_and_locators("S-DIR-OK", [ev_direct])
    assert len(locs) == 1
    assert locs[0].verbatim_text == direct_multi
    assert locs[0].paragraph_index == 7

    with pytest.raises(ExtractionLimitExceededError) as exc_dl:
        _build_manifest_and_locators(
            "S-DIR-L",
            [ev_direct],
            limits=ExtractionLimits(max_text_lines=2),
            fail_on_extraction_limit=True,
        )
    assert exc_dl.value.reason_code == "EXTRACTION_LIMIT_TEXT_LINES"

    with pytest.raises(ExtractionLimitExceededError) as exc_lc:
        _build_manifest_and_locators(
            "S-DIR-C",
            [ev_direct],
            limits=ExtractionLimits(max_locator_chars=10),
            fail_on_extraction_limit=True,
        )
    assert exc_lc.value.reason_code == "EXTRACTION_LIMIT_LOCATOR_CHARS"


def test_duplicate_document_id_idempotency_conflict_purge_and_aggregate_order(tmp_path):
    text_a = "First verified evidence content."
    sha_a = hashlib.sha256(text_a.encode("utf-8")).hexdigest()
    text_b = "Conflicting second text for same document id."
    sha_b = hashlib.sha256(text_b.encode("utf-8")).hexdigest()
    other_text = "Independent valid evidence document."
    sha_other = hashlib.sha256(other_text.encode("utf-8")).hexdigest()

    ev_a1 = EvidenceInputPayload(
        document_id="DOC-DUP",
        original_filename="a.txt",
        sha256_hash=sha_a,
        text=text_a,
    )
    ev_a2_same = EvidenceInputPayload(
        document_id="DOC-DUP",
        original_filename="a.txt",
        sha256_hash=sha_a,
        text=text_a,
    )
    ev_other = EvidenceInputPayload(
        document_id="DOC-OTHER",
        original_filename="other.txt",
        sha256_hash=sha_other,
        text=other_text,
    )

    # Identical repeated entry is idempotent
    manifest_ok, locs_ok, _, _ = _build_manifest_and_locators("S-IDEM", [ev_a1, ev_a2_same, ev_other])
    assert len(manifest_ok.documents) == 2
    assert [l.document_id for l in locs_ok] == ["DOC-DUP", "DOC-OTHER"]

    # Conflict purges prior locators, keeps first hash sha_a, blocks restoration, isolates DOC-OTHER
    ev_conflict = EvidenceInputPayload(
        document_id="DOC-DUP",
        original_filename="a.txt",
        sha256_hash=sha_b,
        text=text_b,
    )
    manifest_c, locs_c, _, warnings_c = _build_manifest_and_locators(
        "S-CONF",
        [ev_a1, ev_conflict, ev_a2_same, ev_other],
        fail_on_extraction_limit=False,
    )
    by_id = {d.document_id: d for d in manifest_c.documents}
    assert by_id["DOC-DUP"].intake_status == IntakeExtractionStatus.EXTRACTION_FAILED
    assert by_id["DOC-DUP"].file_hash_sha256 == sha_a
    assert "EXTRACTION_CONFLICT_DOCUMENT_IDENTITY" in (by_id["DOC-DUP"].ocr_status_message or "")
    assert [l.document_id for l in locs_c] == ["DOC-OTHER"]
    assert any("EXTRACTION_CONFLICT_DOCUMENT_IDENTITY" in w for w in warnings_c)

    # Aggregate request-order budget: doc 1 fits, doc 2 exceeds aggregate, doc 3 smaller fits
    ev_r1 = EvidenceInputPayload(document_id="R1", original_filename="r1.txt", sha256_hash=hashlib.sha256(b"AAAA").hexdigest(), text="AAAA")
    ev_r2 = EvidenceInputPayload(document_id="R2", original_filename="r2.txt", sha256_hash=hashlib.sha256(b"BBBBBB").hexdigest(), text="BBBBBB")
    ev_r3 = EvidenceInputPayload(document_id="R3", original_filename="r3.txt", sha256_hash=hashlib.sha256(b"CC").hexdigest(), text="CC")

    m_agg, l_agg, _, _ = _build_manifest_and_locators(
        "S-AGG",
        [ev_r1, ev_r2, ev_r3],
        limits=ExtractionLimits(max_request_extracted_chars=6, max_extracted_chars_per_doc=6),
        fail_on_extraction_limit=False,
    )
    agg_docs = {d.document_id: d for d in m_agg.documents}
    assert agg_docs["R1"].intake_status == IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED
    assert agg_docs["R2"].intake_status == IntakeExtractionStatus.EXTRACTION_FAILED
    assert agg_docs["R3"].intake_status == IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED
    assert [l.document_id for l in l_agg] == ["R1", "R3"]


# ---------------------------------------------------------------------------
# 6. API Lifecycle: Batch Isolation vs Single-Item 422 Before Orchestrator
# ---------------------------------------------------------------------------


def test_api_single_item_422_before_orchestrator_and_batch_isolation(tmp_path, monkeypatch):
    # Verify _decode_and_extract_evidence_bytes propagates ExtractionLimitExceededError
    big_pdf = _make_pdf_bytes(4)
    with pytest.raises(ExtractionLimitExceededError):
        _decode_and_extract_evidence_bytes(
            "S-PROP",
            _ev_b64("D-PROP", "four.pdf", big_pdf, "application/pdf"),
            max_payload_bytes=15 * 1024 * 1024,
            limits=ExtractionLimits(max_pdf_pages=2),
        )

    app, repo, db_path, cp_path = _build_app(
        tmp_path,
        cfg_updates={"MAX_PDF_PAGES_PER_DOCUMENT": 2},
    )

    orchestrator_constructed = {"called": False}
    checkpointer_opened = {"called": False}
    orig_orch_init = LeadOrchestratorAgent.__init__
    orig_sqlite_from = SqliteSaver.from_conn_string

    def _spy_orch_init(self, *args, **kwargs):
        orchestrator_constructed["called"] = True
        return orig_orch_init(self, *args, **kwargs)

    def _spy_sqlite(*args, **kwargs):
        checkpointer_opened["called"] = True
        return orig_sqlite_from(*args, **kwargs)

    monkeypatch.setattr(LeadOrchestratorAgent, "__init__", _spy_orch_init)
    monkeypatch.setattr(SqliteSaver, "from_conn_string", _spy_sqlite)

    created_dirs = []
    orig_tempdir = tempfile.TemporaryDirectory

    class _TrackedTempDir(orig_tempdir):
        def __init__(self, *args, **kwargs):
            super().__init__(*args, **kwargs)
            created_dirs.append(Path(self.name))

    monkeypatch.setattr(tempfile, "TemporaryDirectory", _TrackedTempDir)

    with TestClient(app, headers=AUTH_HEADERS) as client:
        # 1. Single-item oversized PDF returns 422 BEFORE orchestrator/checkpointer construction
        resp_item = client.post(
            "/api/v1/analyze-item",
            json={
                "session_id": "S-ITEM-422",
                "criterion": {
                    "criterion_id": "HC-1",
                    "item_code": "1",
                    "criteria_text": "ISO criterion",
                    "clause_reference": "ISO 21001:2025 - 8.5.1",
                },
                "evidences": [_ev_b64("D-BIG", "four.pdf", big_pdf, "application/pdf").model_dump()],
                "persist_session": True,
            },
        )
        assert resp_item.status_code == 422
        detail = resp_item.json()["detail"]
        assert detail["reason_code"] == "EXTRACTION_LIMIT_PDF_PAGES"
        assert orchestrator_constructed["called"] is False
        assert checkpointer_opened["called"] is False
        assert created_dirs and all(not d.exists() for d in created_dirs)

        # 1b. Single-item standalone ZIP renamed to .docx also returns 422 before orchestrator
        zip_buf = io.BytesIO()
        with zipfile.ZipFile(zip_buf, "w") as zf:
            zf.writestr("readme.txt", b"not docx")
        resp_renamed = client.post(
            "/api/v1/analyze-item",
            json={
                "session_id": "S-ITEM-ZIP-422",
                "criterion": {
                    "criterion_id": "HC-1",
                    "item_code": "1",
                    "criteria_text": "ISO criterion",
                    "clause_reference": "ISO 21001:2025 - 8.5.1",
                },
                "evidences": [_ev_b64("D-ZIP-RN", "renamed.docx", zip_buf.getvalue()).model_dump()],
                "persist_session": False,
            },
        )
        assert resp_renamed.status_code == 422
        assert orchestrator_constructed["called"] is False
        assert checkpointer_opened["called"] is False

        # 2. Batch endpoint isolates oversized PDF & preserves valid DOCX + verified hashes
        valid_docx = _make_docx_bytes(tmp_path, "valid.docx", paragraphs=("خطة التثقيف الصحي المعتمدة 2026.",))
        resp_batch = client.post(
            "/api/v1/analyze-audit",
            json={
                "session_id": "S-BATCH-ISO",
                "entity_code": "HEALTH_CENTER",
                "items": [
                    {
                        "criterion_id": "HC-1",
                        "item_code": "8.5.1-01",
                        "criteria_text": "خطة التثقيف الصحي المعتمدة",
                        "clause_reference": "ISO 21001:2025 - 8.5.1",
                    }
                ],
                "evidences": [
                    _ev_b64("D-BIG", "four.pdf", big_pdf, "application/pdf").model_dump(),
                    _ev_b64("D-VALID", "valid.docx", valid_docx).model_dump(),
                ],
                "persist_session": False,
            },
        )
        assert resp_batch.status_code == 200
        body = resp_batch.json()
        assert any("EXTRACTION_LIMIT_PDF_PAGES" in w for w in body["extraction_warnings"])
        # Valid DOCX locators were extracted and used without orchestrator failure
        assert orchestrator_constructed["called"] is True
