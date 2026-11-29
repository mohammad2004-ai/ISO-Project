"""Unit tests for validate_dataset.py.

All records and registry entries below are TEST-ONLY in-memory sentinels. They
are not research observations and are never written into a dataset or JSONL file.
"""
from __future__ import annotations

import json
import sys
import tempfile
import unittest
from pathlib import Path

WORKSPACE = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(WORKSPACE))

from validate_dataset import read_jsonl, validate_records  # noqa: E402


TEST_SOURCE_ID = "TEST-SOURCE-ONLY-NOT-A-REAL-SOURCE"
TEST_AUTH_REF = "TEST-ONLY-NOT-A-REAL-AUTHORIZATION"


def test_registry() -> dict:
    return {
        "registry_version": "0.1",
        "sources": [
            {
                "source_id": TEST_SOURCE_ID,
                "source_title": "TEST FIXTURE ONLY",
                "source_version": "TEST FIXTURE ONLY",
                "source_ref": "TEST FIXTURE ONLY",
                "rights_basis_ref": TEST_AUTH_REF,
                "authorization_status": "authorized",
                "approved_for_research": True,
                "deidentification_status": "verified",
                "deidentification_rationale": "TEST FIXTURE ONLY; no real source was reviewed.",
                "approval_ref": TEST_AUTH_REF,
            }
        ],
    }


def test_case(
    case_id: str = "CASE-TEST-001",
    split: str = "development",
    *,
    family_id: str = "TEST-FAMILY-A",
    dossier_id: str = "TEST-DOSSIER-A",
    document_id: str = "TEST-DOCUMENT-A",
    digest: str = "a" * 64,
) -> dict:
    return {
        "schema_version": "0.1",
        "case_id": case_id,
        "split": split,
        "case_category": "supported_evidence",
        "criterion": {
            "standard_id": "TEST STANDARD ONLY",
            "clause_id": "TEST CLAUSE ONLY",
            "requirement_summary": "TEST FIXTURE ONLY; not a research claim.",
        },
        "dossier": {"dossier_id": dossier_id, "source_family_id": family_id},
        "documents": [
            {
                "document_id": document_id,
                "doc_type": "internal_audit_report",
                "source_id": TEST_SOURCE_ID,
                "file_hash_sha256": digest,
                "source_locator": {
                    "locator_type": "pdf_page",
                    "locator_value": "1",
                    "precision": "exact",
                },
                "verbatim_evidence": "TEST FIXTURE ONLY; not source evidence.",
            }
        ],
        "gold_label": "CONFORMING",
        "expected_abstention": False,
        "expected_human_review": False,
        "rationale": "TEST FIXTURE ONLY; not a research observation.",
        "provenance": {
            "source_ids": [TEST_SOURCE_ID],
            "source_registry_version": "0.1",
            "authorization_ref": TEST_AUTH_REF,
            "deidentification_status": "verified",
            "lineage_ids": [family_id],
            "derived_from_case_ids": [],
        },
        "annotations": [
            {
                "annotation_id": f"TEST-ANNOTATION-{case_id}",
                "annotator_id": "TEST-ANNOTATOR-PSEUDONYM",
                "label": "CONFORMING",
                "rationale": "TEST FIXTURE ONLY.",
                "annotated_at": "2026-01-01T00:00:00Z",
            }
        ],
        "adjudication": {
            "status": "not_required",
            "rationale": "TEST FIXTURE ONLY; unanimous sentinel annotations.",
            "reviewed_annotation_ids": [f"TEST-ANNOTATION-{case_id}"],
        },
    }


