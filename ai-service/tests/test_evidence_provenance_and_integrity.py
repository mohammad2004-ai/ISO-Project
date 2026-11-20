"""Regression tests for Remediation 01: Evidence Provenance & SHA-256 Integrity."""

import base64
import hashlib
import docx
import pymupdf
import pytest
from fastapi import HTTPException
from fastapi.testclient import TestClient

from config.settings import settings
from src.api.server import (
    EvidenceInputPayload,
    _build_manifest_and_locators,
    create_app,
)
from src.core.state_types import IntakeExtractionStatus
from src.engine.candidate_retriever import CandidateRetriever
from src.storage.database import DatabaseManager
from src.storage.repository import AuditRepository


def _build_client(tmp_path):
    repo = AuditRepository(manager=DatabaseManager(db_path=str(tmp_path / "prov_test.db")))
    app = create_app(
        repository=repo,
        checkpoint_db_path=str(tmp_path / "prov_cp.db"),
        service_token="test-zu-ai-service-token",
    )
    return TestClient(app, headers={"X-ZU-AI-Service-Token": "test-zu-ai-service-token"}), repo


def _make_blank_scanned_pdf(tmp_path, name: str = "scanned.pdf") -> bytes:
    path = tmp_path / name
    doc = pymupdf.open()
    doc.new_page()
    doc.save(str(path))
    doc.close()
    return path.read_bytes()


def _make_searchable_pdf(tmp_path, text: str, name: str = "searchable.pdf") -> bytes:
    path = tmp_path / name
    doc = pymupdf.open()
    page = doc.new_page()
    page.insert_text((72, 72), text)
    doc.save(str(path))
    doc.close()
    return path.read_bytes()


def _make_docx(tmp_path, text: str, name: str = "evidence.docx") -> bytes:
    path = tmp_path / name
    doc = docx.Document()
    doc.add_paragraph(text)
    doc.save(str(path))
    return path.read_bytes()


def test_scanned_pdf_with_metadata_produces_no_locators_and_preserves_ocr_warning(tmp_path, monkeypatch):
    """1. Scanned PDF + metadata + content_base64 + no extracted text:
    - no metadata-derived locators
    - OCR_REQUIRED warning preserved
    - metadata cannot appear as a verified citation
    """
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    scan_bytes = _make_blank_scanned_pdf(tmp_path, "health_center_infection_protocol_scan.pdf")
    scan_sha = hashlib.sha256(scan_bytes).hexdigest()

    sentinel_meta = "Health Center infection control protocol approved 2026"
    ev = EvidenceInputPayload(
        document_id="DOC-SCAN-META",
        evidence_version_id="VER-SCAN-META",
        document_code="HC-INF-2026",
        original_filename="health_center_infection_protocol_scan.pdf",
        mime_type="application/pdf",
        sha256_hash=scan_sha,
        text=sentinel_meta,  # even if a caller passes text alongside content_base64, must be ignored
        content_base64=base64.b64encode(scan_bytes).decode("ascii"),
        metadata={
            "document_code": "HC-INF-2026",
            "title": sentinel_meta,
            "revision_reason": sentinel_meta,
            "validation_notes": sentinel_meta,
        },
    )

    manifest, locators, _, warnings = _build_manifest_and_locators("SESS-SCAN-1", [ev])
    assert locators == [], "OCR-pending PDF must produce zero SourceLocators."
    assert len(manifest.documents) == 1
    assert manifest.documents[0].intake_status == IntakeExtractionStatus.OCR_REQUIRED
    assert any("OCR" in w for w in warnings)

    client, _ = _build_client(tmp_path)
    resp = client.post(
        "/api/v1/analyze-audit",
        json={
            "session_id": "SESS-SCAN-API-1",
            "entity_code": "HEALTH_CENTER",
            "items": [
                {
                    "criterion_id": "HC-REQ-1",
                    "item_code": "8.5.1",
                    "criteria_text": sentinel_meta,
                    "clause_reference": "ISO 21001:2025 - 8.5.1",
                }
            ],
            "evidences": [ev.model_dump()],
            "persist_session": False,
        },
    )
    assert resp.status_code == 200
    body = resp.json()
    assert any("OCR" in w for w in body["extraction_warnings"])
    finding = body["findings"][0]
    matched_locs = (finding.get("verification_details") or {}).get("matched_locators", [])
    assert matched_locs == []
    verified_facts = (finding.get("epistemic_breakdown") or {}).get("verified_facts", [])
    assert not any(sentinel_meta in f for f in verified_facts)
    assert finding["conclusion_category"] != "COMPLIANT"


