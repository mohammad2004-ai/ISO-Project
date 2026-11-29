#!/usr/bin/env python3
"""Validate evaluation-case JSONL using Python's standard library only.

No case dataset or source registry is bundled. For non-empty datasets, pass an
external, reviewed source registry with --sources. Unit-test sentinels are not
research observations and are never written to a dataset file.
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from collections import defaultdict
from datetime import date, datetime
from pathlib import Path
from typing import Any

SPLITS = {"development", "validation", "held_out_test", "regression_safety"}
LABELS = {
    "CONFORMING",
    "NON_CONFORMING",
    "INSUFFICIENT_EVIDENCE",
    "NOT_APPLICABLE",
    "REQUIRES_HUMAN_REVIEW",
}
CASE_CATEGORIES = {
    "supported_evidence",
    "missing_evidence",
    "insufficient_evidence",
    "conflicting_evidence",
    "incorrect_quote",
    "incorrect_locator",
    "source_mismatch",
    "not_applicable",
    "human_review_required",
    "arabic_ocr_uncertainty",
    "other",
}
DOC_TYPES = {
    "internal_audit_report",
    "internal_audit_checklist",
    "nonconformity_report",
    "corrective_or_improvement_plan",
    "iso_procedure_or_policy",
    "management_review",
    "external_audit_document",
    "questionnaire_or_survey",
    "approved_form_or_template",
    "other",
}
SHA256_RE = re.compile(r"^[0-9a-fA-F]{64}$")
CASE_ID_RE = re.compile(r"^CASE-[A-Za-z0-9][A-Za-z0-9._-]{0,79}$")
LOCATOR_TYPES = {
    "pdf_page",
    "pdf_page_range",
    "docx_paragraph",
    "docx_table_cell",
    "xlsx_cell",
    "generic_section",
    "unavailable",
}
LOCATOR_PRECISIONS = {"exact", "approximate", "unavailable"}
SOURCE_AUTHORIZATION_STATES = {"pending", "authorized", "restricted", "denied"}
SOURCE_DEIDENTIFICATION_STATES = {"pending", "completed", "verified", "not_required"}
SOURCE_PRIVACY_REVIEW_STATES = {"pending", "approved", "rejected"}

ROOT_REQUIRED = {
    "schema_version",
    "case_id",
    "split",
    "case_category",
    "criterion",
    "dossier",
    "documents",
    "gold_label",
    "expected_abstention",
    "expected_human_review",
    "rationale",
    "provenance",
    "annotations",
    "adjudication",
}
ROOT_ALLOWED = ROOT_REQUIRED


class DatasetValidationError(Exception):
    """Raised for file-level errors; record-level findings are returned as strings."""


class DuplicateJSONKeyError(ValueError):
    """Raised when any JSON object repeats a property name."""

    def __init__(self, key: str) -> None:
        self.key = key
        super().__init__(f"duplicate JSON key {key!r}")


def _reject_duplicate_object_keys(pairs: list[tuple[str, Any]]) -> dict[str, Any]:
    result: dict[str, Any] = {}
    for key, value in pairs:
        if key in result:
            raise DuplicateJSONKeyError(key)
        result[key] = value
    return result


def _strict_json_loads(text: str) -> Any:
    """Parse JSON while rejecting duplicate keys at every object depth."""
    return json.loads(text, object_pairs_hook=_reject_duplicate_object_keys)


def _is_nonempty_string(value: Any) -> bool:
    return isinstance(value, str) and bool(value.strip())


def _is_enum(value: Any, choices: set[str]) -> bool:
    return isinstance(value, str) and value in choices


def _check_object(
    value: Any,
    path: str,
    required: set[str],
    allowed: set[str],
    errors: list[str],
) -> bool:
    if not isinstance(value, dict):
        errors.append(f"{path}: expected object")
        return False
    for key in sorted(required - value.keys()):
        errors.append(f"{path}: missing required property {key!r}")
    for key in sorted(value.keys() - allowed):
        errors.append(f"{path}: unexpected property {key!r}")
    return True


def _check_string(value: Any, path: str, errors: list[str]) -> bool:
    if not _is_nonempty_string(value):
        errors.append(f"{path}: expected non-empty string")
        return False
    return True


def _check_iso_date(value: Any, path: str, errors: list[str]) -> bool:
    if not _check_string(value, path, errors):
        return False
    if not re.fullmatch(r"[0-9]{4}-[0-9]{2}-[0-9]{2}", value):
        errors.append(f"{path}: expected ISO-8601 calendar date YYYY-MM-DD")
        return False
    try:
        date.fromisoformat(value)
    except ValueError:
        errors.append(f"{path}: invalid calendar date")
        return False
    return True


def _check_string_list(value: Any, path: str, errors: list[str], *, nonempty: bool) -> list[str]:
    if not isinstance(value, list):
        errors.append(f"{path}: expected array of strings")
        return []
    if nonempty and not value:
        errors.append(f"{path}: must contain at least one item")
    seen: set[str] = set()
    result: list[str] = []
    for index, item in enumerate(value):
        item_path = f"{path}[{index}]"
        if not _check_string(item, item_path, errors):
            continue
        if item in seen:
            errors.append(f"{item_path}: duplicate value {item!r}")
        seen.add(item)
        result.append(item)
    return result


def validate_source_registry(registry: Any) -> tuple[dict[str, dict[str, Any]], list[str]]:
    """Validate a source registry and return entries keyed by source_id.

    Registry schema (v0.1) is described in INGESTION_PIPELINE_SPEC_v0.1.md.
    A source is usable by a case only when authorization and privacy gates pass.
    """
    errors: list[str] = []
    if not _check_object(
        registry,
        "source_registry",
        {"registry_version", "sources"},
        {"registry_version", "sources"},
        errors,
    ):
        return {}, errors
    if registry.get("registry_version") != "0.1":
        errors.append("source_registry.registry_version: expected '0.1'")
    sources = registry.get("sources")
    if not isinstance(sources, list):
        errors.append("source_registry.sources: expected array")
        return {}, errors

    required = {
        "source_id",
        "source_title",
        "source_version",
        "source_ref",
        "source_owner_ref",
        "rights_basis_ref",
        "authorization_status",
        "approved_for_research",
        "privacy_review_status",
        "privacy_review_ref",
        "deidentification_status",
        "deidentification_rationale",
        "approval_ref",
        "reviewed_at",
    }
    by_id: dict[str, dict[str, Any]] = {}
    allowed = required
    for index, source in enumerate(sources):
        path = f"source_registry.sources[{index}]"
        if not _check_object(source, path, required, allowed, errors):
            continue
        for field in (
            "source_id",
            "source_title",
            "source_version",
            "source_ref",
            "source_owner_ref",
            "rights_basis_ref",
            "privacy_review_ref",
            "deidentification_rationale",
            "approval_ref",
        ):
            _check_string(source.get(field), f"{path}.{field}", errors)
        _check_iso_date(source.get("reviewed_at"), f"{path}.reviewed_at", errors)
        source_id = source.get("source_id")
        if _is_nonempty_string(source_id):
            if source_id in by_id:
                errors.append(f"{path}.source_id: duplicate source_id {source_id!r}")
            else:
                by_id[source_id] = source
        if not _is_enum(source.get("authorization_status"), SOURCE_AUTHORIZATION_STATES):
            errors.append(f"{path}.authorization_status: invalid value")
        if not isinstance(source.get("approved_for_research"), bool):
            errors.append(f"{path}.approved_for_research: expected boolean")
        if not _is_enum(source.get("privacy_review_status"), SOURCE_PRIVACY_REVIEW_STATES):
            errors.append(f"{path}.privacy_review_status: invalid value")
        if not _is_enum(source.get("deidentification_status"), SOURCE_DEIDENTIFICATION_STATES):
            errors.append(f"{path}.deidentification_status: invalid value")
    return by_id, errors


def _validate_locator(locator: Any, path: str, errors: list[str]) -> bool:
    required = {"locator_type", "locator_value", "precision"}
    if not _check_object(locator, path, required, required, errors):
        return False
    locator_type = locator.get("locator_type")
    value = locator.get("locator_value")
    precision = locator.get("precision")
    locator_type_valid = _is_enum(locator_type, LOCATOR_TYPES)
    precision_valid = _is_enum(precision, LOCATOR_PRECISIONS)
    if not locator_type_valid:
        errors.append(f"{path}.locator_type: invalid value")
    if not precision_valid:
        errors.append(f"{path}.precision: invalid value")
    if not _check_string(value, f"{path}.locator_value", errors):
        return False
    if not locator_type_valid or not precision_valid:
        return True
    if precision == "unavailable":
        if locator_type != "unavailable" or value != "unavailable":
            errors.append(f"{path}: unavailable precision requires locator_type/value 'unavailable'")
        return True
    if locator_type == "unavailable":
        errors.append(f"{path}: locator_type 'unavailable' requires unavailable precision")
        return True

    patterns = {
        "pdf_page": r"^[1-9][0-9]*$",
        "pdf_page_range": r"^([1-9][0-9]*)-([1-9][0-9]*)$",
        "docx_paragraph": r"^paragraph:[1-9][0-9]*$",
        "docx_table_cell": r"^table:[1-9][0-9]*/row:[1-9][0-9]*/cell:[1-9][0-9]*$",
        "xlsx_cell": r"^.+!\$?[A-Z]{1,3}\$?[1-9][0-9]*(?::\$?[A-Z]{1,3}\$?[1-9][0-9]*)?$",
    }
    pattern = patterns.get(locator_type)
    if pattern and not re.fullmatch(pattern, value):
        errors.append(f"{path}.locator_value: invalid format for {locator_type}")
    if locator_type == "pdf_page_range" and re.fullmatch(patterns[locator_type], value):
        start, end = (int(part) for part in value.split("-", 1))
        if end < start:
            errors.append(f"{path}.locator_value: page range end precedes start")
    return True


def _validate_annotation(annotation: Any, path: str, errors: list[str]) -> None:
    required = {"annotation_id", "annotator_id", "label", "rationale", "annotated_at"}
    if not _check_object(annotation, path, required, required, errors):
        return
    for field in ("annotation_id", "annotator_id", "rationale", "annotated_at"):
        _check_string(annotation.get(field), f"{path}.{field}", errors)
    if not _is_enum(annotation.get("label"), LABELS):
        errors.append(f"{path}.label: invalid gold label")
    stamp = annotation.get("annotated_at")
    if _is_nonempty_string(stamp):
        try:
            parsed = datetime.fromisoformat(stamp.replace("Z", "+00:00"))
            if parsed.tzinfo is None:
                errors.append(f"{path}.annotated_at: timezone is required")
        except ValueError:
            errors.append(f"{path}.annotated_at: expected ISO-8601 date-time")


def _validate_case(record: Any, index: int, source_map: dict[str, dict[str, Any]], errors: list[str]) -> None:
    path = f"case[{index}]"
    if not _check_object(record, path, ROOT_REQUIRED, ROOT_ALLOWED, errors):
        return
    if record.get("schema_version") != "0.1":
        errors.append(f"{path}.schema_version: expected '0.1'")
    case_id = record.get("case_id")
    if not _check_string(case_id, f"{path}.case_id", errors) or not CASE_ID_RE.fullmatch(case_id):
        errors.append(f"{path}.case_id: expected CASE- followed by 1-80 safe identifier characters")
    split = record.get("split")
    if not _is_enum(split, SPLITS):
        errors.append(f"{path}.split: invalid split")
    if not _is_enum(record.get("case_category"), CASE_CATEGORIES):
        errors.append(f"{path}.case_category: invalid category")
    label = record.get("gold_label")
    label_valid = _is_enum(label, LABELS)
    if not label_valid:
        errors.append(f"{path}.gold_label: invalid gold label")
    if not isinstance(record.get("expected_abstention"), bool):
        errors.append(f"{path}.expected_abstention: expected boolean")
    if not isinstance(record.get("expected_human_review"), bool):
        errors.append(f"{path}.expected_human_review: expected boolean")
    _check_string(record.get("rationale"), f"{path}.rationale", errors)

    criterion = record.get("criterion")
    criterion_fields = {"standard_id", "clause_id"}
    criterion_allowed = criterion_fields | {"requirement_summary"}
    if _check_object(criterion, f"{path}.criterion", criterion_fields, criterion_allowed, errors):
        for field in criterion_fields:
            _check_string(criterion.get(field), f"{path}.criterion.{field}", errors)
        if "requirement_summary" in criterion:
            _check_string(criterion.get("requirement_summary"), f"{path}.criterion.requirement_summary", errors)

    dossier_fields = {"dossier_id", "source_family_id"}
    dossier = record.get("dossier")
    if _check_object(dossier, f"{path}.dossier", dossier_fields, dossier_fields, errors):
        for field in dossier_fields:
            _check_string(dossier.get(field), f"{path}.dossier.{field}", errors)

    provenance_fields = {
        "source_ids",
        "source_registry_version",
        "authorization_ref",
        "deidentification_status",
    }
    provenance_allowed = provenance_fields | {"lineage_ids", "derived_from_case_ids"}
    provenance = record.get("provenance")
    source_ids: list[str] = []
    case_authorization_ref: Any = None
    if _check_object(provenance, f"{path}.provenance", provenance_fields, provenance_allowed, errors):
        source_ids = _check_string_list(provenance.get("source_ids"), f"{path}.provenance.source_ids", errors, nonempty=True)
        if provenance.get("source_registry_version") != "0.1":
            errors.append(f"{path}.provenance.source_registry_version: expected '0.1'")
        case_authorization_ref = provenance.get("authorization_ref")
        _check_string(case_authorization_ref, f"{path}.provenance.authorization_ref", errors)
        if not _is_enum(provenance.get("deidentification_status"), {"completed", "verified", "not_required"}):
            errors.append(f"{path}.provenance.deidentification_status: source must pass privacy review")
        for field in ("lineage_ids", "derived_from_case_ids"):
            if field in provenance:
                valid_values = _check_string_list(
                    provenance[field], f"{path}.provenance.{field}", errors, nonempty=False
                )
                if field == "derived_from_case_ids" and isinstance(provenance[field], list):
                    for parent_index, parent_id in enumerate(provenance[field]):
                        if _is_nonempty_string(parent_id) and not CASE_ID_RE.fullmatch(parent_id):
                            errors.append(
                                f"{path}.provenance.derived_from_case_ids[{parent_index}]: invalid case ID format"
                            )

    source_approval_refs: set[str] = set()
    for source_id in source_ids:
        source = source_map.get(source_id)
        if source is None:
            errors.append(f"{path}.provenance.source_ids: undocumented source {source_id!r}")
            continue
        if source.get("authorization_status") != "authorized" or source.get("approved_for_research") is not True:
            errors.append(f"{path}.provenance.source_ids: source {source_id!r} is not approved for research")
        if source.get("privacy_review_status") != "approved":
            errors.append(f"{path}.provenance.source_ids: source {source_id!r} has no approved privacy review")
        if not _is_enum(source.get("deidentification_status"), {"completed", "verified", "not_required"}):
            errors.append(f"{path}.provenance.source_ids: source {source_id!r} has unresolved privacy review")
        if source.get("deidentification_status") == "not_required" and not _is_nonempty_string(source.get("deidentification_rationale")):
            errors.append(f"{path}.provenance.source_ids: source {source_id!r} needs a not-required rationale")
        approval_ref = source.get("approval_ref")
        if _is_nonempty_string(approval_ref):
            source_approval_refs.add(approval_ref)
            if approval_ref != case_authorization_ref:
                errors.append(
                    f"{path}.provenance.authorization_ref: does not match the registered approval for source {source_id!r}"
                )
    if len(source_approval_refs) > 1:
        errors.append(
            f"{path}.provenance.authorization_ref: all sources in one case must share the same approval reference"
        )

    documents = record.get("documents")
    document_ids: set[str] = set()
    grounded_quotes = 0
    if not isinstance(documents, list):
        errors.append(f"{path}.documents: expected array")
        documents = []
    for doc_index, document in enumerate(documents):
        doc_path = f"{path}.documents[{doc_index}]"
        required = {"document_id", "doc_type", "source_id", "file_hash_sha256", "source_locator"}
        allowed = required | {"verbatim_evidence"}
        if not _check_object(document, doc_path, required, allowed, errors):
            continue
        for field in ("document_id", "source_id"):
            _check_string(document.get(field), f"{doc_path}.{field}", errors)
        doc_id = document.get("document_id")
        if _is_nonempty_string(doc_id):
            if doc_id in document_ids:
                errors.append(f"{doc_path}.document_id: duplicate document in this case")
            document_ids.add(doc_id)
        if not _is_enum(document.get("doc_type"), DOC_TYPES):
            errors.append(f"{doc_path}.doc_type: invalid document type")
        digest = document.get("file_hash_sha256")
        if not isinstance(digest, str) or not SHA256_RE.fullmatch(digest):
            errors.append(f"{doc_path}.file_hash_sha256: expected 64 hexadecimal characters")
        locator = document.get("source_locator")
        _validate_locator(locator, f"{doc_path}.source_locator", errors)
        if "verbatim_evidence" in document:
            if _check_string(document.get("verbatim_evidence"), f"{doc_path}.verbatim_evidence", errors):
                if isinstance(locator, dict) and _is_enum(locator.get("precision"), {"exact", "approximate"}):
                    grounded_quotes += 1
        if document.get("source_id") not in source_ids:
            errors.append(f"{doc_path}.source_id: must be listed in case provenance.source_ids")

    if label_valid and label in {"CONFORMING", "NON_CONFORMING", "NOT_APPLICABLE"} and grounded_quotes == 0:
        errors.append(f"{path}: {label} requires at least one evidence excerpt with an exact or approximate locator")
    if label_valid and label == "INSUFFICIENT_EVIDENCE" and record.get("expected_abstention") is not True:
        errors.append(f"{path}: INSUFFICIENT_EVIDENCE requires expected_abstention=true")
    if label_valid and label == "REQUIRES_HUMAN_REVIEW":
        if record.get("expected_abstention") is not True:
            errors.append(f"{path}: REQUIRES_HUMAN_REVIEW requires expected_abstention=true")
        if record.get("expected_human_review") is not True:
            errors.append(f"{path}: REQUIRES_HUMAN_REVIEW requires expected_human_review=true")
    if label_valid and label in {"CONFORMING", "NON_CONFORMING", "NOT_APPLICABLE"} and record.get("expected_abstention") is not False:
        errors.append(f"{path}: a decisive label requires expected_abstention=false")

    annotations = record.get("annotations")
    annotation_ids: list[str] = []
    annotation_labels: set[str] = set()
    if not isinstance(annotations, list) or not annotations:
        errors.append(f"{path}.annotations: expected at least one immutable annotation")
        annotations = []
    for ann_index, annotation in enumerate(annotations):
        ann_path = f"{path}.annotations[{ann_index}]"
        _validate_annotation(annotation, ann_path, errors)
        if isinstance(annotation, dict):
            ann_id = annotation.get("annotation_id")
            if _is_nonempty_string(ann_id):
                if ann_id in annotation_ids:
                    errors.append(f"{ann_path}.annotation_id: duplicate annotation_id")
                annotation_ids.append(ann_id)
            if _is_enum(annotation.get("label"), LABELS):
                annotation_labels.add(annotation["label"])

    adjudication = record.get("adjudication")
    adj_required = {"status", "rationale", "reviewed_annotation_ids"}
    adj_allowed = adj_required | {"adjudicator_id", "final_label"}
    if _check_object(adjudication, f"{path}.adjudication", adj_required, adj_allowed, errors):
        status = adjudication.get("status")
        status_valid = _is_enum(status, {"not_required", "resolved", "pending"})
        if not status_valid:
            errors.append(f"{path}.adjudication.status: invalid value")
        _check_string(adjudication.get("rationale"), f"{path}.adjudication.rationale", errors)
        reviewed = _check_string_list(
            adjudication.get("reviewed_annotation_ids"),
            f"{path}.adjudication.reviewed_annotation_ids",
            errors,
            nonempty=True,
        )
        if status == "pending":
            errors.append(f"{path}.adjudication: pending cases are not evaluation-ready")
        if status == "resolved":
            _check_string(adjudication.get("adjudicator_id"), f"{path}.adjudication.adjudicator_id", errors)
            if not _is_enum(adjudication.get("final_label"), LABELS):
                errors.append(f"{path}.adjudication.final_label: invalid gold label")
            elif adjudication.get("final_label") != label:
                errors.append(f"{path}.adjudication.final_label: must equal gold_label")
        if status == "not_required" and annotation_labels and _is_enum(label, LABELS) and annotation_labels != {label}:
            errors.append(f"{path}.adjudication: disagreement requires resolved adjudication")
        if annotation_labels and len(annotation_labels) > 1 and status != "resolved":
            errors.append(f"{path}.adjudication: annotator disagreement must be adjudicated")
        if status_valid and status in {"not_required", "resolved"} and not set(annotation_ids).issubset(set(reviewed)):
            errors.append(f"{path}.adjudication.reviewed_annotation_ids: must include every original annotation")
        if status == "not_required" and annotation_labels and _is_enum(label, LABELS) and annotation_labels != {label}:
            errors.append(f"{path}.gold_label: must match unanimous annotations when adjudication is not required")


def validate_records(records: Any, source_registry: Any = None) -> list[str]:
    """Return structural, provenance, label and cross-split validation errors."""
    errors: list[str] = []
    if not isinstance(records, list):
        return ["cases: expected a list of JSONL records"]
    if not records:
        return []
    if source_registry is None:
        errors.append("source_registry: required for a non-empty case collection")
        source_map: dict[str, dict[str, Any]] = {}
    else:
        source_map, registry_errors = validate_source_registry(source_registry)
        errors.extend(registry_errors)

    case_ids: dict[str, tuple[int, dict[str, Any]]] = {}
    group_splits: dict[tuple[str, str], dict[str, set[str]]] = defaultdict(lambda: defaultdict(set))
    for index, record in enumerate(records, start=1):
        _validate_case(record, index, source_map, errors)
        if not isinstance(record, dict):
            continue
        case_id = record.get("case_id")
        split = record.get("split")
        if _is_nonempty_string(case_id):
            if case_id in case_ids:
                errors.append(f"case[{index}].case_id: duplicate case_id {case_id!r}")
            else:
                case_ids[case_id] = (index, record)
        if not _is_enum(split, SPLITS):
            continue
        dossier = record.get("dossier") if isinstance(record.get("dossier"), dict) else {}
        for token_type, token in (
            ("dossier_id", dossier.get("dossier_id")),
            ("source_family_id", dossier.get("source_family_id")),
        ):
            if _is_nonempty_string(token):
                group_splits[(token_type, token)][split].add(str(case_id))
        provenance = record.get("provenance") if isinstance(record.get("provenance"), dict) else {}
        source_ids = provenance.get("source_ids", [])
        if isinstance(source_ids, list):
            for source_id in source_ids:
                if _is_nonempty_string(source_id):
                    group_splits[("source_id", source_id)][split].add(str(case_id))
        lineage_ids = provenance.get("lineage_ids", [])
        if isinstance(lineage_ids, list):
            for token in lineage_ids:
                if _is_nonempty_string(token):
                    group_splits[("lineage_id", token)][split].add(str(case_id))
        documents = record.get("documents", [])
        if isinstance(documents, list):
            for document in documents:
                if not isinstance(document, dict):
                    continue
                for token_type, token in (
                    ("document_id", document.get("document_id")),
                    ("file_hash_sha256", document.get("file_hash_sha256")),
                ):
                    if _is_nonempty_string(token):
                        group_splits[(token_type, token.lower() if token_type == "file_hash_sha256" else token)][split].add(str(case_id))

    for (token_type, token), split_map in group_splits.items():
        if len(split_map) > 1:
            split_names = ", ".join(sorted(split_map))
            errors.append(f"split leakage: shared {token_type} {token!r} occurs in {split_names}")

    for index, record in enumerate(records, start=1):
        if not isinstance(record, dict):
            continue
        split = record.get("split")
        provenance = record.get("provenance") if isinstance(record.get("provenance"), dict) else {}
        parent_ids = provenance.get("derived_from_case_ids", [])
        if not isinstance(parent_ids, list):
            continue
        for parent_index, parent_id in enumerate(parent_ids):
            if not _is_nonempty_string(parent_id) or not CASE_ID_RE.fullmatch(parent_id):
                # The per-record pass already emitted a path-specific structural error.
                # Never use malformed JSON values as case_ids mapping keys.
                continue
            parent = case_ids.get(parent_id)
            if parent is None:
                errors.append(
                    f"case[{index}].provenance.derived_from_case_ids[{parent_index}]: unresolved parent case {parent_id!r}"
                )
            elif parent[1].get("split") != split:
                errors.append(f"case[{index}]: derived case and parent must remain in the same split")
    return errors


def read_jsonl(path: str | Path) -> tuple[list[Any], list[str]]:
    """Read JSONL without modifying it; blank lines are ignored."""
    records: list[Any] = []
    errors: list[str] = []
    file_path = Path(path)
    try:
        with file_path.open("r", encoding="utf-8") as stream:
            for line_number, line in enumerate(stream, start=1):
                if not line.strip():
                    continue
                try:
                    records.append(_strict_json_loads(line))
                except DuplicateJSONKeyError as exc:
                    errors.append(f"{file_path}:{line_number}: duplicate JSON key {exc.key!r}")
                except json.JSONDecodeError as exc:
                    errors.append(f"{file_path}:{line_number}: invalid JSON: {exc.msg}")
    except (OSError, UnicodeDecodeError) as exc:
        raise DatasetValidationError(f"cannot read cases file {file_path}: {exc}") from exc
    return records, errors


def read_source_registry(path: str | Path) -> Any:
    file_path = Path(path)
    try:
        return _strict_json_loads(file_path.read_text(encoding="utf-8"))
    except DuplicateJSONKeyError as exc:
        raise DatasetValidationError(
            f"source registry {file_path}: duplicate JSON key {exc.key!r} (exact character position unavailable)"
        ) from exc
    except (OSError, UnicodeDecodeError) as exc:
        raise DatasetValidationError(f"cannot read source registry {file_path}: {exc}") from exc
    except json.JSONDecodeError as exc:
        raise DatasetValidationError(
            f"invalid source registry JSON at {file_path}:{exc.lineno}:{exc.colno}: {exc.msg}"
        ) from exc


def validate_files(cases_path: str | Path, sources_path: str | Path | None = None) -> tuple[int, list[str]]:
    records, errors = read_jsonl(cases_path)
    registry = read_source_registry(sources_path) if sources_path is not None else None
    errors.extend(validate_records(records, registry))
    return len(records), errors


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Validate a research case JSONL and its source registry.")
    parser.add_argument("--cases", required=True, help="Path to JSONL cases; an empty file is allowed and validates zero cases.")
    parser.add_argument("--sources", help="Path to reviewed source registry JSON; required for non-empty case files.")
    args = parser.parse_args(argv)
    try:
        count, errors = validate_files(args.cases, args.sources)
    except DatasetValidationError as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        return 2
    if errors:
        for error in errors:
            print(f"ERROR: {error}", file=sys.stderr)
        print(f"INVALID: {count} case record(s) inspected; {len(errors)} finding(s)", file=sys.stderr)
        return 1
    if count == 0:
        print("VALID EMPTY COLLECTION: 0 case records; no dataset data was validated or created.")
    else:
        print(f"VALID: {count} case record(s) passed structural, provenance, label and split checks.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
