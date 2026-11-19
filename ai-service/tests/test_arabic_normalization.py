import pytest
from src.core.normalization import normalize_arabic_for_search


def test_diacritic_and_tatweel_stripping():
    raw = "تَدْقِيقٌ دَاخِلِيٌّ"
    norm = normalize_arabic_for_search(raw)
    assert norm == "تدقيق داخلي"


def test_tatweel_removal():
    raw = "نــــظـــام الـــجـــودة"
    norm = normalize_arabic_for_search(raw)
    assert norm == "نظام الجوده"


def test_alef_and_hamza_unification():
    raw = "إدارة الأقسام والبرامج الأكاديمية"
    norm = normalize_arabic_for_search(raw)
    assert "اداره" in norm
    assert "الاقسام" in norm
    assert "الاكاديميه" in norm


def test_taa_marbuta_normalization():
    raw = "السياسة التعليمية"
    norm = normalize_arabic_for_search(raw)
    assert norm == "السياسه التعليميه"


def test_raw_text_immutability():
    """CRITICAL INVARIANT: Normalization must NEVER mutate the caller's raw text string."""
    raw = "تَدْقِيقٌ شَامِلٌ لِكُلِّيَّةِ تكنولوجيا المعلومات"
    original_copy = str(raw)
    norm = normalize_arabic_for_search(raw)
    assert raw == original_copy
    assert norm != raw
    assert "تدقيق شامل لكليه" in norm