def test_sha256_mismatch_rejected_for_bytes_and_text_with_no_locators(tmp_path):
    """2. File or text rejected because of SHA-256 mismatch; no locators generated from metadata."""
    pdf_bytes = _make_searchable_pdf(tmp_path, "Approved infection protocol 2026.")
    wrong_sha = "f" * 64

    ev_bytes = EvidenceInputPayload(
        document_id="DOC-MISMATCH-1",
        original_filename="approved_protocol.pdf",
        mime_type="application/pdf",
        sha256_hash=wrong_sha,
        content_base64=base64.b64encode(pdf_bytes).decode("ascii"),
        metadata={"title": "Approved infection protocol 2026"},
    )
    with pytest.raises(HTTPException) as exc_info:
        _build_manifest_and_locators("SESS-MM-1", [ev_bytes])
    assert exc_info.value.status_code == 422
    assert "mismatch" in exc_info.value.detail.lower()

    ev_text = EvidenceInputPayload(
        document_id="DOC-MISMATCH-2",
        original_filename="qm_note.txt",
        sha256_hash=wrong_sha,
        text="Valid supplemental evidence text",
    )
    with pytest.raises(HTTPException) as exc_text:
        _build_manifest_and_locators("SESS-MM-2", [ev_text])
    assert exc_text.value.status_code == 422
    assert "mismatch" in exc_text.value.detail.lower()


@pytest.mark.parametrize("bad_sha", ["", "   ", "0" * 64, "abc123", "z" * 64])
def test_missing_malformed_and_zero_sha256_rejected_for_bytes_and_text(tmp_path, bad_sha):
    """3. Missing SHA-256, malformed SHA-256, and all-zero SHA-256 rejected as evidence provenance."""
    client, _ = _build_client(tmp_path)
    pdf_bytes = _make_searchable_pdf(tmp_path, "Health Center safety protocol.")

    # Binary upload with bad SHA-256
    resp_bin = client.post(
        "/api/v1/analyze-audit",
        json={
            "session_id": "SESS-BAD-SHA-BIN",
            "items": [
                {
                    "criterion_id": "REQ-1",
                    "item_code": "1",
                    "criteria_text": "Health Center safety protocol",
                    "clause_reference": "8.5.1",
                }
            ],
            "evidences": [
                {
                    "document_id": "DOC-BAD-BIN",
                    "original_filename": "safety.pdf",
                    "sha256_hash": bad_sha,
                    "content_base64": base64.b64encode(pdf_bytes).decode("ascii"),
                }
            ],
        },
    )
    assert resp_bin.status_code == 422

    # Text-only evidence with bad SHA-256
    resp_txt = client.post(
        "/api/v1/analyze-audit",
        json={
            "session_id": "SESS-BAD-SHA-TXT",
            "items": [
                {
                    "criterion_id": "REQ-1",
                    "item_code": "1",
                    "criteria_text": "Health Center safety protocol",
                    "clause_reference": "8.5.1",
                }
            ],
            "evidences": [
                {
                    "document_id": "DOC-BAD-TXT",
                    "original_filename": "qm_note.txt",
                    "sha256_hash": bad_sha,
                    "text": "Health Center safety protocol approved.",
                }
            ],
        },
    )
    assert resp_txt.status_code == 422


def test_metadata_only_payload_produces_no_locators_and_never_reaches_candidate_retriever(tmp_path, monkeypatch):
    """4. Metadata-only payload: no SourceLocator, no CandidateRetriever input."""
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    retriever_inputs = []
    original_retrieve = CandidateRetriever.retrieve_candidates

    def _spy_retrieve(self, criterion, dossier_locators, *args, **kwargs):
        retriever_inputs.append(list(dossier_locators))
        return original_retrieve(self, criterion, dossier_locators, *args, **kwargs)

    monkeypatch.setattr(CandidateRetriever, "retrieve_candidates", _spy_retrieve)

    sentinel = "خطة مكافحة العدوى المعتمدة 2026"
    ev = EvidenceInputPayload(
        document_id="DOC-META-ONLY",
        evidence_version_id="VER-META-ONLY",
        document_code="HC-META-01",
        original_filename="خطة_مكافحة_العدوى_2026.pdf",
        sha256_hash="",
        text="",
        source_extraction_note="تم استبعاد محتوى الملف لعدم وجود بصمة SHA-256 صالحة.",
        metadata={
            "document_code": "HC-META-01",
            "title": sentinel,
            "revision_reason": sentinel,
            "validation_notes": sentinel,
            "transmission_mode": "Skipped",
        },
    )

    manifest, locators, _, warnings = _build_manifest_and_locators("SESS-META-1", [ev])
    assert locators == []
    assert len(manifest.documents) == 1
    assert manifest.documents[0].intake_status == IntakeExtractionStatus.EXTRACTION_FAILED
    assert any("SHA-256" in w for w in warnings)

    client, _ = _build_client(tmp_path)
    resp = client.post(
        "/api/v1/analyze-audit",
        json={
            "session_id": "SESS-META-API",
            "entity_code": "HEALTH_CENTER",
            "items": [
                {
                    "criterion_id": "HC-META-CRIT",
                    "item_code": "8.5.1",
                    "criteria_text": sentinel,
                    "clause_reference": "ISO 21001:2025 - 8.5.1",
                }
            ],
            "evidences": [ev.model_dump()],
            "persist_session": False,
        },
    )
    assert resp.status_code == 200
    body = resp.json()
    assert retriever_inputs and all(len(locs) == 0 for locs in retriever_inputs)
    finding = body["findings"][0]
    matched_locs = (finding.get("verification_details") or {}).get("matched_locators", [])
    assert matched_locs == []
    verified_facts = (finding.get("epistemic_breakdown") or {}).get("verified_facts", [])
    assert not any(sentinel in f for f in verified_facts)
    assert finding["conclusion_category"] != "COMPLIANT"


