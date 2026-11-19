import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';

export interface JsonCollectionEnvelope<T = Record<string, unknown>> {
  schemaVersion: string;
  collectionName: string;
  updatedAtUtc: string;
  recordCount: number;
  recordsSha256: string;
  records: T[];
}

export const SYNTH_E2E_STANDARD_ID = 'e2e00001-0000-0000-0000-000000000001';
export const SYNTH_E2E_STANDARD_CODE = 'E2E_SYNTH_2026';
export const SYNTH_E2E_CLAUSE_ID = 'e2e00002-0000-0000-0000-000000000001';
export const SYNTH_E2E_REQ_1_ID = 'e2e00003-0000-0000-0000-000000000001';
export const SYNTH_E2E_REQ_2_ID = 'e2e00003-0000-0000-0000-000000000002';

export const UNIT_IDS = {
  PRESIDENCY: '11111111-1111-1111-1111-111111111111',
  DEAN_QUALITY: '22222222-2222-2222-2222-222222222222',
  FAC_IT: '33333333-3333-3333-3333-333333333333',
  HEALTH_CENTER: '66666666-6666-6666-6666-666666666666',
};

export const ISO_21001_STANDARD_ID = '88888888-9999-9999-9999-999999999999';
export const ISO_9001_STANDARD_ID = '99999999-9999-9999-9999-999999999999';
export const CYCLE_ID = '88888888-8888-8888-8888-888888888888';

export function resolveJsonStorageRoot(): string {
  const configured = process.env.ZU_JSON_STORAGE_ROOT?.trim();
  if (configured) {
    return path.resolve(configured);
  }
  const localAppData = process.env.LOCALAPPDATA || process.env.HOME || '';
  return path.resolve(path.join(localAppData, 'ZU-ISO-JSON'));
}

function normalizeCollectionFile(collectionName: string): string {
  return path.join(resolveJsonStorageRoot(), 'state', `${collectionName}.json`);
}

function readCollection<T extends Record<string, unknown> = Record<string, unknown>>(collectionName: string): T[] {
  const filePath = normalizeCollectionFile(collectionName);
  if (!fs.existsSync(filePath)) {
    throw new Error(`JSON collection file not found: ${filePath}`);
  }
  const raw = fs.readFileSync(filePath, 'utf8');
  const envelope = JSON.parse(raw) as JsonCollectionEnvelope<T>;
  return Array.isArray(envelope.records) ? envelope.records : [];
}

function writeCollection<T extends Record<string, unknown> = Record<string, unknown>>(
  collectionName: string,
  records: T[]
): void {
  const filePath = normalizeCollectionFile(collectionName);
  const existingStat = fs.existsSync(filePath) ? fs.statSync(filePath) : null;
  const schemaVersion = '1.0.0';
  const recordsJson = JSON.stringify(records, null, 2);
  const recordsSha256 = crypto.createHash('sha256').update(recordsJson, 'utf8').digest('hex');

  const envelope: JsonCollectionEnvelope<T> = {
    schemaVersion,
    collectionName,
    updatedAtUtc: new Date().toISOString(),
    recordCount: records.length,
    recordsSha256,
    records,
  };

  const payload = JSON.stringify(envelope, null, 2);
  const tmpPath = `${filePath}.e2e-${process.pid}-${Date.now()}.tmp`;
  fs.writeFileSync(tmpPath, payload, 'utf8');
  fs.renameSync(tmpPath, filePath);

  // Advance file mtime so FileSystemJsonStore.ReloadExternalChangesIfNeededAsync always detects external E2E writes
  const minNextMs = Math.max(Date.now(), existingStat ? existingStat.mtimeMs + 50 : Date.now() + 50);
  const bumpedDate = new Date(minNextMs);
  fs.utimesSync(filePath, bumpedDate, bumpedDate);
}

function sameId(a: unknown, b: unknown): boolean {
  return String(a ?? '').toLowerCase() === String(b ?? '').toLowerCase();
}

