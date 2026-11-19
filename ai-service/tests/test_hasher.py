import pytest
from src.ingestion.hasher import compute_file_sha256, compute_string_sha256, compute_manifest_hash


def test_string_sha256():
    h1 = compute_string_sha256("جامعة الزرقاء")
    h2 = compute_string_sha256("جامعة الزرقاء")
    assert h1 == h2
    assert len(h1) == 64


def test_manifest_hash_determinism():
    list_a = ["abc123hash", "def456hash", "789xyzhash"]
    list_b = ["789xyzhash", "abc123hash", "def456hash"]  # Different order
    # compute_manifest_hash sorts the input, so order must not matter
    assert compute_manifest_hash(list_a) == compute_manifest_hash(list_b)


def test_file_sha256(tmp_path):
    f = tmp_path / "test.txt"
    f.write_text("Hello Zarqa", encoding="utf-8")
    h = compute_file_sha256(f)
    assert len(h) == 64
    assert h == compute_string_sha256("Hello Zarqa")
