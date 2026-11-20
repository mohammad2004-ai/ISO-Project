from pathlib import Path
from typing import Any, List, Optional, Tuple, Union
import docx

from src.core.exceptions import OfficeLockFileIgnoredError, IngestionError
from src.core.models import SourceLocator
from src.core.normalization import normalize_arabic_for_search
from src.ingestion.hasher import compute_file_sha256


def parse_docx_file(
    file_path: Union[str, Path],
    document_id: Optional[str] = None,
    cancellation: Optional[Any] = None,
) -> Tuple[List[SourceLocator], int, int, str]:
    """Parses a Word (.docx) document, extracting paragraphs and table cells into SourceLocators.

    CRITICAL RULES:
      1. If the file begins with '~$', it is an MS Office lock file. Raises OfficeLockFileIgnoredError.
      2. Preserves exact verbatim_text without any modification.
      3. Normalizes Arabic text exclusively for the normalized_text field.
      4. Assigns exact 0-indexed table, row, cell, and paragraph coordinates.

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

    file_hash = compute_file_sha256(p)
    doc_id = document_id or f"DOC-{file_hash[:12]}"

    doc = None
    try:
        with open(p, "rb") as docx_stream:
            try:
                doc = docx.Document(docx_stream)
            except Exception as e:
                raise IngestionError(f"فشل في فتح ملف الوورد '{p.name}': {e}") from e

            locators: List[SourceLocator] = []

            # 1. Extract regular paragraphs
            paragraph_count = len(doc.paragraphs)
            for p_idx, para in enumerate(doc.paragraphs):
                if cancellation is not None:
                    cancellation.raise_if_cancelled()
                raw_text = para.text.strip()
                if not raw_text:
                    continue
                norm_text = normalize_arabic_for_search(raw_text)
                locators.append(
                    SourceLocator(
                        document_id=doc_id,
                        original_filename=p.name,
                        file_hash_sha256=file_hash,
                        page_number=1,
                        table_index=None,
                        row_index=None,
                        cell_index=None,
                        paragraph_index=p_idx,
                        verbatim_text=raw_text,
                        normalized_text=norm_text,
                    )
                )

            # 2. Extract tables, rows, and cells
            table_count = len(doc.tables)
            for t_idx, tbl in enumerate(doc.tables):
                if cancellation is not None:
                    cancellation.raise_if_cancelled()
                for r_idx, row in enumerate(tbl.rows):
                    if cancellation is not None:
                        cancellation.raise_if_cancelled()
                    for c_idx, cell in enumerate(row.cells):
                        raw_cell_text = cell.text.strip()
                        if not raw_cell_text:
                            continue
                        norm_cell_text = normalize_arabic_for_search(raw_cell_text)
                        locators.append(
                            SourceLocator(
                                document_id=doc_id,
                                original_filename=p.name,
                                file_hash_sha256=file_hash,
                                page_number=1,
                                table_index=t_idx,
                                row_index=r_idx,
                                cell_index=c_idx,
                                paragraph_index=None,
                                verbatim_text=raw_cell_text,
                                normalized_text=norm_cell_text,
                            )
                        )

            return locators, table_count, paragraph_count, file_hash
    finally:
        # python-docx Document has no .close(); the `with open(...)` block above
        # guarantees the underlying OS file stream is closed on all exit paths.
        doc = None