export async function assertIsolatedDisposableDatabase(): Promise<void> {
  const root = resolveJsonStorageRoot();
  const defaultProdRoot = path.resolve(path.join(process.env.LOCALAPPDATA || process.env.HOME || '', 'ZU-ISO-JSON'));

  if (process.env.E2E_REQUIRE_ISOLATED_JSON === 'true' && root.toLowerCase() === defaultProdRoot.toLowerCase()) {
    throw new Error(
      `REFUSING DEFAULT PRODUCTION JSON ROOT (${root}). Set ZU_JSON_STORAGE_ROOT to an isolated E2E directory.`
    );
  }

  const manifestPath = path.join(root, 'manifest.json');
  const auditsPath = path.join(root, 'state', 'audits.json');
  if (!fs.existsSync(manifestPath) || !fs.existsSync(auditsPath)) {
    throw new Error(`JSON storage root '${root}' is not initialized (missing manifest.json or state/audits.json).`);
  }
}

function handleJsonQuery<T = Record<string, unknown>>(sql: string, params: unknown[] = []): T[] {
  const normalized = sql.replace(/\s+/g, ' ').trim();

  // 1. SELECT COUNT(*)::text AS count FROM quality_officer_appointments
  if (/SELECT COUNT\(\*\)::text AS count FROM quality_officer_appointments/i.test(normalized)) {
    const rows = readCollection('quality_officer_appointments');
    return [{ count: String(rows.length) }] as unknown as T[];
  }

  // 2. SELECT id::text AS id FROM audits WHERE id = $1 [AND organizational_unit_id = $2 AND iso_standard_id = $3]
  if (/SELECT id::text AS id FROM audits WHERE id = \$1/i.test(normalized)) {
    const audits = readCollection('audits');
    const [auditId, unitId, stdId] = params;
    const matched = audits.filter(a => {
      if (!sameId(a.id, auditId)) return false;
      if (unitId !== undefined && !sameId(a.organizationalUnitId, unitId)) return false;
      if (stdId !== undefined && !sameId(a.isoStandardId, stdId)) return false;
      return true;
    });
    return matched.map(a => ({ id: String(a.id) })) as unknown as T[];
  }

  // 3. SELECT scope_snapshot_sha256, snapshot_payload::text AS snapshot_payload FROM audit_scope_snapshots WHERE audit_id = $1
  if (/FROM audit_scope_snapshots\s+WHERE audit_id = \$1/i.test(normalized)) {
    const snaps = readCollection('audit_scope_snapshots')
      .filter(s => sameId(s.auditId, params[0]))
      .sort((a, b) => Date.parse(String(b.ratifiedAtUtc || '')) - Date.parse(String(a.ratifiedAtUtc || '')));
    return snaps.slice(0, 1).map(s => ({
      scope_snapshot_sha256: String(s.scopeSnapshotSha256 ?? ''),
      snapshot_payload: String(s.snapshotPayloadJson ?? '[]'),
    })) as unknown as T[];
  }

  // 4. SELECT ev.id::text AS id FROM evidence_versions ev JOIN evidence_documents ed ... WHERE ed.document_code = $1 AND ev.version_number = <n>
  if (/FROM evidence_versions ev\s+JOIN evidence_documents ed/i.test(normalized)) {
    const verMatch = /ev\.version_number\s*=\s*(\d+)/i.exec(normalized);
    const targetVer = verMatch ? Number(verMatch[1]) : Number(params[1]);
    const docs = readCollection('evidence_documents');
    const vers = readCollection('evidence_versions');
    const matchingDocIds = new Set(
      docs.filter(d => String(d.documentCode ?? '') === String(params[0] ?? '')).map(d => String(d.id).toLowerCase())
    );
    const matched = vers.filter(
      v => matchingDocIds.has(String(v.evidenceDocumentId ?? '').toLowerCase()) && Number(v.versionNumber) === targetVer
    );
    return matched.map(v => ({ id: String(v.id) })) as unknown as T[];
  }

  // 5. SELECT id::text AS id FROM audit_findings WHERE audit_id = $1 ORDER BY logged_at_utc DESC LIMIT 1
  if (/FROM audit_findings WHERE audit_id = \$1/i.test(normalized)) {
    const findings = readCollection('audit_findings')
      .filter(f => sameId(f.auditId, params[0]))
      .sort((a, b) => Date.parse(String(b.loggedAtUtc || '')) - Date.parse(String(a.loggedAtUtc || '')));
    return findings.slice(0, 1).map(f => ({ id: String(f.id) })) as unknown as T[];
  }

  // 6. SELECT current_status::text AS current_status, final_compliance_rating FROM audits WHERE id = $1
  //    or SELECT current_status FROM public.audits WHERE id = $1
  if (/SELECT current_status(?:::text AS current_status,\s*final_compliance_rating)? FROM (?:public\.)?audits WHERE id = \$1/i.test(normalized)) {
    const audits = readCollection('audits').filter(a => sameId(a.id, params[0]));
    return audits.map(a => ({
      current_status: String(a.currentStatus ?? ''),
      final_compliance_rating: a.finalComplianceRating ?? null,
    })) as unknown as T[];
  }

  // 7. SELECT u.employee_number FROM quality_officer_appointments a JOIN users u ...
  if (/FROM quality_officer_appointments a\s+JOIN users u/i.test(normalized)) {
    const appts = readCollection('quality_officer_appointments').filter(
      a => sameId(a.organizationalUnitId, params[0]) && String(a.appointmentStatus) === 'Active'
    );
    const users = readCollection('users');
    const userMap = new Map(users.map(u => [String(u.id).toLowerCase(), u]));
    return appts
      .map(a => userMap.get(String(a.newOfficerUserId ?? '').toLowerCase()))
      .filter((u): u is Record<string, unknown> => !!u)
      .map(u => ({ employee_number: String(u.employeeNumber ?? '') })) as unknown as T[];
  }

  // 8. SELECT id FROM public.users WHERE employee_number = $1 OR username = $2 LIMIT 1
  if (/SELECT id FROM public\.users WHERE employee_number = \$1 OR username = \$2/i.test(normalized)) {
    const users = readCollection('users').filter(
      u => String(u.employeeNumber ?? '') === String(params[0] ?? '') || String(u.username ?? '') === String(params[1] ?? '')
    );
    return users.slice(0, 1).map(u => ({ id: String(u.id) })) as unknown as T[];
  }

  // 9. SELECT id, password_hash FROM public.users WHERE employee_number = $1 LIMIT 1
  if (/SELECT id, password_hash FROM public\.users WHERE employee_number = \$1/i.test(normalized)) {
    const users = readCollection('users').filter(
      u => String(u.employeeNumber ?? '') === String(params[0] ?? '')
    );
    return users.slice(0, 1).map(u => ({
      id: String(u.id),
      password_hash: String(u.passwordHash ?? ''),
    })) as unknown as T[];
  }

  // 10. UPDATE public.users SET is_active = TRUE, password_hash = $2, employee_number = $3, full_name_ar = $4, full_name_en = $5 WHERE id = $1
  if (/UPDATE public\.users SET is_active = TRUE/i.test(normalized)) {
    const users = readCollection('users');
    const [userId, hash, empNum, nameAr, nameEn] = params;
    for (const u of users) {
      if (sameId(u.id, userId)) {
        u.isActive = true;
        u.passwordHash = hash;
        u.employeeNumber = empNum;
        u.fullNameAr = nameAr;
        u.fullNameEn = nameEn;
      }
    }
    writeCollection('users', users);
    return [] as unknown as T[];
  }

  // 11. INSERT INTO public.users ... RETURNING id
  if (/INSERT INTO public\.users/i.test(normalized)) {
    const users = readCollection('users');
    const [username, email, empNum, nameAr, nameEn, hash] = params;
    const newId = crypto.randomUUID();
    users.push({
      id: newId,
      username,
      email,
      employeeNumber: empNum,
      fullNameAr: nameAr,
      fullNameEn: nameEn,
      passwordHash: hash,
      phoneNumber: null,
      isActive: true,
      createdAtUtc: new Date().toISOString(),
    });
    writeCollection('users', users);
    return [{ id: newId }] as unknown as T[];
  }

  // 12. UPDATE public.user_role_assignments SET revoked_at_utc = NOW() WHERE user_id = $1 AND revoked_at_utc IS NULL
  if (/UPDATE public\.user_role_assignments SET revoked_at_utc = NOW\(\) WHERE user_id = \$1/i.test(normalized)) {
    const roles = readCollection('user_role_assignments');
    const now = new Date().toISOString();
    let changed = false;
    for (const r of roles) {
      if (sameId(r.userId, params[0]) && !r.revokedAtUtc) {
        r.revokedAtUtc = now;
        changed = true;
      }
    }
    if (changed) writeCollection('user_role_assignments', roles);
    return [] as unknown as T[];
  }

  // 13. UPDATE public.user_role_assignments SET revoked_at_utc = NOW() WHERE role_name = 'ROLE_HEALTH_CENTER_REP' AND revoked_at_utc IS NULL
  if (/UPDATE public\.user_role_assignments SET revoked_at_utc = NOW\(\) WHERE role_name = 'ROLE_HEALTH_CENTER_REP'/i.test(normalized)) {
    const roles = readCollection('user_role_assignments');
    const now = new Date().toISOString();
    let changed = false;
    for (const r of roles) {
      if (String(r.roleName ?? '') === 'ROLE_HEALTH_CENTER_REP' && !r.revokedAtUtc) {
        r.revokedAtUtc = now;
        changed = true;
      }
    }
    if (changed) writeCollection('user_role_assignments', roles);
    return [] as unknown as T[];
  }

  // 14. UPDATE public.health_center_rep_assignments SET assignment_status = 'Revoked' ...
  if (/UPDATE public\.health_center_rep_assignments SET assignment_status = 'Revoked'/i.test(normalized)) {
    const assignments = readCollection('health_center_rep_assignments');
    const now = new Date().toISOString();
    let changed = false;
    for (const a of assignments) {
      if (String(a.assignmentStatus ?? '') === 'Active' && !a.effectiveToUtc) {
        a.assignmentStatus = 'Revoked';
        a.effectiveToUtc = now;
        a.revokedByUserId = params[0];
        a.terminationReason = 'E2E clean baseline reset prior to Phase 2B test run';
        changed = true;
      }
    }
    if (changed) writeCollection('health_center_rep_assignments', assignments);
    return [] as unknown as T[];
  }

  // 15. SELECT id FROM public.audits WHERE organizational_unit_id = $1 AND current_status <> 'Closed'
  if (/SELECT id FROM public\.audits WHERE organizational_unit_id = \$1 AND current_status <> 'Closed'/i.test(normalized)) {
    const audits = readCollection('audits')
      .filter(a => sameId(a.organizationalUnitId, params[0]) && String(a.currentStatus ?? '') !== 'Closed')
      .sort((a, b) => Date.parse(String(b.createdAtUtc || '')) - Date.parse(String(a.createdAtUtc || '')));
    return audits.slice(0, 1).map(a => ({ id: String(a.id) })) as unknown as T[];
  }

  // 16. INSERT INTO public.audits ... ON CONFLICT (id) DO UPDATE (Spec 08 urgent review fixtures)
  if (/INSERT INTO public\.audits.*ON CONFLICT \(id\) DO UPDATE/i.test(normalized)) {
    const [hcReviewId, hcReadyId, itUrgentId, cycleId, hcUnitId, itUnitId, stdId] = params;
    const audits = readCollection('audits');
    const nowMs = Date.now();
    const specs = [
      {
        id: String(hcReviewId),
        organizationalUnitId: String(hcUnitId),
        currentStatus: 'QualityReview',
        startDate: '2025-12-01T00:00:00.000Z',
        endDate: '2026-01-01T00:00:00.000Z',
        createdAtUtc: new Date(nowMs - 2 * 3600_000).toISOString(),
      },
      {
        id: String(hcReadyId),
        organizationalUnitId: String(hcUnitId),
        currentStatus: 'ReadyForClosure',
        startDate: '2025-12-02T00:00:00.000Z',
        endDate: '2026-01-02T00:00:00.000Z',
        createdAtUtc: new Date(nowMs - 1 * 3600_000).toISOString(),
      },
      {
        id: String(itUrgentId),
        organizationalUnitId: String(itUnitId),
        currentStatus: 'QualityReview',
        startDate: '2025-12-01T00:00:00.000Z',
        endDate: '2026-01-01T00:00:00.000Z',
        createdAtUtc: new Date(nowMs).toISOString(),
      },
    ];

    for (const s of specs) {
      const existing = audits.find(a => sameId(a.id, s.id));
      if (existing) {
        existing.currentStatus = s.currentStatus;
        existing.startDate = s.startDate;
        existing.endDate = s.endDate;
        existing.leadAuditorUserId = null;
      } else {
        audits.push({
          id: s.id,
          auditCycleId: String(cycleId),
          organizationalUnitId: s.organizationalUnitId,
          isoStandardId: String(stdId),
          currentStatus: s.currentStatus,
          startDate: s.startDate,
          endDate: s.endDate,
          leadAuditorUserId: null,
          scopeDescription: 'E2E Urgent Review Verification Fixture',
          createdAtUtc: s.createdAtUtc,
          finalComplianceRating: null,
        });
      }
    }
    writeCollection('audits', audits);
    return [] as unknown as T[];
  }

  // 17. INSERT INTO public.audits ... 'EvidenceCollection' ... RETURNING id (Spec 07)
  if (/INSERT INTO public\.audits.*'EvidenceCollection'.*RETURNING id/i.test(normalized)) {
    const audits = readCollection('audits');
    const [cycleId, hcUnitId, stdId] = params;
    const newId = crypto.randomUUID();
    const now = new Date();
    const end = new Date(now.getTime() + 30 * 86400_000);
    audits.push({
      id: newId,
      auditCycleId: String(cycleId),
      organizationalUnitId: String(hcUnitId),
      isoStandardId: String(stdId),
      currentStatus: 'EvidenceCollection',
      startDate: now.toISOString(),
      endDate: end.toISOString(),
      leadAuditorUserId: null,
      scopeDescription: 'E2E Phase 2B Submission Fixture Audit',
      createdAtUtc: now.toISOString(),
      finalComplianceRating: null,
    });
    writeCollection('audits', audits);
    return [{ id: newId }] as unknown as T[];
  }

  // 18. SELECT COUNT(*)::int AS cnt FROM public.official_audit_reports WHERE audit_id = $1
  if (/SELECT COUNT\(\*\)::int AS cnt FROM public\.official_audit_reports WHERE audit_id = \$1/i.test(normalized)) {
    const reports = readCollection('official_audit_reports').filter(r => sameId(r.auditId, params[0]));
    return [{ cnt: reports.length }] as unknown as T[];
  }

  // 19. SELECT id FROM public.unit_submission_attachments WHERE submission_request_id = $1 AND sanitized_file_name LIKE $2
  if (/FROM public\.unit_submission_attachments\s+WHERE submission_request_id = \$1 AND sanitized_file_name LIKE \$2/i.test(normalized)) {
    const likePattern = String(params[1] ?? '').replace(/%/g, '');
    const atts = readCollection('unit_submission_attachments')
      .filter(a => sameId(a.submissionRequestId, params[0]) && String(a.sanitizedFileName ?? '').includes(likePattern))
      .sort((a, b) => Date.parse(String(b.uploadedAtUtc || '')) - Date.parse(String(a.uploadedAtUtc || '')));
    return atts.slice(0, 1).map(a => ({ id: String(a.id) })) as unknown as T[];
  }

  // 20. DELETE FROM public.workflow_transitions WHERE audit_id IN ($1, $2, $3)
  if (/DELETE FROM public\.workflow_transitions WHERE audit_id IN/i.test(normalized)) {
    const idSet = new Set(params.map(p => String(p ?? '').toLowerCase()));
    const transitions = readCollection('workflow_transitions');
    const remaining = transitions.filter(t => !idSet.has(String(t.auditId ?? '').toLowerCase()));
    if (remaining.length !== transitions.length) {
      writeCollection('workflow_transitions', remaining);
    }
    return [] as unknown as T[];
  }

  // 21. DELETE FROM public.audits WHERE id IN ($1, $2, $3)
  if (/DELETE FROM public\.audits WHERE id IN/i.test(normalized)) {
    const idSet = new Set(params.map(p => String(p ?? '').toLowerCase()));
    const audits = readCollection('audits');
    const remaining = audits.filter(a => !idSet.has(String(a.id ?? '').toLowerCase()));
    if (remaining.length !== audits.length) {
      writeCollection('audits', remaining);
    }
    return [] as unknown as T[];
  }

  throw new Error(`Unhandled E2E JSON storage query: ${normalized}`);
}

