from dataclasses import dataclass
from typing import Any


@dataclass(frozen=True)
class ExtractionLimits:
    """Explicit, immutable resource bounds passed to document parsers and intake helpers."""

    max_payload_bytes: int = 15 * 1024 * 1024
    max_pdf_pages: int = 150
    max_pdf_blocks: int = 10000
    max_pdf_streams_inspected: int = 2000
    max_pdf_stream_decompressed_bytes: int = 1048576
    max_pdf_total_decompressed_bytes: int = 10485760
    max_docx_zip_entries: int = 1000
    max_docx_uncompressed_bytes: int = 52428800
    max_docx_paragraphs: int = 5000
    max_docx_tables: int = 200
    max_docx_rows: int = 5000
    max_docx_unique_cells: int = 15000
    max_text_lines: int = 10000
    max_extracted_chars_per_doc: int = 500000
    max_locators_per_doc: int = 5000
    max_locator_chars: int = 16000
    max_request_extracted_chars: int = 2000000
    max_request_locators: int = 15000

    @classmethod
    def from_settings(
        cls,
        cfg: Any,
        *,
        max_payload_bytes: int | None = None,
    ) -> "ExtractionLimits":
        """Builds an immutable ExtractionLimits instance from validated Settings."""
        payload_cap = (
            int(max_payload_bytes)
            if max_payload_bytes is not None
            else int(getattr(cfg, "MAX_EVIDENCE_PAYLOAD_BYTES", 15 * 1024 * 1024))
        )
        return cls(
            max_payload_bytes=payload_cap,
            max_pdf_pages=int(cfg.MAX_PDF_PAGES_PER_DOCUMENT),
            max_pdf_blocks=int(cfg.MAX_PDF_BLOCKS_PER_DOCUMENT),
            max_pdf_streams_inspected=int(cfg.MAX_PDF_STREAMS_INSPECTED),
            max_pdf_stream_decompressed_bytes=int(cfg.MAX_PDF_STREAM_DECOMPRESSED_BYTES),
            max_pdf_total_decompressed_bytes=int(cfg.MAX_PDF_TOTAL_DECOMPRESSED_BYTES),
            max_docx_zip_entries=int(cfg.MAX_DOCX_ZIP_ENTRIES),
            max_docx_uncompressed_bytes=int(cfg.MAX_DOCX_UNCOMPRESSED_BYTES),
            max_docx_paragraphs=int(cfg.MAX_DOCX_PARAGRAPHS_PER_DOCUMENT),
            max_docx_tables=int(cfg.MAX_DOCX_TABLES_PER_DOCUMENT),
            max_docx_rows=int(cfg.MAX_DOCX_ROWS_PER_DOCUMENT),
            max_docx_unique_cells=int(cfg.MAX_DOCX_UNIQUE_CELLS_PER_DOCUMENT),
            max_text_lines=int(cfg.MAX_TEXT_LINES_PER_DOCUMENT),
            max_extracted_chars_per_doc=int(cfg.MAX_EXTRACTED_CHARS_PER_DOCUMENT),
            max_locators_per_doc=int(cfg.MAX_LOCATORS_PER_DOCUMENT),
            max_locator_chars=int(cfg.MAX_LOCATOR_CHARS),
            max_request_extracted_chars=int(cfg.MAX_REQUEST_EXTRACTED_CHARS),
            max_request_locators=int(cfg.MAX_REQUEST_LOCATORS),
        )