def test_valid_text_only_supplemental_evidence_produces_locators(tmp_path, monkeypatch):
    """5. Valid text-only supplemental evidence with matching SHA-256 is accepted and produces locators."""
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    note_text = "تأكيد مدير الجودة: تم التحقق ميدانياً من سجل التعقيم اليومي المعتمد في المركز الصحي."
    note_sha = hashlib.sha256(note_text.encode("utf-8")).hexdigest()

    client, _ = _build_client(tmp_path)
    resp = client.post(
        "/api/v1/analyze-audit",
        json={
            "session_id": "SESS-SUPP-OK",
            "entity_code": "HEALTH_CENTER",
            "items": [
                {
                    "criterion_id": "HC-SUPP-1",
                    "item_code": "8.5.1",
                    "criteria_text": "سجل التعقيم اليومي المعتمد في المركز الصحي",
                    "clause_reference": "ISO 21001:2025 - 8.5.1",
                }
            ],
            "evidences": [
                {
                    "document_id": "SUPP-001",
                    "document_code": "QM-NOTE",
                    "original_filename": "qm_supplemental_notes.txt",
                    "sha256_hash": note_sha,
                    "text": note_text,
                }
            ],
            "persist_session": False,
        },
    )
    assert resp.status_code == 200
    finding = resp.json()["findings"][0]
    matched_locs = (finding.get("verification_details") or {}).get("matched_locators", [])
    assert len(matched_locs) >= 1
    assert matched_locs[0]["file_hash_sha256"] == note_sha
    assert note_text in matched_locs[0]["verbatim_text"]


def test_valid_pdf_and_docx_extract_real_content_without_metadata_pollution(tmp_path, monkeypatch):
    """6 & 7. Valid PDF/DOCX extraction works, and filename/title/revision/validation notes never become citations."""
    monkeypatch.setenv("ZU_OLLAMA_HOST", "http://127.0.0.1:19999")
    monkeypatch.setattr(settings, "OLLAMA_HOST", "http://127.0.0.1:19999")

    real_pdf_text = "Unrelated administrative memo regarding campus parking."
    pdf_bytes = _make_searchable_pdf(tmp_path, real_pdf_text, "decoy_filename_infection_control_2026.pdf")
    pdf_sha = hashlib.sha256(pdf_bytes).hexdigest()

    real_docx_text = "Approved nursing shift schedule for October 2026."
    docx_bytes = _make_docx(tmp_path, real_docx_text, "nursing_roster.docx")
    docx_sha = hashlib.sha256(docx_bytes).hexdigest()

    decoy_meta = "Emergency sterilization autoclave calibration log approved"
    ev_pdf = EvidenceInputPayload(
        document_id="DOC-PDF-1",
        document_code="DEC-01",
        original_filename="Emergency_sterilization_autoclave_calibration_log_approved.pdf",
        mime_type="application/pdf",
        sha256_hash=pdf_sha,
        content_base64=base64.b64encode(pdf_bytes).decode("ascii"),
        metadata={
            "title": decoy_meta,
            "revision_reason": decoy_meta,
            "validation_notes": decoy_meta,
        },
    )
    ev_docx = EvidenceInputPayload(
        document_id="DOC-DOCX-1",
        document_code="NUR-01",
        original_filename="nursing_roster.docx",
        mime_type="application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        sha256_hash=docx_sha,
        content_base64=base64.b64encode(docx_bytes).decode("ascii"),
    )

    _, locators, _, _ = _build_manifest_and_locators("SESS-REAL-1", [ev_pdf, ev_docx])
    all_locator_texts = " ".join(l.verbatim_text for l in locators)
    assert real_pdf_text in all_locator_texts
    assert real_docx_text in all_locator_texts
    assert decoy_meta not in all_locator_texts

    # Query for decoy_meta: must NOT match the decoy filename/title/revision_reason/validation_notes!
    client, _ = _build_client(tmp_path)
    resp = client.post(
        "/api/v1/analyze-audit",
        json={
            "session_id": "SESS-DECOY-CHECK",
            "entity_code": "HEALTH_CENTER",
            "items": [
                {
                    "criterion_id": "HC-DECOY-1",
                    "item_code": "7.1.5",
                    "criteria_text": decoy_meta,
                    "clause_reference": "ISO 21001:2025 - 7.1.5",
                }
            ],
            "evidences": [ev_pdf.model_dump()],
            "persist_session": False,
        },
    )
    assert resp.status_code == 200
    finding = resp.json()["findings"][0]
    matched_locs = (finding.get("verification_details") or {}).get("matched_locators", [])
    for loc in matched_locs:
        assert decoy_meta not in loc["verbatim_text"]
    verified_facts = (finding.get("epistemic_breakdown") or {}).get("verified_facts", [])
    for fact in verified_facts:
        assert decoy_meta not in fact
    assert finding["conclusion_category"] != "COMPLIANT"
