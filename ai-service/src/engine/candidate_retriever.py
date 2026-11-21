import math
from typing import List, Optional, Tuple
from rapidfuzz import fuzz

from config.logging_config import logger
from config.settings import settings
from src.core.models import ApplicableCriterion, SourceLocator
from src.core.normalization import normalize_arabic_for_search


def _validate_similarity_threshold(value: float) -> float:
    """Validates that similarity threshold is a finite float in [0.0, 1.0]."""
    if isinstance(value, bool) or not isinstance(value, (int, float)):
        raise ValueError(
            f"Invalid min_similarity_threshold={value!r}: must be a finite number between 0.0 and 1.0."
        )
    numeric = float(value)
    if not math.isfinite(numeric) or not (0.0 <= numeric <= 1.0):
        raise ValueError(
            f"Invalid min_similarity_threshold={value!r}: must be a finite number between 0.0 and 1.0."
        )
    return numeric


class CandidateRetriever:
    """Retrieves candidate evidence locators for audit criteria using token-based similarity.

    CRITICAL ARCHITECTURAL INVARIANT:
      Text similarity is strictly an indexing and candidate-retrieval mechanism.
      A high text match score (even 1.00) NEVER constitutes proof of ISO compliance.
      Compliance decisions require substantive adequacy assessment and auditor judgment.
    """

    def __init__(self, min_similarity_threshold: Optional[float] = None, max_candidates_per_criterion: int = 5):
        self._explicit_min_similarity_threshold: Optional[float] = (
            _validate_similarity_threshold(min_similarity_threshold)
            if min_similarity_threshold is not None
            else None
        )
        self.max_candidates_per_criterion = max_candidates_per_criterion

    @property
    def min_similarity_threshold(self) -> float:
        if self._explicit_min_similarity_threshold is not None:
            return self._explicit_min_similarity_threshold
        return _validate_similarity_threshold(settings.CANDIDATE_SIMILARITY_THRESHOLD)

    @min_similarity_threshold.setter
    def min_similarity_threshold(self, value: Optional[float]) -> None:
        self._explicit_min_similarity_threshold = (
            _validate_similarity_threshold(value) if value is not None else None
        )

    def retrieve_candidates(
        self,
        criterion: ApplicableCriterion,
        dossier_locators: List[SourceLocator],
        excluded_document_ids: Optional[set] = None,
    ) -> Tuple[List[SourceLocator], float, List[str]]:
        """Searches all dossier locators for candidates matching the criterion.

        Returns:
          (top_locators, max_similarity_observed, queries_executed)
        """
        if not dossier_locators:
            return [], 0.0, []

        queries: List[str] = [criterion.criteria_text_normalized]
        if criterion.expected_evidence_hint:
            queries.append(normalize_arabic_for_search(criterion.expected_evidence_hint))

        scored_candidates: List[Tuple[float, SourceLocator]] = []
        max_score = 0.0

        for loc in dossier_locators:
            if excluded_document_ids and loc.document_id in excluded_document_ids:
                continue

            loc_text = loc.normalized_text
            if not loc_text or len(loc_text) < 3:
                continue

            # Compute multi-query token similarity
            best_query_score = 0.0
            for q in queries:
                if not q:
                    continue
                # token_set_ratio is robust to word re-ordering and extra words
                score_raw = fuzz.token_set_ratio(q, loc_text) / 100.0
                if score_raw > best_query_score:
                    best_query_score = score_raw

            if best_query_score > max_score:
                max_score = best_query_score

            if best_query_score >= self.min_similarity_threshold:
                scored_candidates.append((best_query_score, loc))

        # Sort descending by score
        scored_candidates.sort(key=lambda x: x[0], reverse=True)

        # Take top-K unique locators
        seen_keys = set()
        top_locators: List[SourceLocator] = []
        for score, loc in scored_candidates:
            # Deduplicate by document + location coordinates
            key = (
                loc.document_id,
                loc.page_number,
                loc.table_index,
                loc.row_index,
                getattr(loc, "cell_index", None),
                loc.paragraph_index,
            )
            if key not in seen_keys:
                seen_keys.add(key)
                top_locators.append(loc)
                if len(top_locators) >= self.max_candidates_per_criterion:
                    break

        return top_locators, round(max_score, 4), queries