export async function queryAppDb<T = Record<string, unknown>>(
  sql: string,
  params: unknown[] = []
): Promise<T[]> {
  await assertIsolatedDisposableDatabase();
  return handleJsonQuery<T>(sql, params);
}

export async function queryDbaDb<T = Record<string, unknown>>(
  sql: string,
  params: unknown[] = []
): Promise<T[]> {
  await assertIsolatedDisposableDatabase();
  return handleJsonQuery<T>(sql, params);
}

/**
 * TEST-ONLY SYNTHETIC SCOPE FIXTURE.
 * Explicitly separate from official ISO_21001_2025 (left empty/unratified).
 */
export async function ensureSyntheticE2eStandard(): Promise<{
  standardId: string;
  code: string;
  req1Id: string;
  req2Id: string;
}> {
  await assertIsolatedDisposableDatabase();

  const requirements = readCollection('iso_requirements');
  const existingReqs = requirements.filter(
    r => sameId(r.id, SYNTH_E2E_REQ_1_ID) || sameId(r.id, SYNTH_E2E_REQ_2_ID)
  );
  if (existingReqs.length >= 2) {
    return {
      standardId: SYNTH_E2E_STANDARD_ID,
      code: SYNTH_E2E_STANDARD_CODE,
      req1Id: SYNTH_E2E_REQ_1_ID,
      req2Id: SYNTH_E2E_REQ_2_ID,
    };
  }

  const standards = readCollection('iso_standards');
  if (!standards.some(s => sameId(s.id, SYNTH_E2E_STANDARD_ID))) {
    standards.push({
      id: SYNTH_E2E_STANDARD_ID,
      code: SYNTH_E2E_STANDARD_CODE,
      titleAr: 'معيار اختباري اصطناعي E2E (بيانات اختبار فقط)',
      titleEn: 'Synthetic E2E Scope Test Standard (Test Fixture Only)',
      versionYear: 2026,
      isActive: true,
    });
    writeCollection('iso_standards', standards);
  }

  const clauses = readCollection('iso_clauses');
  if (!clauses.some(c => sameId(c.id, SYNTH_E2E_CLAUSE_ID))) {
    clauses.push({
      id: SYNTH_E2E_CLAUSE_ID,
      isoStandardId: SYNTH_E2E_STANDARD_ID,
      clauseNumber: 'E2E-4.1',
      titleAr: 'بند اختباري اصطناعي',
      titleEn: 'Synthetic Test Clause',
    });
    writeCollection('iso_clauses', clauses);
  }

  let reqChanged = false;
  if (!requirements.some(r => sameId(r.id, SYNTH_E2E_REQ_1_ID))) {
    requirements.push({
      id: SYNTH_E2E_REQ_1_ID,
      isoClauseId: SYNTH_E2E_CLAUSE_ID,
      requirementCode: 'SYNTH-REQ-01',
      descriptionAr: 'متطلب اختباري اصطناعي أول للتغطية بالأدلة (E2E فقط)',
      descriptionEn: 'Synthetic E2E requirement 01 for evidence coverage',
      isMandatory: true,
      defaultEvidenceGuidance: null,
    });
    reqChanged = true;
  }
  if (!requirements.some(r => sameId(r.id, SYNTH_E2E_REQ_2_ID))) {
    requirements.push({
      id: SYNTH_E2E_REQ_2_ID,
      isoClauseId: SYNTH_E2E_CLAUSE_ID,
      requirementCode: 'SYNTH-REQ-02',
      descriptionAr: 'متطلب اختباري اصطناعي ثانٍ لحالات عدم الانطباق المبررة (E2E فقط)',
      descriptionEn: 'Synthetic E2E requirement 02 for justified exclusion',
      isMandatory: false,
      defaultEvidenceGuidance: null,
    });
    reqChanged = true;
  }
  if (reqChanged) {
    writeCollection('iso_requirements', requirements);
  }

  return {
    standardId: SYNTH_E2E_STANDARD_ID,
    code: SYNTH_E2E_STANDARD_CODE,
    req1Id: SYNTH_E2E_REQ_1_ID,
    req2Id: SYNTH_E2E_REQ_2_ID,
  };
}

