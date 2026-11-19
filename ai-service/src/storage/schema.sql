-- Zarqa University Internal Audit Intelligence System (ZU-AuditIntel)
-- SQLite Schema DDL with PostgreSQL Migration Compatibility

PRAGMA foreign_keys = ON;

CREATE TABLE IF NOT EXISTS audit_sessions (
    session_id TEXT PRIMARY KEY,
    entity_id TEXT NOT NULL,
    checklist_id TEXT NOT NULL,
    checklist_version TEXT NOT NULL,
    standard_id TEXT NOT NULL,
    standard_edition TEXT NOT NULL,
    audit_type TEXT NOT NULL DEFAULT 'دوري',
    audit_date TEXT NOT NULL,
    lead_auditor TEXT NOT NULL DEFAULT 'غير محدد',
    audit_team TEXT,
    dossier_manifest_id TEXT,
    status TEXT NOT NULL DEFAULT 'DRAFT',
    created_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS dossier_manifests (
    manifest_id TEXT PRIMARY KEY,
    session_id TEXT NOT NULL,
    manifest_hash_sha256 TEXT NOT NULL,
    total_documents INTEGER NOT NULL DEFAULT 0,
    created_at TEXT NOT NULL,
    FOREIGN KEY (session_id) REFERENCES audit_sessions(session_id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS dossier_documents (
    document_id TEXT PRIMARY KEY,
    manifest_id TEXT NOT NULL,
    original_filename TEXT NOT NULL,
    file_path TEXT NOT NULL,
    file_hash_sha256 TEXT NOT NULL,
    file_size_bytes INTEGER NOT NULL,
    document_role TEXT NOT NULL,
    intake_status TEXT NOT NULL,
    page_count INTEGER NOT NULL DEFAULT 1,
    table_count INTEGER NOT NULL DEFAULT 0,
    paragraph_count INTEGER NOT NULL DEFAULT 0,
    ocr_status_message TEXT,
    ingested_at TEXT NOT NULL,
    FOREIGN KEY (manifest_id) REFERENCES dossier_manifests(manifest_id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS extracted_locators (
    locator_id INTEGER PRIMARY KEY AUTOINCREMENT,
    document_id TEXT NOT NULL,
    original_filename TEXT NOT NULL,
    file_hash_sha256 TEXT NOT NULL,
    page_number INTEGER DEFAULT 1,
    table_index INTEGER,
    row_index INTEGER,
    cell_index INTEGER,
    paragraph_index INTEGER,
    verbatim_text TEXT NOT NULL,
    normalized_text TEXT NOT NULL,
    FOREIGN KEY (document_id) REFERENCES dossier_documents(document_id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS audit_findings (
    finding_id TEXT PRIMARY KEY,
    session_id TEXT NOT NULL,
    criterion_id TEXT NOT NULL,
    item_code TEXT NOT NULL,
    criteria_text TEXT NOT NULL,
    clause_reference TEXT NOT NULL,
    conclusion_category TEXT NOT NULL,
    summary_ar TEXT NOT NULL,
    similarity_score REAL DEFAULT 0.0,
    adequacy_status TEXT,
    verification_notes TEXT,
    review_state TEXT NOT NULL DEFAULT 'PROPOSED_BY_SYSTEM',
    auditor_decision_rationale TEXT,
    auditor_username TEXT,
    reviewed_at TEXT,
    FOREIGN KEY (session_id) REFERENCES audit_sessions(session_id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS finding_evidence_links (
    link_id INTEGER PRIMARY KEY AUTOINCREMENT,
    finding_id TEXT NOT NULL,
    locator_id INTEGER NOT NULL,
    FOREIGN KEY (finding_id) REFERENCES audit_findings(finding_id) ON DELETE CASCADE,
    FOREIGN KEY (locator_id) REFERENCES extracted_locators(locator_id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS absence_provenance_records (
    absence_record_id TEXT PRIMARY KEY,
    finding_id TEXT NOT NULL,
    session_id TEXT NOT NULL,
    criterion_id TEXT NOT NULL,
    dossier_manifest_hash TEXT NOT NULL,
    evaluated_hashes_json TEXT NOT NULL,
    queries_json TEXT NOT NULL,
    max_similarity REAL DEFAULT 0.0,
    explanatory_rationale TEXT NOT NULL,
    evaluated_at TEXT NOT NULL,
    FOREIGN KEY (finding_id) REFERENCES audit_findings(finding_id) ON DELETE CASCADE,
    FOREIGN KEY (session_id) REFERENCES audit_sessions(session_id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS audit_review_history (
    entry_id TEXT PRIMARY KEY,
    session_id TEXT NOT NULL,
    finding_id TEXT NOT NULL,
    entry_sequence INTEGER NOT NULL,
    previous_category TEXT NOT NULL,
    new_category TEXT NOT NULL,
    actor_username TEXT NOT NULL,
    actor_role TEXT NOT NULL,
    override_reason TEXT NOT NULL,
    timestamp_utc TEXT NOT NULL,
    previous_entry_hash TEXT NOT NULL,
    entry_hash_sha256 TEXT NOT NULL,
    FOREIGN KEY (session_id) REFERENCES audit_sessions(session_id) ON DELETE CASCADE,
    FOREIGN KEY (finding_id) REFERENCES audit_findings(finding_id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS agent_execution_traces (
    trace_id TEXT PRIMARY KEY,
    session_id TEXT NOT NULL,
    criterion_id TEXT NOT NULL,
    agent_role TEXT NOT NULL,
    status TEXT NOT NULL,
    model_name TEXT,
    execution_time_ms REAL,
    input_summary TEXT,
    output_summary TEXT,
    critic_verdict TEXT,
    critic_notes TEXT,
    created_at TEXT NOT NULL,
    FOREIGN KEY (session_id) REFERENCES audit_sessions(session_id) ON DELETE CASCADE
);

-- Indices for rapid spatial and hash retrieval
CREATE INDEX IF NOT EXISTS idx_locators_doc ON extracted_locators(document_id);
CREATE INDEX IF NOT EXISTS idx_locators_hash ON extracted_locators(file_hash_sha256);
CREATE INDEX IF NOT EXISTS idx_findings_session ON audit_findings(session_id);
CREATE INDEX IF NOT EXISTS idx_history_session ON audit_review_history(session_id, entry_sequence);
CREATE INDEX IF NOT EXISTS idx_agent_traces_session ON agent_execution_traces(session_id);

