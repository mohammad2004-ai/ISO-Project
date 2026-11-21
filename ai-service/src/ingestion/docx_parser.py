from pathlib import Path
from typing import Any, List, Optional, Set, Tuple, Union
import zipfile
import zlib
import docx

from src.core.cancellation import AnalysisCancelledError
from src.core.exceptions import (
    ExtractionLimitExceededError,
    IngestionError,
    OfficeLockFileIgnoredError,
)
from src.core.extraction_limits import ExtractionLimits
from src.core.models import SourceLocator
from src.core.normalization import normalize_arabic_for_search
from src.ingestion.hasher import compute_file_sha256

_MEMBER_READ_CHUNK_BYTES = 65536
_SUPPORTED_ZIP_METHODS = (zipfile.ZIP_STORED, zipfile.ZIP_DEFLATED)
_ENCRYPTION_FLAG_MASK = 0x2041  # bit 0: encrypted, bit 6: strong encryption, bit 13: CD encryption
_MAX_DOCX_NESTED_DEPTH = 4


def _preflight_docx_zip(
    p: Path,
    *,
    doc_id: str,
    limits: ExtractionLimits,
    cancellation: Optional[Any],
) -> None:
    """Validates a DOCX archive using stdlib zipfile public APIs before XML parsing.

    Limitation (CPython 3.11.9): ZipExtFile bounds reads by the declared ZipInfo.file_size
    (_left), so a deliberately underreported Central Directory size truncates member output
    at file_size rather than reading trailing physical DEFLATE bytes. Both preflight and
    python-docx use stdlib ZipFile and therefore share this internal-V1 accepted boundary.
    """
    try:
        with zipfile.ZipFile(p, "r") as zf:
            entries = zf.infolist()
            if len(entries) > limits.max_docx_zip_entries:
                raise ExtractionLimitExceededError(
                    "EXTRACTION_LIMIT_DOCX_ZIP_ENTRIES",
                    f"DOCX '{p.name}' has {len(entries)} ZIP entries; maximum is {limits.max_docx_zip_entries}.",
                    limit_name="MAX_DOCX_ZIP_ENTRIES",
                    observed_value=len(entries),
                    max_allowed=limits.max_docx_zip_entries,
                    document_id=doc_id,
                    filename=p.name,
                )

            seen_names: Set[str] = set()
            seen_orig_names: Set[str] = set()
            declared_total = 0

            for info in entries:
                if cancellation is not None:
                    cancellation.raise_if_cancelled()

                if "\x00" in info.filename or "\x00" in info.orig_filename:
                    raise IngestionError(f"DOCX '{p.name}' contains NUL byte in ZIP member filename.")

                if info.filename in seen_names or info.orig_filename in seen_orig_names:
                    raise IngestionError(
                        f"DOCX '{p.name}' contains duplicate ZIP member '{info.filename}'."
                    )
                seen_names.add(info.filename)
                seen_orig_names.add(info.orig_filename)

                if info.flag_bits & _ENCRYPTION_FLAG_MASK:
                    raise IngestionError(
                        f"DOCX '{p.name}' contains encrypted ZIP member '{info.filename}'."
                    )

                if info.compress_type not in _SUPPORTED_ZIP_METHODS:
                    raise IngestionError(
                        f"DOCX '{p.name}' uses unsupported ZIP compression method "
                        f"({info.compress_type}) in '{info.filename}'."
                    )

                if info.file_size > limits.max_docx_uncompressed_bytes:
                    raise ExtractionLimitExceededError(
                        "EXTRACTION_LIMIT_DOCX_UNCOMPRESSED_SIZE",
                        f"DOCX '{p.name}' member '{info.filename}' declared size "
                        f"({info.file_size} bytes) exceeds limit ({limits.max_docx_uncompressed_bytes} bytes).",
                        limit_name="MAX_DOCX_UNCOMPRESSED_BYTES",
                        observed_value=info.file_size,
                        max_allowed=limits.max_docx_uncompressed_bytes,
                        document_id=doc_id,
                        filename=p.name,
                    )

                declared_total += info.file_size
                if declared_total > limits.max_docx_uncompressed_bytes:
                    raise ExtractionLimitExceededError(
                        "EXTRACTION_LIMIT_DOCX_UNCOMPRESSED_SIZE",
                        f"DOCX '{p.name}' aggregate declared uncompressed size "
                        f"({declared_total} bytes) exceeds limit ({limits.max_docx_uncompressed_bytes} bytes).",
                        limit_name="MAX_DOCX_UNCOMPRESSED_BYTES",
                        observed_value=declared_total,
                        max_allowed=limits.max_docx_uncompressed_bytes,
                        document_id=doc_id,
                        filename=p.name,
                    )

            if "[Content_Types].xml" not in seen_names or "word/document.xml" not in seen_names:
                raise IngestionError(
                    f"الملف '{p.name}' لا يحتوي على بنية Word OOXML صالحة ([Content_Types].xml / word/document.xml)."
                )

            total_observed = 0
            for info in entries:
                if cancellation is not None:
                    cancellation.raise_if_cancelled()
                entry_observed = 0
                with zf.open(info, "r") as member_stream:
                    while True:
                        if cancellation is not None:
                            cancellation.raise_if_cancelled()
                        chunk = member_stream.read(_MEMBER_READ_CHUNK_BYTES)
                        if not chunk:
                            break
                        entry_observed += len(chunk)
                        total_observed += len(chunk)
                        if (
                            entry_observed > limits.max_docx_uncompressed_bytes
                            or total_observed > limits.max_docx_uncompressed_bytes
                        ):
                            raise ExtractionLimitExceededError(
                                "EXTRACTION_LIMIT_DOCX_UNCOMPRESSED_SIZE",
                                f"DOCX '{p.name}' observed uncompressed size exceeds limit "
                                f"({limits.max_docx_uncompressed_bytes} bytes).",
                                limit_name="MAX_DOCX_UNCOMPRESSED_BYTES",
                                observed_value=max(entry_observed, total_observed),
                                max_allowed=limits.max_docx_uncompressed_bytes,
                                document_id=doc_id,
                                filename=p.name,
                            )
    except (AnalysisCancelledError, ExtractionLimitExceededError, IngestionError):
        raise
    except (zipfile.BadZipFile, NotImplementedError, RuntimeError, EOFError, zlib.error, OSError) as exc:
        raise IngestionError(f"فشل التحقق من حزمة ملف الوورد '{p.name}': {exc}") from exc