/**
 * TEST-ONLY SIMULATED AUTHORITATIVE SCANNER WORKER STEP.
 * Updates evidence_versions, appends an immutable event to evidence_security_scan_events,
 * and promotes PendingScan mappings in evidence_requirement_mappings inside JSON storage.
 */
export async function simulateAuthoritativeScannerPassed(
  versionId: string,
  notes = 'SIMULATED_E2E_TEST_SCAN_ONLY: ClamAV worker simulation in isolated JSON storage'
): Promise<{
  version_id: string;
  resulting_scan_status: string;
  promoted_mapping_count: number;
}> {
  await assertIsolatedDisposableDatabase();

  const versions = readCollection('evidence_versions');
  const ver = versions.find(v => sameId(v.id, versionId));
  if (!ver) {
    throw new Error(`Evidence version ${versionId} not found in JSON storage.`);
  }

  const sha256 = String(ver.sha256Hash ?? '');
  const corrId = `E2E-SIM-SCAN-${versionId.slice(0, 8)}-${Date.now()}`;
  const now = new Date().toISOString();

  ver.fileSecurityScanStatus = 'Passed';
  ver.scannerIdentity = 'zu-clamav-daemon';
  ver.scannerName = 'ClamAV';
  ver.scannerEngineVersion = '1.4.2-e2e-sim';
  ver.scannerDefinitionVersion = '27450-sim';
  ver.scannedFileSha256 = sha256;
  ver.scanReportCorrelationId = corrId;
  ver.securityScannedAtUtc = now;
  writeCollection('evidence_versions', versions);

  const scanEvents = readCollection('evidence_security_scan_events');
  scanEvents.push({
    id: crypto.randomUUID(),
    evidenceVersionId: String(ver.id),
    scannerIdentity: 'zu-clamav-daemon',
    scannerName: 'ClamAV',
    scannerEngineVersion: '1.4.2-e2e-sim',
    scannerDefinitionVersion: '27450-sim',
    scannedAtUtc: now,
    resultReceivedAtUtc: now,
    scannedFileSha256: sha256,
    scanResult: 'Passed',
    scanReportCorrelationId: corrId,
    scannerNotes: notes,
    recordedByDbRole: 'zu_iso_scanner_service',
    createdAtUtc: now,
  });
  writeCollection('evidence_security_scan_events', scanEvents);

  const mappings = readCollection('evidence_requirement_mappings');
  let promotedCount = 0;
  for (const m of mappings) {
    if (sameId(m.evidenceVersionId, versionId) && String(m.mappingOperationalStatus ?? '') === 'PendingScan') {
      m.mappingOperationalStatus = 'Active';
      m.isActive = true;
      promotedCount++;
    }
  }
  if (promotedCount > 0) {
    writeCollection('evidence_requirement_mappings', mappings);
  }

  return {
    version_id: String(ver.id),
    resulting_scan_status: 'Passed',
    promoted_mapping_count: promotedCount,
  };
}

