import re

# Arabic diacritics (Tashkeel) regex: Fatha, Damma, Kasra, Sukun, Shadda, Tanween
ARABIC_DIACRITICS_RE = re.compile(r"[\u064B-\u0652\u0670\u0640]")

# Hamza normalization mappings
ALEF_VARIANTS_RE = re.compile(r"[إأآٱ]")
YAA_VARIANTS_RE = re.compile(r"[ى]")
TAA_MARBUTA_RE = re.compile(r"[ة]")
WHITESPACE_RE = re.compile(r"\s+")


def normalize_arabic_for_search(text: str) -> str:
    """Normalizes Arabic text solely for retrieval and matching.

    CRITICAL INVARIANT: This function does NOT alter the original verbatim text.
    The caller must store the raw verbatim text untouched in SourceLocator.verbatim_text,
    and only use this function to populate SourceLocator.normalized_text.

    Transformations:
      1. Strips Tashkeel (diacritics: Fatha, Damma, Kasra, Tanween, Sukun, Shadda).
      2. Strips Tatweel (Kashida: \u0640).
      3. Normalizes Alef variants (إ, أ, آ, ٱ -> ا).
      4. Normalizes Yaa variants (ى -> ي).
      5. Normalizes Taa Marbuta (ة -> ه) for flexible fuzzy search.
      6. Collapses redundant whitespace.
    """
    if not text:
        return ""

    # Strip diacritics & tatweel
    s = ARABIC_DIACRITICS_RE.sub("", text)

    # Normalize letter forms
    s = ALEF_VARIANTS_RE.sub("ا", s)
    s = YAA_VARIANTS_RE.sub("ي", s)
    s = TAA_MARBUTA_RE.sub("ه", s)

    # Collapse whitespace and strip
    s = WHITESPACE_RE.sub(" ", s).strip()
    return s
