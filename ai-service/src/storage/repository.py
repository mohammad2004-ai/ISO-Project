from contextlib import closing
from datetime import datetime, timezone
import hashlib
import json
from typing import Any, Dict, List, Optional, Tuple, Union
import uuid

from config.logging_config import logger
from src.core.exceptions import AuditTrailTamperError, StorageError
from src.core.models import (
    AbsenceProvenanceRecord,
    AuditFinding,
    AuditSession,
    DossierDocument,
    DossierManifest,
    ReviewAuditTrailEntry,
    SourceLocator,
)
from src.core.state_types import AuditConclusionCategory, HumanReviewState
from src.storage.database import db_manager


class AuditRepository:
    """Relational persistence repository for sessions, dossiers, findings, and hash-chained audit trails."""

    def __init__(self, manager=None):
        self.db = manager or db_manager

    def _insert_session(self, conn: Any, session: AuditSession) -> None:
        sql = """
        INSERT INTO audit_sessions (
            session_id, entity_id, checklist_id, checklist_version,
            standard_id, standard_edition, audit_type, audit_date,
            lead_auditor, audit_team, dossier_manifest_id, status, created_at
        ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
        ON CONFLICT(session_id) DO UPDATE SET
            status=excluded.status,
            dossier_manifest_id=excluded.dossier_manifest_id;
        """
        conn.execute(
            sql,
            (
                session.session_id,
                session.entity_id,
                session.checklist_id,
                session.checklist_version,
                session.standard_id,
                session.standard_edition,
                session.audit_type,
                session.audit_date.isoformat() if hasattr(session.audit_date, "isoformat") else str(session.audit_date),
                session.lead_auditor,
                session.audit_team,
                session.dossier_manifest_id,
                session.status,
                session.created_at.isoformat(),
            ),
        )

    def _insert_manifest(
        self,
        conn: Any,
        manifest: DossierManifest,
        locators: Optional[List[SourceLocator]] = None,
    ) -> None:
        conn.execute(
            """
            INSERT INTO dossier_manifests (manifest_id, session_id, manifest_hash_sha256, total_documents, created_at)
            VALUES (?, ?, ?, ?, ?)
            ON CONFLICT(manifest_id) DO NOTHING;
            """,
            (
                manifest.manifest_id,
                manifest.session_id,
                manifest.manifest_hash_sha256,
                manifest.total_documents,
                manifest.created_at.isoformat(),
            ),
        )

        for doc in manifest.documents:
            conn.execute(
                """
                INSERT INTO dossier_documents (
                    document_id, manifest_id, original_filename, file_path, file_hash_sha256,
                    file_size_bytes, document_role, intake_status, page_count, table_count,
                    paragraph_count, ocr_status_message, ingested_at
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                ON CONFLICT(document_id) DO UPDATE SET
                    intake_status=excluded.intake_status,
                    ocr_status_message=excluded.ocr_status_message;
                """,
                (
                    doc.document_id,
                    manifest.manifest_id,
                    doc.original_filename,
                    doc.file_path,
                    doc.file_hash_sha256,
                    doc.file_size_bytes,
                    doc.document_role.value if hasattr(doc.document_role, "value") else str(doc.document_role),
                    doc.intake_status.value if hasattr(doc.intake_status, "value") else str(doc.intake_status),
                    doc.page_count,
                    doc.table_count,
                    doc.paragraph_count,
                    doc.ocr_status_message,
                    doc.ingested_at.isoformat(),
                ),
            )

        if locators:
            locator_tuples = [
                (
                    loc.document_id,
                    loc.original_filename,
                    loc.file_hash_sha256,
                    loc.page_number,
                    loc.table_index,
                    loc.row_index,
                    loc.cell_index,
                    loc.paragraph_index,
                    loc.verbatim_text,
                    loc.normalized_text,
                )
                for loc in locators
            ]
            conn.executemany(
                """
                INSERT INTO extracted_locators (
                    document_id, original_filename, file_hash_sha256, page_number,
                    table_index, row_index, cell_index, paragraph_index, verbatim_text, normalized_text
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?);
                """,
                locator_tuples,
            )

    def _insert_finding(self, conn: Any, finding: AuditFinding) -> None:
        conn.execute(
            """
            INSERT INTO audit_findings (
                finding_id, session_id, criterion_id, item_code, criteria_text,
                clause_reference, conclusion_category, summary_ar, similarity_score,
                adequacy_status, verification_notes, review_state, auditor_decision_rationale,
                auditor_username, reviewed_at
            ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
            ON CONFLICT(finding_id) DO UPDATE SET
                conclusion_category=excluded.conclusion_category,
                summary_ar=excluded.summary_ar,
                review_state=excluded.review_state,
                auditor_decision_rationale=excluded.auditor_decision_rationale,
                auditor_username=excluded.auditor_username,
                reviewed_at=excluded.reviewed_at;
            """,
            (
                finding.finding_id,
                finding.session_id,
                finding.criterion_id,
                finding.item_code,
                finding.criteria_text,
                finding.clause_reference,
                finding.conclusion_category.value if hasattr(finding.conclusion_category, "value") else str(finding.conclusion_category),
                finding.summary_ar,
                finding.verification_details.candidate_similarity_score if finding.verification_details else 0.0,
                finding.verification_details.adequacy_status.value if (finding.verification_details and hasattr(finding.verification_details.adequacy_status, "value")) else None,
                finding.verification_details.verification_notes if finding.verification_details else None,
                finding.review_state.value if hasattr(finding.review_state, "value") else str(finding.review_state),
                finding.auditor_decision_rationale,
                finding.auditor_username,
                finding.reviewed_at.isoformat() if finding.reviewed_at else None,
            ),
        )

        if finding.absence_provenance:
            conn.execute(
                """
                INSERT INTO absence_provenance_records (
                    absence_record_id, finding_id, session_id, criterion_id,
                    dossier_manifest_hash, evaluated_hashes_json, queries_json,
                    max_similarity, explanatory_rationale, evaluated_at
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                ON CONFLICT(absence_record_id) DO NOTHING;
                """,
                (
                    finding.absence_provenance.absence_record_id,
                    finding.finding_id,
                    finding.session_id,
                    finding.criterion_id,
                    finding.absence_provenance.dossier_manifest_hash,
                    json.dumps(finding.absence_provenance.evaluated_document_hashes),
                    json.dumps(finding.absence_provenance.queries_executed),
                    finding.absence_provenance.max_similarity_observed,
                    finding.absence_provenance.explanatory_rationale,
                    finding.absence_provenance.evaluated_at.isoformat(),
                ),
            )

        if finding.verification_details and finding.verification_details.matched_locators:
            for loc in finding.verification_details.matched_locators:
                row = conn.execute(
                    """
                    SELECT locator_id FROM extracted_locators
                    WHERE document_id = ? AND verbatim_text = ?
                    LIMIT 1;
                    """,
                    (loc.document_id, loc.verbatim_text),
                ).fetchone()
                if row:
                    conn.execute(
                        """
                        INSERT INTO finding_evidence_links (finding_id, locator_id)
                        VALUES (?, ?)
                        ON CONFLICT DO NOTHING;
                        """,
                        (finding.finding_id, row["locator_id"]),
                    )

    def _insert_traces(self, conn: Any, traces: List[Any]) -> None:
        if not traces:
            return
        sql = """
        INSERT INTO agent_execution_traces (
            trace_id, session_id, criterion_id, agent_role, status,
            model_name, execution_time_ms, input_summary, output_summary,
            critic_verdict, critic_notes, created_at
        ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
        ON CONFLICT(trace_id) DO NOTHING;
        """
        for t in traces:
            trace_dict = t.model_dump() if hasattr(t, "model_dump") else t
            role_val = trace_dict.get("agent_role")
            role_str = role_val.value if hasattr(role_val, "value") else str(role_val).replace("AgentRole.", "")
            status_val = trace_dict.get("status")
            status_str = status_val.value if hasattr(status_val, "value") else str(status_val).replace("AgentStatus.", "")
            verdict_val = trace_dict.get("critic_verdict")
            if hasattr(verdict_val, "value"):
                verdict_str = verdict_val.value
            elif verdict_val:
                verdict_str = str(verdict_val).replace("CriticVerdict.", "")
            else:
                verdict_str = None

            conn.execute(
                sql,
                (
                    trace_dict.get("trace_id"),
                    trace_dict.get("session_id"),
                    trace_dict.get("criterion_id"),
                    role_str,
                    status_str,
                    trace_dict.get("model_name"),
                    trace_dict.get("execution_time_ms", 0.0),
                    trace_dict.get("input_summary", ""),
                    trace_dict.get("output_summary", ""),
                    verdict_str,
                    trace_dict.get("critic_notes"),
                    trace_dict.get("created_at").isoformat() if hasattr(trace_dict.get("created_at"), "isoformat") else str(trace_dict.get("created_at")),
                ),
            )

    def save_completed_session_bundle(
        self,
        session: AuditSession,
        manifest: DossierManifest,
        locators: Optional[List[SourceLocator]],
        findings: List[AuditFinding],
        traces: List[Any],
    ) -> None:
        """Atomically persists all 8 analysis tables in a single SQLite transaction and closes the connection."""
        with closing(self.db.get_connection()) as conn:
            with conn:
                self._insert_session(conn, session)
                self._insert_manifest(conn, manifest, locators)
                for finding in findings:
                    self._insert_finding(conn, finding)
                self._insert_traces(conn, traces)

    # 1. Audit Session Management
    def save_audit_session(self, session: AuditSession) -> None:
        sql = """
        INSERT INTO audit_sessions (
            session_id, entity_id, checklist_id, checklist_version,
            standard_id, standard_edition, audit_type, audit_date,
            lead_auditor, audit_team, dossier_manifest_id, status, created_at
        ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
        ON CONFLICT(session_id) DO UPDATE SET
            status=excluded.status,
            dossier_manifest_id=excluded.dossier_manifest_id;
        """
        with self.db.get_connection() as conn:
            conn.execute(
                sql,
                (
                    session.session_id,
                    session.entity_id,
                    session.checklist_id,
                    session.checklist_version,
                    session.standard_id,
                    session.standard_edition,
                    session.audit_type,
                    session.audit_date.isoformat() if hasattr(session.audit_date, "isoformat") else str(session.audit_date),
                    session.lead_auditor,
                    session.audit_team,
                    session.dossier_manifest_id,
                    session.status,
                    session.created_at.isoformat(),
                ),
            )
            conn.commit()

    def get_audit_session(self, session_id: str) -> Optional[Dict[str, Any]]:
        sql = "SELECT * FROM audit_sessions WHERE session_id = ?;"
        with self.db.get_connection() as conn:
            row = conn.execute(sql, (session_id,)).fetchone()
            return dict(row) if row else None

    # 2. Dossier Manifest & Document Ingestion
    def save_dossier_manifest(
        self,
        manifest: DossierManifest,
        locators: Optional[List[SourceLocator]] = None
    ) -> None:
        with self.db.get_connection() as conn:
            # Insert manifest
            conn.execute(
                """
                INSERT INTO dossier_manifests (manifest_id, session_id, manifest_hash_sha256, total_documents, created_at)
                VALUES (?, ?, ?, ?, ?)
                ON CONFLICT(manifest_id) DO NOTHING;
                """,
                (
                    manifest.manifest_id,
                    manifest.session_id,
                    manifest.manifest_hash_sha256,
                    manifest.total_documents,
                    manifest.created_at.isoformat(),
                ),
            )

            # Insert documents
            for doc in manifest.documents:
                conn.execute(
                    """
                    INSERT INTO dossier_documents (
                        document_id, manifest_id, original_filename, file_path, file_hash_sha256,
                        file_size_bytes, document_role, intake_status, page_count, table_count,
                        paragraph_count, ocr_status_message, ingested_at
                    ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                    ON CONFLICT(document_id) DO UPDATE SET
                        intake_status=excluded.intake_status,
                        ocr_status_message=excluded.ocr_status_message;
                    """,
                    (
                        doc.document_id,
                        manifest.manifest_id,
                        doc.original_filename,
                        doc.file_path,
                        doc.file_hash_sha256,
                        doc.file_size_bytes,
                        doc.document_role.value if hasattr(doc.document_role, "value") else str(doc.document_role),
                        doc.intake_status.value if hasattr(doc.intake_status, "value") else str(doc.intake_status),
                        doc.page_count,
                        doc.table_count,
                        doc.paragraph_count,
                        doc.ocr_status_message,
                        doc.ingested_at.isoformat(),
                    ),
                )

            # Insert locators in bulk
            if locators:
                locator_tuples = [
                    (
                        loc.document_id,
                        loc.original_filename,
                        loc.file_hash_sha256,
                        loc.page_number,
                        loc.table_index,
                        loc.row_index,
                        loc.cell_index,
                        loc.paragraph_index,
                        loc.verbatim_text,
                        loc.normalized_text,
                    )
                    for loc in locators
                ]
                conn.executemany(
                    """
                    INSERT INTO extracted_locators (
                        document_id, original_filename, file_hash_sha256, page_number,
                        table_index, row_index, cell_index, paragraph_index, verbatim_text, normalized_text
                    ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?);
                    """,
                    locator_tuples,
                )

            conn.commit()

    def get_manifest_documents(self, manifest_id: str) -> List[Dict[str, Any]]:
        sql = "SELECT * FROM dossier_documents WHERE manifest_id = ? ORDER BY original_filename;"
        with self.db.get_connection() as conn:
            rows = conn.execute(sql, (manifest_id,)).fetchall()
            return [dict(r) for r in rows]

    def count_extracted_locators(self, document_id: str) -> int:
        sql = "SELECT COUNT(*) FROM extracted_locators WHERE document_id = ?;"
        with self.db.get_connection() as conn:
            return conn.execute(sql, (document_id,)).fetchone()[0]

    # 3. Findings & Evidence Persistence
    def save_audit_finding(self, finding: AuditFinding) -> None:
        with self.db.get_connection() as conn:
            conn.execute(
                """
                INSERT INTO audit_findings (
                    finding_id, session_id, criterion_id, item_code, criteria_text,
                    clause_reference, conclusion_category, summary_ar, similarity_score,
                    adequacy_status, verification_notes, review_state, auditor_decision_rationale,
                    auditor_username, reviewed_at
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                ON CONFLICT(finding_id) DO UPDATE SET
                    conclusion_category=excluded.conclusion_category,
                    summary_ar=excluded.summary_ar,
                    review_state=excluded.review_state,
                    auditor_decision_rationale=excluded.auditor_decision_rationale,
                    auditor_username=excluded.auditor_username,
                    reviewed_at=excluded.reviewed_at;
                """,
                (
                    finding.finding_id,
                    finding.session_id,
                    finding.criterion_id,
                    finding.item_code,
                    finding.criteria_text,
                    finding.clause_reference,
                    finding.conclusion_category.value if hasattr(finding.conclusion_category, "value") else str(finding.conclusion_category),
                    finding.summary_ar,
                    finding.verification_details.candidate_similarity_score if finding.verification_details else 0.0,
                    finding.verification_details.adequacy_status.value if (finding.verification_details and hasattr(finding.verification_details.adequacy_status, "value")) else None,
                    finding.verification_details.verification_notes if finding.verification_details else None,
                    finding.review_state.value if hasattr(finding.review_state, "value") else str(finding.review_state),
                    finding.auditor_decision_rationale,
                    finding.auditor_username,
                    finding.reviewed_at.isoformat() if finding.reviewed_at else None,
                ),
            )

            # If this is an EVIDENCE_NOT_PROVIDED finding with an AbsenceProvenanceRecord, persist it
            if finding.absence_provenance:
                conn.execute(
                    """
                    INSERT INTO absence_provenance_records (
                        absence_record_id, finding_id, session_id, criterion_id,
                        dossier_manifest_hash, evaluated_hashes_json, queries_json,
                        max_similarity, explanatory_rationale, evaluated_at
                    ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                    ON CONFLICT(absence_record_id) DO NOTHING;
                    """,
                    (
                        finding.absence_provenance.absence_record_id,
                        finding.finding_id,
                        finding.session_id,
                        finding.criterion_id,
                        finding.absence_provenance.dossier_manifest_hash,
                        json.dumps(finding.absence_provenance.evaluated_document_hashes),
                        json.dumps(finding.absence_provenance.queries_executed),
                        finding.absence_provenance.max_similarity_observed,
                        finding.absence_provenance.explanatory_rationale,
                        finding.absence_provenance.evaluated_at.isoformat(),
                    ),
                )

            # Persist links to extracted locators
            if finding.verification_details and finding.verification_details.matched_locators:
                for loc in finding.verification_details.matched_locators:
                    row = conn.execute(
                        """
                        SELECT locator_id FROM extracted_locators
                        WHERE document_id = ? AND verbatim_text = ?
                        LIMIT 1;
                        """,
                        (loc.document_id, loc.verbatim_text),
                    ).fetchone()
                    if row:
                        conn.execute(
                            """
                            INSERT INTO finding_evidence_links (finding_id, locator_id)
                            VALUES (?, ?)
                            ON CONFLICT DO NOTHING;
                            """,
                            (finding.finding_id, row["locator_id"]),
                        )

            conn.commit()

    def save_audit_findings(self, findings: List[AuditFinding]) -> None:
        for f in findings:
            self.save_audit_finding(f)

    def list_findings_for_session(self, session_id: str) -> List[Dict[str, Any]]:
        sql = "SELECT * FROM audit_findings WHERE session_id = ? ORDER BY item_code;"
        with self.db.get_connection() as conn:
            rows = conn.execute(sql, (session_id,)).fetchall()
            return [dict(r) for r in rows]

    # 4. Tamper-Evident Hash-Chained Review History
    def record_review_override(
        self,
        session_id: str,
        finding_id: str,
        previous_category: AuditConclusionCategory,
        new_category: AuditConclusionCategory,
        actor_username: str,
        actor_role: str,
        override_reason: str,
    ) -> ReviewAuditTrailEntry:
        """Records an auditor override into an append-only, SHA-256 hash-chained ledger."""
        with self.db.get_connection() as conn:
            # Get latest sequence number and previous entry hash for this session
            row = conn.execute(
                """
                SELECT entry_sequence, entry_hash_sha256
                FROM audit_review_history
                WHERE session_id = ?
                ORDER BY entry_sequence DESC
                LIMIT 1;
                """,
                (session_id,),
            ).fetchone()

            if row:
                next_seq = row["entry_sequence"] + 1
                prev_hash = row["entry_hash_sha256"]
            else:
                next_seq = 1
                prev_hash = "0" * 64  # Genesis entry hash

            entry_id = f"REV-{uuid.uuid4().hex[:12]}"
            ts_utc = datetime.now(timezone.utc).isoformat()

            prev_cat_val = previous_category.value if hasattr(previous_category, "value") else str(previous_category)
            new_cat_val = new_category.value if hasattr(new_category, "value") else str(new_category)

            # Compute tamper-evident hash
            # Hash = SHA256(prev_hash + entry_id + finding_id + new_cat + actor + timestamp + reason)
            content_to_hash = (
                f"{prev_hash}|{entry_id}|{finding_id}|{new_cat_val}|"
                f"{actor_username}|{ts_utc}|{override_reason.strip()}"
            )
            entry_hash = hashlib.sha256(content_to_hash.encode("utf-8")).hexdigest()

            entry = ReviewAuditTrailEntry(
                entry_id=entry_id,
                session_id=session_id,
                finding_id=finding_id,
                entry_sequence=next_seq,
                previous_category=previous_category,
                new_category=new_category,
                actor_username=actor_username,
                actor_role=actor_role,
                override_reason=override_reason,
                timestamp_utc=ts_utc,
                previous_entry_hash=prev_hash,
                entry_hash_sha256=entry_hash,
            )

            # Insert history record
            conn.execute(
                """
                INSERT INTO audit_review_history (
                    entry_id, session_id, finding_id, entry_sequence,
                    previous_category, new_category, actor_username, actor_role,
                    override_reason, timestamp_utc, previous_entry_hash, entry_hash_sha256
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?);
                """,
                (
                    entry.entry_id,
                    entry.session_id,
                    entry.finding_id,
                    entry.entry_sequence,
                    prev_cat_val,
                    new_cat_val,
                    entry.actor_username,
                    entry.actor_role,
                    entry.override_reason,
                    entry.timestamp_utc,
                    entry.previous_entry_hash,
                    entry.entry_hash_sha256,
                ),
            )

            # Update the finding itself
            conn.execute(
                """
                UPDATE audit_findings
                SET conclusion_category = ?,
                    review_state = 'OVERRIDDEN_BY_AUDITOR',
                    auditor_decision_rationale = ?,
                    auditor_username = ?,
                    reviewed_at = ?
                WHERE finding_id = ?;
                """,
                (new_cat_val, override_reason, actor_username, ts_utc, finding_id),
            )

            conn.commit()
            logger.info(
                f"Auditor override recorded (seq #{next_seq}) for finding {finding_id}: "
                f"{prev_cat_val} -> {new_cat_val}. Hash: {entry_hash[:16]}..."
            )
            return entry

    def verify_session_audit_trail(self, session_id: str) -> Tuple[bool, str]:
        """Walks the append-only ledger for a session and verifies that the SHA-256 hash chain is unbroken."""
        sql = """
        SELECT * FROM audit_review_history
        WHERE session_id = ?
        ORDER BY entry_sequence ASC;
        """
        with self.db.get_connection() as conn:
            rows = conn.execute(sql, (session_id,)).fetchall()

        if not rows:
            return True, "No review history entries to verify."

        expected_prev_hash = "0" * 64
        for r in rows:
            seq = r["entry_sequence"]
            actual_prev_hash = r["previous_entry_hash"]

            if actual_prev_hash != expected_prev_hash:
                msg = f"Audit trail broken at sequence #{seq}: expected previous hash {expected_prev_hash[:12]}, found {actual_prev_hash[:12]}"
                logger.error(msg)
                return False, msg

            # Recompute hash
            content_to_hash = (
                f"{actual_prev_hash}|{r['entry_id']}|{r['finding_id']}|{r['new_category']}|"
                f"{r['actor_username']}|{r['timestamp_utc']}|{r['override_reason'].strip()}"
            )
            recalculated_hash = hashlib.sha256(content_to_hash.encode("utf-8")).hexdigest()

            if recalculated_hash != r["entry_hash_sha256"]:
                msg = f"Audit trail tampered at sequence #{seq}: recalculated hash does not match stored hash"
                logger.error(msg)
                return False, msg

            expected_prev_hash = r["entry_hash_sha256"]

        return True, f"Audit trail verified: {len(rows)} entries cryptographically sound."

    def get_session_audit_trail(self, session_id: str) -> List[Dict[str, Any]]:
        """Returns all review history records for a session in sequential order."""
        sql = "SELECT * FROM audit_review_history WHERE session_id = ? ORDER BY entry_sequence ASC;"
        with self.db.get_connection() as conn:
            rows = conn.execute(sql, (session_id,)).fetchall()
            return [dict(r) for r in rows]

    # 5. Agent Execution Traces
    def save_agent_traces(self, traces: List[Any]) -> None:
        """Persists agent execution traces for transparency and debugging."""
        if not traces:
            return
        sql = """
        INSERT INTO agent_execution_traces (
            trace_id, session_id, criterion_id, agent_role, status,
            model_name, execution_time_ms, input_summary, output_summary,
            critic_verdict, critic_notes, created_at
        ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
        ON CONFLICT(trace_id) DO NOTHING;
        """
        with self.db.get_connection() as conn:
            for t in traces:
                trace_dict = t.model_dump() if hasattr(t, "model_dump") else t
                
                role_val = trace_dict.get("agent_role")
                role_str = role_val.value if hasattr(role_val, "value") else str(role_val).replace("AgentRole.", "")
                
                status_val = trace_dict.get("status")
                status_str = status_val.value if hasattr(status_val, "value") else str(status_val).replace("AgentStatus.", "")
                
                verdict_val = trace_dict.get("critic_verdict")
                if hasattr(verdict_val, "value"):
                    verdict_str = verdict_val.value
                elif verdict_val:
                    verdict_str = str(verdict_val).replace("CriticVerdict.", "")
                else:
                    verdict_str = None

                conn.execute(
                    sql,
                    (
                        trace_dict.get("trace_id"),
                        trace_dict.get("session_id"),
                        trace_dict.get("criterion_id"),
                        role_str,
                        status_str,
                        trace_dict.get("model_name"),
                        trace_dict.get("execution_time_ms", 0.0),
                        trace_dict.get("input_summary", ""),
                        trace_dict.get("output_summary", ""),
                        verdict_str,
                        trace_dict.get("critic_notes"),
                        trace_dict.get("created_at").isoformat() if hasattr(trace_dict.get("created_at"), "isoformat") else str(trace_dict.get("created_at")),
                    ),
                )
            conn.commit()


    def get_agent_traces_for_session(self, session_id: str) -> List[Dict[str, Any]]:
        """Retrieves all agent execution traces for an audit session."""
        sql = "SELECT * FROM agent_execution_traces WHERE session_id = ? ORDER BY created_at ASC;"
        with self.db.get_connection() as conn:
            rows = conn.execute(sql, (session_id,)).fetchall()
            return [dict(r) for r in rows]


# Default singleton repository
repository = AuditRepository()

