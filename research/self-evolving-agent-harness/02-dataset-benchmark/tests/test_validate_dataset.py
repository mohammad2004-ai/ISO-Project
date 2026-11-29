"""Unit tests for validate_dataset.py.

All records and registry entries below are TEST-ONLY in-memory sentinels. They
are not research observations and are never written into a dataset or JSONL file.
"""
from __future__ import annotations

import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

WORKSPACE = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(WORKSPACE))

from validate_dataset import (  # noqa: E402
    DatasetValidationError,
    read_jsonl,
    read_source_registry,
    validate_records,
    validate_source_registry,
)


TEST_SOURCE_ID = "TEST-SOURCE-ONLY-NOT-A-REAL-SOURCE"
TEST_AUTH_REF = "TEST-ONLY-NOT-A-REAL-AUTHORIZATION"
TEST_OWNER_REF = "TEST-ONLY-NOT-A-REAL-OWNER-REFERENCE"
TEST_PRIVACY_REF = "TEST-ONLY-NOT-A-REAL-PRIVACY-REVIEW"


def test_registry() -> dict:
    return {
        "registry_version": "0.1",
        "sources": [
            {
                "source_id": TEST_SOURCE_ID,
                "source_title": "TEST FIXTURE ONLY",
                "source_version": "TEST FIXTURE ONLY",
                "source_ref": "TEST FIXTURE ONLY",
                "source_owner_ref": TEST_OWNER_REF,
                "rights_basis_ref": TEST_AUTH_REF,
                "authorization_status": "authorized",
                "approved_for_research": True,
                "privacy_review_status": "approved",
                "privacy_review_ref": TEST_PRIVACY_REF,
                "deidentification_status": "verified",
                "deidentification_rationale": "TEST FIXTURE ONLY; no real source was reviewed.",
                "approval_ref": TEST_AUTH_REF,
                "reviewed_at": "2026-01-01",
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


def run_validator_cli(cases_text: str, registry_text: str | None = None) -> subprocess.CompletedProcess[str]:
    with tempfile.TemporaryDirectory() as temp_dir:
        cases_path = Path(temp_dir) / "test-only-cases.jsonl"
        cases_path.write_text(cases_text, encoding="utf-8")
        command = [sys.executable, str(WORKSPACE / "validate_dataset.py"), "--cases", str(cases_path)]
        if registry_text is not None:
            registry_path = Path(temp_dir) / "test-only-source-registry.json"
            registry_path.write_text(registry_text, encoding="utf-8")
            command.extend(["--sources", str(registry_path)])
        return subprocess.run(command, capture_output=True, text=True, check=False)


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

    def test_accepts_ascending_pdf_page_range(self) -> None:
        record = test_case()
        record["documents"][0]["source_locator"] = {
            "locator_type": "pdf_page_range",
            "locator_value": "3-7",
            "precision": "exact",
        }
        self.assertEqual(validate_records([record], self.registry), [])

    def test_rejects_descending_pdf_page_range(self) -> None:
        record = test_case()
        record["documents"][0]["source_locator"] = {
            "locator_type": "pdf_page_range",
            "locator_value": "7-3",
            "precision": "exact",
        }
        errors = validate_records([record], self.registry)
        self.assertTrue(any("page range end precedes start" in error for error in errors))

    def test_rejects_missing_required_and_unexpected_case_properties(self) -> None:
        missing = test_case()
        del missing["rationale"]
        missing_errors = validate_records([missing], self.registry)
        self.assertTrue(any("missing required property 'rationale'" in error for error in missing_errors))

        unexpected = test_case()
        unexpected["unrecognized_test_property"] = "TEST ONLY"
        unexpected_errors = validate_records([unexpected], self.registry)
        self.assertTrue(any("unexpected property 'unrecognized_test_property'" in error for error in unexpected_errors))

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

    def test_rejects_incomplete_source_registry_contract(self) -> None:
        registry = test_registry()
        for field in ("source_owner_ref", "privacy_review_status", "privacy_review_ref", "reviewed_at"):
            registry["sources"][0].pop(field)
        _, errors = validate_source_registry(registry)
        for field in ("source_owner_ref", "privacy_review_status", "privacy_review_ref", "reviewed_at"):
            self.assertTrue(any(f"missing required property '{field}'" in error for error in errors))

    def test_rejects_pending_or_rejected_privacy_review(self) -> None:
        for status in ("pending", "rejected"):
            with self.subTest(status=status):
                registry = test_registry()
                registry["sources"][0]["privacy_review_status"] = status
                errors = validate_records([test_case()], registry)
                self.assertTrue(any("no approved privacy review" in error for error in errors))

    def test_rejects_case_authorization_reference_mismatch(self) -> None:
        record = test_case()
        record["provenance"]["authorization_ref"] = "TEST-UNKNOWN-AUTH-REFERENCE"
        errors = validate_records([record], self.registry)
        self.assertTrue(any("does not match the registered approval" in error for error in errors))

    def test_rejects_multiple_sources_with_conflicting_approval_references(self) -> None:
        registry = test_registry()
        second_source = dict(registry["sources"][0])
        second_source["source_id"] = "TEST-SOURCE-SECOND"
        second_source["approval_ref"] = "TEST-DIFFERENT-APPROVAL-REFERENCE"
        registry["sources"].append(second_source)
        record = test_case()
        record["provenance"]["source_ids"].append("TEST-SOURCE-SECOND")
        second_document = dict(record["documents"][0])
        second_document.update(
            document_id="TEST-DOCUMENT-SECOND",
            source_id="TEST-SOURCE-SECOND",
            file_hash_sha256="f" * 64,
        )
        record["documents"].append(second_document)
        errors = validate_records([record], registry)
        self.assertTrue(any("all sources in one case must share" in error for error in errors))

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

    def test_accepts_valid_parent_case_id(self) -> None:
        parent = test_case(
            "CASE-TEST-PARENT-VALID", "development", family_id="TEST-FAMILY-PARENT-VALID",
            dossier_id="TEST-DOSSIER-PARENT-VALID", document_id="TEST-DOC-PARENT-VALID", digest="1" * 64
        )
        derived = test_case(
            "CASE-TEST-DERIVED-VALID", "development", family_id="TEST-FAMILY-DERIVED-VALID",
            dossier_id="TEST-DOSSIER-DERIVED-VALID", document_id="TEST-DOC-DERIVED-VALID", digest="2" * 64
        )
        derived["provenance"]["derived_from_case_ids"] = [parent["case_id"]]
        self.assertEqual(validate_records([parent, derived], self.registry), [])

    def test_rejects_empty_parent_case_id(self) -> None:
        record = test_case()
        record["provenance"]["derived_from_case_ids"] = [""]
        errors = validate_records([record], self.registry)
        self.assertTrue(any("derived_from_case_ids[0]: expected non-empty string" in error for error in errors))

    def test_rejects_object_parent_case_id_without_crashing(self) -> None:
        record = test_case()
        record["provenance"]["derived_from_case_ids"] = [{"unexpected": "object"}]
        errors = validate_records([record], self.registry)
        self.assertTrue(any("derived_from_case_ids[0]: expected non-empty string" in error for error in errors))

    def test_rejects_array_parent_case_id_without_crashing(self) -> None:
        record = test_case()
        record["provenance"]["derived_from_case_ids"] = [["CASE-TEST-PARENT"]]
        errors = validate_records([record], self.registry)
        self.assertTrue(any("derived_from_case_ids[0]: expected non-empty string" in error for error in errors))

    def test_rejects_numeric_parent_case_id_without_crashing(self) -> None:
        record = test_case()
        record["provenance"]["derived_from_case_ids"] = [17]
        errors = validate_records([record], self.registry)
        self.assertTrue(any("derived_from_case_ids[0]: expected non-empty string" in error for error in errors))

    def test_rejects_null_parent_case_id_without_crashing(self) -> None:
        record = test_case()
        record["provenance"]["derived_from_case_ids"] = [None]
        errors = validate_records([record], self.registry)
        self.assertTrue(any("derived_from_case_ids[0]: expected non-empty string" in error for error in errors))

    def test_rejects_unresolved_parent_case_id(self) -> None:
        record = test_case()
        record["provenance"]["derived_from_case_ids"] = ["CASE-TEST-MISSING-PARENT"]
        errors = validate_records([record], self.registry)
        self.assertTrue(any("unresolved parent case" in error for error in errors))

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

    def test_jsonl_reader_rejects_top_level_duplicate_key(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            path = Path(temp_dir) / "test-only-duplicate-top.jsonl"
            path.write_text('{"field": 1, "field": 2}\n', encoding="utf-8")
            records, errors = read_jsonl(path)
        self.assertEqual(records, [])
        self.assertEqual(len(errors), 1)
        self.assertIn(f"{path}:1", errors[0])
        self.assertIn("duplicate JSON key 'field'", errors[0])

    def test_jsonl_reader_rejects_nested_duplicate_key(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            path = Path(temp_dir) / "test-only-duplicate-nested.jsonl"
            path.write_text('{"nested": {"field": 1, "field": 2}}\n', encoding="utf-8")
            records, errors = read_jsonl(path)
        self.assertEqual(records, [])
        self.assertEqual(len(errors), 1)
        self.assertIn("duplicate JSON key 'field'", errors[0])

    def test_source_registry_reader_rejects_top_level_duplicate_key(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            path = Path(temp_dir) / "test-only-duplicate-source.json"
            path.write_text(
                '{"registry_version":"0.1","registry_version":"0.1","sources":[]}',
                encoding="utf-8",
            )
            with self.assertRaisesRegex(DatasetValidationError, r"duplicate JSON key 'registry_version'") as caught:
                read_source_registry(path)
        self.assertIn(str(path), str(caught.exception))

    def test_source_registry_reader_rejects_nested_duplicate_key(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            path = Path(temp_dir) / "test-only-duplicate-source-nested.json"
            path.write_text(
                '{"registry_version":"0.1","sources":[{"source_id":"A","source_id":"B"}]}',
                encoding="utf-8",
            )
            with self.assertRaisesRegex(DatasetValidationError, r"duplicate JSON key 'source_id'") as caught:
                read_source_registry(path)
        self.assertIn(str(path), str(caught.exception))

    def test_strict_json_readers_accept_valid_case_and_registry(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            cases_path = Path(temp_dir) / "test-only-valid.jsonl"
            registry_path = Path(temp_dir) / "test-only-valid-registry.json"
            cases_path.write_text(json.dumps(test_case()) + "\n", encoding="utf-8")
            registry_path.write_text(json.dumps(test_registry()), encoding="utf-8")
            records, case_errors = read_jsonl(cases_path)
            registry = read_source_registry(registry_path)
        self.assertEqual(case_errors, [])
        self.assertEqual(validate_records(records, registry), [])

    def test_cli_exit_codes_and_diagnostics_for_required_scenarios(self) -> None:
        valid_registry = test_registry()
        unapproved_registry = test_registry()
        unapproved_registry["sources"][0]["approved_for_research"] = False
        pending_privacy_registry = test_registry()
        pending_privacy_registry["sources"][0]["privacy_review_status"] = "pending"
        mismatched_case = test_case()
        mismatched_case["provenance"]["authorization_ref"] = "TEST-UNKNOWN-AUTH"
        malformed_parent_case = test_case()
        malformed_parent_case["provenance"]["derived_from_case_ids"] = [{"unexpected": "object"}]
        scenarios = [
            ("valid JSONL and registry", json.dumps(test_case()) + "\n", json.dumps(valid_registry), 0),
            ("duplicate-key JSONL", '{"field":1,"field":2}\n', json.dumps(valid_registry), 1),
            ("nested duplicate-key JSONL", '{"outer":{"field":1,"field":2}}\n', json.dumps(valid_registry), 1),
            ("duplicate-key registry", "", '{"registry_version":"0.1","registry_version":"0.1","sources":[]}', 2),
            ("nested duplicate-key registry", "", '{"registry_version":"0.1","sources":[{"id":"A","id":"B"}]}', 2),
            ("unapproved source", json.dumps(test_case()) + "\n", json.dumps(unapproved_registry), 1),
            ("pending privacy review", json.dumps(test_case()) + "\n", json.dumps(pending_privacy_registry), 1),
            ("mismatched authorization reference", json.dumps(mismatched_case) + "\n", json.dumps(valid_registry), 1),
            ("invalid derived parent", json.dumps(malformed_parent_case) + "\n", json.dumps(valid_registry), 1),
        ]
        for name, cases_text, registry_text, expected_code in scenarios:
            with self.subTest(name=name):
                result = run_validator_cli(cases_text, registry_text)
                self.assertEqual(result.returncode, expected_code, msg=result.stderr)
                self.assertNotIn("Traceback", result.stdout + result.stderr)
        self.assertIn("duplicate JSON key", run_validator_cli(scenarios[1][1], scenarios[1][2]).stderr)
        self.assertIn("no approved privacy review", run_validator_cli(scenarios[6][1], scenarios[6][2]).stderr)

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
