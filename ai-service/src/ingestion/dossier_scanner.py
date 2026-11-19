import os
from pathlib import Path
from typing import Dict, List, Optional, Tuple, Union
import uuid

from config.logging_config import logger
from src.core.exceptions import OfficeLockFileIgnoredError
from src.core.models import DossierDocument, DossierManifest, SourceLocator
from src.core.state_types import DocumentRole, IntakeExtractionStatus
from src.ingestion.docx_parser import parse_docx_file
from src.ingestion.hasher import compute_file_sha256, compute_manifest_hash
from src.ingestion.pdf_parser import parse_pdf_file


def infer_document_role(filename: str) -> DocumentRole:
    """Infers document role from official Zarqa University naming conventions."""
    fn = filename.lower()
    if "فحص" in fn or "قائمة" in fn or "قائمة" in fn or "checklist" in fn:
        return DocumentRole.CHECKLIST
    elif "تقرير" in fn or "report" in fn:
        return DocumentRole.AUDIT_REPORT
    elif "موقع" in fn or "تقييم" in fn or "website" in fn:
        return DocumentRole.WEBSITE_EVALUATION
    elif "تعليمات" in fn or "دليل" in fn or "manual" in fn:
        return DocumentRole.INSTRUCTION_MANUAL
    elif "رسمي" in fn or "iso" in fn or "معيار" in fn or "standard" in fn:
        return DocumentRole.REFERENCE_STANDARD
    else:
        return DocumentRole.AUDIT_EVIDENCE


def scan_and_ingest_directory(
    directory_path: Union[str, Path],
    session_id: Optional[str] = None
) -> Tuple[DossierManifest, List[SourceLocator]]:
    """Scans an audit dossier directory, filters lock files, computes hashes, and extracts locators.

    CRITICAL RULES:
      1. Ignores files starting with '~$'.
      2. Handles both native .docx and .pdf files.
      3. For scanned PDFs, logs OCR_REQUIRED and preserves document in manifest without crashing.
      4. Computes deterministic SHA-256 for each document and the session dossier manifest.

    Returns:
      (dossier_manifest, all_extracted_locators)
    """
    folder = Path(directory_path)
    if not folder.is_dir():
        raise FileNotFoundError(f"Dossier folder does not exist: {directory_path}")

    sid = session_id or f"SESS-{uuid.uuid4().hex[:8]}"
    manifest_id = f"MAN-{uuid.uuid4().hex[:8]}"

    manifest_docs: List[DossierDocument] = []
    all_locators: List[SourceLocator] = []
    file_hashes: List[str] = []

    files = sorted(os.listdir(folder))
    logger.info(f"Scanning dossier directory: {folder} ({len(files)} items found)")

    for fn in files:
        # Ignore Office temporary lock files
        if fn.startswith("~$"):
            logger.debug(f"Skipping MS Office lock file: {fn}")
            continue

        file_path = folder / fn
        if not file_path.is_file():
            continue

        ext = file_path.suffix.lower()
        if ext not in [".docx", ".pdf", ".csv"]:
            logger.debug(f"Skipping unsupported file extension: {fn}")
            continue

        file_size = file_path.stat().st_size
        doc_role = infer_document_role(fn)

        try:
            if ext == ".docx":
                locators, tbl_count, para_count, f_hash = parse_docx_file(file_path)
                file_hashes.append(f_hash)
                all_locators.extend(locators)

                manifest_docs.append(
                    DossierDocument(
                        document_id=f"DOC-{f_hash[:12]}",
                        original_filename=fn,
                        file_path=str(file_path.resolve()),
                        file_hash_sha256=f_hash,
                        file_size_bytes=file_size,
                        document_role=doc_role,
                        intake_status=IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
                        page_count=1,
                        table_count=tbl_count,
                        paragraph_count=para_count,
                        ocr_status_message=f"تم استخراج {len(locators)} موقع نصي وجدولي بنجاح",
                    )
                )

            elif ext == ".pdf":
                locators, page_count, block_count, f_hash, intake_status, rationale = parse_pdf_file(file_path)
                file_hashes.append(f_hash)
                all_locators.extend(locators)

                manifest_docs.append(
                    DossierDocument(
                        document_id=f"PDF-{f_hash[:12]}",
                        original_filename=fn,
                        file_path=str(file_path.resolve()),
                        file_hash_sha256=f_hash,
                        file_size_bytes=file_size,
                        document_role=doc_role,
                        intake_status=intake_status,
                        page_count=page_count,
                        table_count=0,
                        paragraph_count=block_count,
                        ocr_status_message=rationale,
                    )
                )

            elif ext == ".csv":
                f_hash = compute_file_sha256(file_path)
                file_hashes.append(f_hash)
                manifest_docs.append(
                    DossierDocument(
                        document_id=f"CSV-{f_hash[:12]}",
                        original_filename=fn,
                        file_path=str(file_path.resolve()),
                        file_hash_sha256=f_hash,
                        file_size_bytes=file_size,
                        document_role=doc_role,
                        intake_status=IntakeExtractionStatus.SUBMITTED_AND_EXTRACTED,
                        page_count=1,
                        table_count=1,
                        paragraph_count=0,
                        ocr_status_message="ملف بيانات مجدولة CSV",
                    )
                )

        except OfficeLockFileIgnoredError:
            continue
        except Exception as e:
            logger.error(f"Error processing {fn}: {e}")
            f_hash = compute_file_sha256(file_path) if file_path.is_file() else "0" * 64
            manifest_docs.append(
                DossierDocument(
                    document_id=f"ERR-{uuid.uuid4().hex[:8]}",
                    original_filename=fn,
                    file_path=str(file_path.resolve()),
                    file_hash_sha256=f_hash,
                    file_size_bytes=file_size,
                    document_role=doc_role,
                    intake_status=IntakeExtractionStatus.EXTRACTION_FAILED,
                    ocr_status_message=str(e),
                )
            )

    manifest_hash = compute_manifest_hash(file_hashes) if file_hashes else "0" * 64
    manifest = DossierManifest(
        manifest_id=manifest_id,
        session_id=sid,
        manifest_hash_sha256=manifest_hash,
        total_documents=len(manifest_docs),
        documents=manifest_docs,
    )

    logger.info(
        f"Dossier ingestion complete: {len(manifest_docs)} documents, "
        f"{len(all_locators)} locators extracted. Manifest SHA-256: {manifest_hash[:16]}..."
    )
    return manifest, all_locators
