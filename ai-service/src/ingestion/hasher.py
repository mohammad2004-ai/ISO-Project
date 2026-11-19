import hashlib
from pathlib import Path
from typing import List, Union


def compute_file_sha256(file_path: Union[str, Path]) -> str:
    """Computes SHA-256 hash of a file by streaming 64KB blocks."""
    p = Path(file_path)
    if not p.is_file():
        raise FileNotFoundError(f"File not found for hash calculation: {file_path}")

    hasher = hashlib.sha256()
    with open(p, "rb") as f:
        while chunk := f.read(65536):
            hasher.update(chunk)
    return hasher.hexdigest()


def compute_string_sha256(content: str) -> str:
    """Computes SHA-256 hash of a UTF-8 string."""
    return hashlib.sha256(content.encode("utf-8")).hexdigest()


def compute_manifest_hash(document_hashes: List[str]) -> str:
    """Computes a deterministic manifest hash from a list of document SHA-256 hashes.

    The hashes are sorted to ensure determinism regardless of file read order.
    """
    sorted_hashes = sorted(document_hashes)
    combined = "|".join(sorted_hashes)
    return hashlib.sha256(combined.encode("utf-8")).hexdigest()