class DatasetValidatorTests(unittest.TestCase):
    def setUp(self) -> None:
        self.registry = test_registry()

    def test_accepts_structurally_valid_test_only_record(self) -> None:
        self.assertEqual(validate_records([test_case()], self.registry), [])

    def test_empty_collection_is_valid_without_registry(self) -> None:
        self.assertEqual(validate_records([], None), [])

    def test_rejects_nonempty_collection_without_registry(self) -> None:
        errors = validate_records([test_case()], None)
        self.assertTrue(any("source_registry: required" in error for error in errors))

    def test_rejects_invalid_sha256(self) -> None:
        record = test_case()
        record["documents"][0]["file_hash_sha256"] = "not-a-hash"
        errors = validate_records([record], self.registry)
        self.assertTrue(any("file_hash_sha256" in error for error in errors))

    def test_rejects_invalid_locator(self) -> None:
        record = test_case()
        record["documents"][0]["source_locator"]["locator_value"] = "page one"
        errors = validate_records([record], self.registry)
        self.assertTrue(any("invalid format for pdf_page" in error for error in errors))

    def test_rejects_decisive_label_with_unavailable_quote_locator(self) -> None:
        record = test_case()
        record["documents"][0]["source_locator"] = {
            "locator_type": "unavailable",
            "locator_value": "unavailable",
            "precision": "unavailable",
        }
        errors = validate_records([record], self.registry)
        self.assertTrue(any("requires at least one evidence excerpt" in error for error in errors))

    def test_rejects_unhashable_enum_input_without_crashing(self) -> None:
        record = test_case()
        record["split"] = ["development"]
        record["gold_label"] = ["CONFORMING"]
        record["case_category"] = {"unexpected": "object"}
        errors = validate_records([record], self.registry)
        self.assertTrue(any("split: invalid" in error for error in errors))
        self.assertTrue(any("gold_label: invalid" in error for error in errors))
        self.assertTrue(any("case_category: invalid" in error for error in errors))

    def test_rejects_undocumented_source(self) -> None:
        record = test_case()
        record["provenance"]["source_ids"] = ["UNREGISTERED-TEST-SOURCE"]
        record["documents"][0]["source_id"] = "UNREGISTERED-TEST-SOURCE"
        errors = validate_records([record], self.registry)
        self.assertTrue(any("undocumented source" in error for error in errors))

    def test_rejects_unapproved_source(self) -> None:
        registry = test_registry()
        registry["sources"][0]["approved_for_research"] = False
        errors = validate_records([test_case()], registry)
        self.assertTrue(any("not approved for research" in error for error in errors))

    def test_rejects_duplicate_case_ids(self) -> None:
        errors = validate_records([test_case(), test_case()], self.registry)
        self.assertTrue(any("duplicate case_id" in error for error in errors))

    def test_rejects_source_family_and_document_leakage_between_splits(self) -> None:
        first = test_case("CASE-TEST-DEV", "development")
        second = test_case("CASE-TEST-TEST", "held_out_test")
        errors = validate_records([first, second], self.registry)
        self.assertTrue(any("split leakage" in error for error in errors))

    def test_rejects_registered_source_leakage_between_splits(self) -> None:
        first = test_case(
            "CASE-TEST-SOURCE-DEV", "development", family_id="TEST-FAMILY-1",
            dossier_id="TEST-DOSSIER-1", document_id="TEST-DOC-1", digest="d" * 64
        )
        second = test_case(
            "CASE-TEST-SOURCE-TEST", "held_out_test", family_id="TEST-FAMILY-2",
            dossier_id="TEST-DOSSIER-2", document_id="TEST-DOC-2", digest="e" * 64
        )
        errors = validate_records([first, second], self.registry)
        self.assertTrue(any("shared source_id" in error for error in errors))

    def test_rejects_parent_case_in_another_split(self) -> None:
        parent = test_case(
            "CASE-TEST-PARENT", "development", family_id="TEST-FAMILY-PARENT",
            dossier_id="TEST-DOSSIER-PARENT", document_id="TEST-DOC-PARENT", digest="b" * 64
        )
        derived = test_case(
            "CASE-TEST-DERIVED", "validation", family_id="TEST-FAMILY-DERIVED",
            dossier_id="TEST-DOSSIER-DERIVED", document_id="TEST-DOC-DERIVED", digest="c" * 64
        )
        derived["provenance"]["derived_from_case_ids"] = ["CASE-TEST-PARENT"]
        errors = validate_records([parent, derived], self.registry)
        self.assertTrue(any("derived case and parent" in error for error in errors))

    def test_rejects_annotation_disagreement_without_adjudication(self) -> None:
        record = test_case()
        other = dict(record["annotations"][0])
        other["annotation_id"] = "TEST-ANNOTATION-OTHER"
        other["annotator_id"] = "TEST-SECOND-ANNOTATOR"
        other["label"] = "NON_CONFORMING"
        record["annotations"].append(other)
        record["adjudication"]["reviewed_annotation_ids"].append(other["annotation_id"])
        errors = validate_records([record], self.registry)
        self.assertTrue(any("disagreement" in error for error in errors))

    def test_accepts_preserved_disagreement_with_resolved_adjudication(self) -> None:
        record = test_case()
        other = dict(record["annotations"][0])
        other["annotation_id"] = "TEST-ANNOTATION-OTHER"
        other["annotator_id"] = "TEST-SECOND-ANNOTATOR"
        other["label"] = "NON_CONFORMING"
        record["annotations"].append(other)
        record["adjudication"] = {
            "status": "resolved",
            "adjudicator_id": "TEST-ADJUDICATOR-PSEUDONYM",
            "final_label": "CONFORMING",
            "rationale": "TEST FIXTURE ONLY; original labels retained.",
            "reviewed_annotation_ids": [
                record["annotations"][0]["annotation_id"],
                other["annotation_id"],
            ],
        }
        self.assertEqual(validate_records([record], self.registry), [])

    def test_requires_abstention_for_insufficient_evidence(self) -> None:
        record = test_case()
        record["gold_label"] = "INSUFFICIENT_EVIDENCE"
        record["expected_abstention"] = False
        record["annotations"][0]["label"] = "INSUFFICIENT_EVIDENCE"
        record["adjudication"]["rationale"] = "TEST FIXTURE ONLY."
        errors = validate_records([record], self.registry)
        self.assertTrue(any("expected_abstention=true" in error for error in errors))

    def test_jsonl_reader_reports_malformed_json_and_keeps_valid_records(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            path = Path(temp_dir) / "test-only.jsonl"
            path.write_text('{"test": true}\nnot-json\n', encoding="utf-8")
            records, errors = read_jsonl(path)
        self.assertEqual(records, [{"test": True}])
        self.assertEqual(len(errors), 1)
        self.assertIn("invalid JSON", errors[0])

    def test_jsonl_reader_accepts_temporary_empty_file(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            path = Path(temp_dir) / "test-only-empty.jsonl"
            path.write_text("", encoding="utf-8")
            records, errors = read_jsonl(path)
        self.assertEqual(records, [])
        self.assertEqual(errors, [])

    def test_schema_file_is_json_with_no_duplicate_keys(self) -> None:
        schema_path = WORKSPACE / "CASE_SCHEMA_v0.1.json"

        def reject_duplicate_keys(pairs):
            result = {}
            for key, value in pairs:
                if key in result:
                    raise ValueError(f"duplicate key: {key}")
                result[key] = value
            return result

        schema = json.loads(schema_path.read_text(encoding="utf-8"), object_pairs_hook=reject_duplicate_keys)
        self.assertEqual(schema["$schema"], "https://json-schema.org/draft/2020-12/schema")
        self.assertIn("gold_label", schema["required"])


if __name__ == "__main__":
    unittest.main()