export async function simulateSubmissionAttachmentScannerPassed(
  attachmentId: string,
  notes = 'SIMULATED_E2E_TEST_SCAN_ONLY: ClamAV worker simulation on Phase 2B attachment'
): Promise<void> {
  await assertIsolatedDisposableDatabase();

  const attachments = readCollection('unit_submission_attachments');
  const att = attachments.find(a => sameId(a.id, attachmentId));
  if (!att) {
    throw new Error(`Submission attachment ${attachmentId} not found in JSON storage.`);
  }

  const sha256 = String(att.sha256Hash ?? '');
  const corrId = `E2E-P2B-SCAN-${attachmentId.slice(0, 8)}-${Date.now()}`;
  const now = new Date().toISOString();

  att.fileSecurityScanStatus = 'Passed';
  att.scannerIdentity = 'zu-clamav-daemon';
  att.scannerName = 'ClamAV';
  att.scannerEngineVersion = '1.4.2-e2e-sim';
  att.scannerDefinitionVersion = '27450-sim';
  att.scannedFileSha256 = sha256;
  att.scanReportCorrelationId = corrId;
  att.securityScannedAtUtc = now;
  att.securityScanReceivedAtUtc = now;
  att.securityScanNotes = notes;
  writeCollection('unit_submission_attachments', attachments);

  const scanEvents = readCollection('unit_submission_attachment_scan_events');
  scanEvents.push({
    id: crypto.randomUUID(),
    attachmentId: String(att.id),
    scanStatus: 'Passed',
    scannerIdentity: 'zu-clamav-daemon',
    scannerName: 'ClamAV',
    scannerEngineVersion: '1.4.2-e2e-sim',
    scannerDefinitionVersion: '27450-sim',
    scannedFileSha256: sha256,
    scanReportCorrelationId: corrId,
    scannerReportedAtUtc: now,
    resultReceivedAtUtc: now,
    eventIngestedAtUtc: now,
    notes,
  });
  writeCollection('unit_submission_attachment_scan_events', scanEvents);
}

export async function closeDbPools(): Promise<void> {
  // No PostgreSQL connection pools remain in JSON Storage Engine mode.
}