def parse_docx_file(
    file_path: Union[str, Path],
    document_id: Optional[str] = None,
    cancellation: Optional[Any] = None,
    limits: Optional[ExtractionLimits] = None,
) -> Tuple[List[SourceLocator], int, int, str]:
    """Parses a Word (.docx) document with bounded ZIP preflight and OOXML traversal.

    CRITICAL RULES:
      1. If the file begins with '~$', it is an MS Office lock file. Raises OfficeLockFileIgnoredError.
      2. Preflights the ZIP package via stdlib zipfile within configured limits before python-docx.
      3. Preserves exact verbatim_text without any modification.
      4. Assigns globally unique depth-first table_index across flat and nested tables while
         deduplicating merged cells by underlying cell._tc element.

    Returns:
      (locators_list, table_count, paragraph_count, file_hash_sha256)
    """
    p = Path(file_path)
    if not p.is_file():
        raise FileNotFoundError(f"DOCX file not found: {file_path}")

    # Check for temporary MS Office lock file
    if p.name.startswith("~$"):
        raise OfficeLockFileIgnoredError(
            f"الملف '{p.name}' هو ملف قفل مؤقت (lock file) من مايكروسوفت وورد ويتم تجاهله تلقائياً"
        )

    if cancellation is not None:
        cancellation.raise_if_cancelled()

    active_limits = limits or ExtractionLimits()
    file_size = p.stat().st_size
    if file_size > active_limits.max_payload_bytes:
        raise ExtractionLimitExceededError(
            "EXTRACTION_LIMIT_DOCX_FILE_SIZE",
            f"DOCX '{p.name}' size ({file_size} bytes) exceeds limit ({active_limits.max_payload_bytes} bytes).",
            limit_name="MAX_EVIDENCE_PAYLOAD_BYTES",
            observed_value=file_size,
            max_allowed=active_limits.max_payload_bytes,
            document_id=document_id,
            filename=p.name,
        )

    file_hash = compute_file_sha256(p)
    doc_id = document_id or f"DOC-{file_hash[:12]}"

    _preflight_docx_zip(
        p,
        doc_id=doc_id,
        limits=active_limits,
        cancellation=cancellation,
    )

    doc = None
    try:
        with open(p, "rb") as docx_stream:
            try:
                doc = docx.Document(docx_stream)
            except Exception as e:
                raise IngestionError(f"فشل في فتح ملف الوورد '{p.name}': {e}") from e

            locators: List[SourceLocator] = []
            total_chars = 0
            total_paragraphs = 0
            total_tables = 0
            total_rows = 0
            unique_cells = 0
            next_table_index = 0
            seen_tc: Set[Any] = set()

            def _append_locator(
                raw_text: str,
                *,
                table_index: Optional[int],
                row_index: Optional[int],
                cell_index: Optional[int],
                paragraph_index: Optional[int],
            ) -> None:
                nonlocal total_chars
                if not raw_text:
                    return
                if len(raw_text) > active_limits.max_locator_chars:
                    raise ExtractionLimitExceededError(
                        "EXTRACTION_LIMIT_LOCATOR_CHARS",
                        f"DOCX '{p.name}' locator length ({len(raw_text)} chars) exceeds limit ({active_limits.max_locator_chars}).",
                        limit_name="MAX_LOCATOR_CHARS",
                        observed_value=len(raw_text),
                        max_allowed=active_limits.max_locator_chars,
                        document_id=doc_id,
                        filename=p.name,
                    )
                if total_chars + len(raw_text) > active_limits.max_extracted_chars_per_doc:
                    raise ExtractionLimitExceededError(
                        "EXTRACTION_LIMIT_DOCUMENT_CHARS",
                        f"DOCX '{p.name}' extracted characters exceed limit ({active_limits.max_extracted_chars_per_doc}).",
                        limit_name="MAX_EXTRACTED_CHARS_PER_DOCUMENT",
                        observed_value=total_chars + len(raw_text),
                        max_allowed=active_limits.max_extracted_chars_per_doc,
                        document_id=doc_id,
                        filename=p.name,
                    )
                if len(locators) + 1 > active_limits.max_locators_per_doc:
                    raise ExtractionLimitExceededError(
                        "EXTRACTION_LIMIT_DOCUMENT_LOCATORS",
                        f"DOCX '{p.name}' locator count exceeds limit ({active_limits.max_locators_per_doc}).",
                        limit_name="MAX_LOCATORS_PER_DOCUMENT",
                        observed_value=len(locators) + 1,
                        max_allowed=active_limits.max_locators_per_doc,
                        document_id=doc_id,
                        filename=p.name,
                    )
                norm_text = normalize_arabic_for_search(raw_text)
                locators.append(
                    SourceLocator(
                        document_id=doc_id,
                        original_filename=p.name,
                        file_hash_sha256=file_hash,
                        page_number=1,
                        table_index=table_index,
                        row_index=row_index,
                        cell_index=cell_index,
                        paragraph_index=paragraph_index,
                        verbatim_text=raw_text,
                        normalized_text=norm_text,
                    )
                )
                total_chars += len(raw_text)

            # 1. Extract top-level paragraphs
            top_paragraph_count = len(doc.paragraphs)
            for p_idx, para in enumerate(doc.paragraphs):
                if cancellation is not None:
                    cancellation.raise_if_cancelled()
                total_paragraphs += 1
                if total_paragraphs > active_limits.max_docx_paragraphs:
                    raise ExtractionLimitExceededError(
                        "EXTRACTION_LIMIT_DOCX_PARAGRAPHS",
                        f"DOCX '{p.name}' paragraph count exceeds limit ({active_limits.max_docx_paragraphs}).",
                        limit_name="MAX_DOCX_PARAGRAPHS_PER_DOCUMENT",
                        observed_value=total_paragraphs,
                        max_allowed=active_limits.max_docx_paragraphs,
                        document_id=doc_id,
                        filename=p.name,
                    )
                _append_locator(
                    para.text.strip(),
                    table_index=None,
                    row_index=None,
                    cell_index=None,
                    paragraph_index=p_idx,
                )

            # 2. Extract tables recursively (depth-first unique table_index + merged cell._tc dedup)
            def _process_table(tbl: Any, depth: int) -> None:
                nonlocal total_tables, total_rows, unique_cells, total_paragraphs, next_table_index
                if cancellation is not None:
                    cancellation.raise_if_cancelled()
                if depth > _MAX_DOCX_NESTED_DEPTH:
                    raise ExtractionLimitExceededError(
                        "EXTRACTION_LIMIT_DOCX_NESTED_DEPTH",
                        f"DOCX '{p.name}' table nesting depth ({depth}) exceeds limit ({_MAX_DOCX_NESTED_DEPTH}).",
                        limit_name="MAX_DOCX_NESTED_DEPTH",
                        observed_value=depth,
                        max_allowed=_MAX_DOCX_NESTED_DEPTH,
                        document_id=doc_id,
                        filename=p.name,
                    )
                total_tables += 1
                if total_tables > active_limits.max_docx_tables:
                    raise ExtractionLimitExceededError(
                        "EXTRACTION_LIMIT_DOCX_TABLES",
                        f"DOCX '{p.name}' table count exceeds limit ({active_limits.max_docx_tables}).",
                        limit_name="MAX_DOCX_TABLES_PER_DOCUMENT",
                        observed_value=total_tables,
                        max_allowed=active_limits.max_docx_tables,
                        document_id=doc_id,
                        filename=p.name,
                    )
                current_table_idx = next_table_index
                next_table_index += 1

                for r_idx, row in enumerate(tbl.rows):
                    if cancellation is not None:
                        cancellation.raise_if_cancelled()
                    total_rows += 1
                    if total_rows > active_limits.max_docx_rows:
                        raise ExtractionLimitExceededError(
                            "EXTRACTION_LIMIT_DOCX_ROWS",
                            f"DOCX '{p.name}' row count exceeds limit ({active_limits.max_docx_rows}).",
                            limit_name="MAX_DOCX_ROWS_PER_DOCUMENT",
                            observed_value=total_rows,
                            max_allowed=active_limits.max_docx_rows,
                            document_id=doc_id,
                            filename=p.name,
                        )
                    for c_idx, cell in enumerate(row.cells):
                        tc = cell._tc
                        if tc in seen_tc:
                            continue
                        seen_tc.add(tc)
                        unique_cells += 1
                        if unique_cells > active_limits.max_docx_unique_cells:
                            raise ExtractionLimitExceededError(
                                "EXTRACTION_LIMIT_DOCX_CELLS",
                                f"DOCX '{p.name}' unique cell count exceeds limit ({active_limits.max_docx_unique_cells}).",
                                limit_name="MAX_DOCX_UNIQUE_CELLS_PER_DOCUMENT",
                                observed_value=unique_cells,
                                max_allowed=active_limits.max_docx_unique_cells,
                                document_id=doc_id,
                                filename=p.name,
                            )
                        total_paragraphs += len(cell.paragraphs)
                        if total_paragraphs > active_limits.max_docx_paragraphs:
                            raise ExtractionLimitExceededError(
                                "EXTRACTION_LIMIT_DOCX_PARAGRAPHS",
                                f"DOCX '{p.name}' paragraph count exceeds limit ({active_limits.max_docx_paragraphs}).",
                                limit_name="MAX_DOCX_PARAGRAPHS_PER_DOCUMENT",
                                observed_value=total_paragraphs,
                                max_allowed=active_limits.max_docx_paragraphs,
                                document_id=doc_id,
                                filename=p.name,
                            )
                        _append_locator(
                            cell.text.strip(),
                            table_index=current_table_idx,
                            row_index=r_idx,
                            cell_index=c_idx,
                            paragraph_index=None,
                        )
                        for nested_tbl in cell.tables:
                            _process_table(nested_tbl, depth + 1)

            for tbl in doc.tables:
                _process_table(tbl, depth=0)

            return locators, total_tables, top_paragraph_count, file_hash
    finally:
        # python-docx Document has no .close(); the `with open(...)` block above
        # guarantees the underlying OS file stream is closed on all exit paths.
        doc = None
