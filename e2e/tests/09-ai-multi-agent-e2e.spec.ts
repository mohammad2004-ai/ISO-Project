import * as crypto from 'node:crypto';
import * as fs from 'node:fs';
import * as path from 'node:path';
import { test, expect, type Locator, type Page } from '@playwright/test';
import {
  TEST_ACCOUNTS,
  apiRequestAsUser,
  attachTelemetry,
  createMinimalDocxWithTableBuffer,
  createSearchableArabicPdfBuffer,
  loginViaUi
} from '../helpers/fixtures';
import {
  CYCLE_ID,
  SYNTH_E2E_REQ_1_ID,
  SYNTH_E2E_STANDARD_ID,
  UNIT_IDS,
  assertIsolatedDisposableDatabase,
  closeDbPools,
  ensureSyntheticE2eStandard,
  queryAppDb,
  resolveJsonStorageRoot,
  simulateAuthoritativeScannerPassed
} from '../helpers/db';

async function selectOptionMatching(select: Locator, pattern: RegExp): Promise<void> {
  const options = select.locator('option');
  const count = await options.count();
  for (let i = 0; i < count; i++) {
    const text = (await options.nth(i).textContent()) || '';
    const value = await options.nth(i).getAttribute('value');
    if (value && pattern.test(text)) {
      await select.selectOption(value);
      return;
    }
  }
  throw new Error(`No <option> matched pattern ${pattern}`);
}

function readStateCollection(collectionName: string): Array<Record<string, unknown>> {
  const filePath = path.join(resolveJsonStorageRoot(), 'state', `${collectionName}.json`);
  const parsed = JSON.parse(fs.readFileSync(filePath, 'utf8'));
  return Array.isArray(parsed.records) ? parsed.records : [];
}

function sameUuid(a: unknown, b: string): boolean {
  return String(a ?? '').trim().toLowerCase() === b.trim().toLowerCase();
}

async function prepareSyntheticAuditAndUploadFileViaUi(
  page: Page,
  runTag: string,
  docCode: string,
  uploadFile: { name: string; mimeType: string; buffer: Buffer }
): Promise<{ auditId: string; auditRow: Locator; versionId: string; expectedSha256: string }> {
  const expectedSha256 = crypto.createHash('sha256').update(uploadFile.buffer).digest('hex').toLowerCase();

  await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

  const stdCheck = await apiRequestAsUser(
    TEST_ACCOUNTS.QM.employeeNumber,
    TEST_ACCOUNTS.QM.password,
    'POST',
    `/api/v1/standards/${SYNTH_E2E_STANDARD_ID}/ratify`,
    { ratificationDecreeRef: `E2E-AI-DECREE-${runTag}` }
  );
  expect([200, 409]).toContain(stdCheck.status);

  // 1. Schedule HEALTH_CENTER Audit on E2E_SYNTH_2026 via UI
  await page.getByRole('button', { name: /عمليات التدقيق|Audits/i }).first().click();
  const stdFilterSelect = page.locator('main select').nth(1);
  if ((await stdFilterSelect.locator(`option[value="${SYNTH_E2E_STANDARD_ID}"]`).count()) > 0) {
    await stdFilterSelect.selectOption(SYNTH_E2E_STANDARD_ID);
  }

  await page.getByRole('button', { name: /جدولة تدقيق إداري جديد|جدولة تدقيق جديد|Schedule New Audit|Schedule Audit/i }).first().click();
  const schedModal = page.locator('div.fixed', { hasText: /جدولة عملية تدقيق|Schedule Audit/i }).first();
  const selects = schedModal.locator('select');
  await selects.nth(0).selectOption(CYCLE_ID);
  await selects.nth(1).selectOption(UNIT_IDS.HEALTH_CENTER);
  await selects.nth(2).selectOption(SYNTH_E2E_STANDARD_ID);
  const dateInputs = schedModal.locator('input[type="date"]');
  await dateInputs.nth(0).fill('2026-11-21');
  await dateInputs.nth(1).fill('2026-12-25');
  await schedModal.locator('textarea').first().fill(`Physical Evidence Live E2E Audit ${runTag}`);

  const createAuditRespPromise = page.waitForResponse(
    res => res.url().includes('/api/v1/audits') && res.request().method() === 'POST'
  );
  await schedModal.getByRole('button', { name: /اعتماد وجدولة التدقيق|Schedule Audit/i }).click();
  const createAuditResp = await createAuditRespPromise;
  expect(createAuditResp.status()).toBe(201);
  const createdAuditJson = await createAuditResp.json();
  const auditId: string = createdAuditJson.id;
  expect(auditId).toBeTruthy();
  await expect(schedModal).toBeHidden({ timeout: 15000 });

  const auditRow = page.locator('tbody tr', { hasText: auditId }).first();
  await expect(auditRow).toBeVisible({ timeout: 15000 });

  // 2. Promote Draft -> Ready (if created in Draft), classify scope, then Start Collection
  if (createdAuditJson.currentStatus === 'Draft') {
    await auditRow.getByRole('button', { name: /اعتماد الجاهزية|Promote/i }).click();
    const promoteModal = page.locator('div.fixed', { hasText: /جاهز للبدء|Promote Audit/i }).first();
    await promoteModal.locator('textarea').first().fill('اعتماد جاهزية التدقيق لاختبار استخراج الأدلة الفعلية E2E.');
    await promoteModal.getByRole('button', { name: /متابعة للمراجعة|Proceed to Review|التالي|Next/i }).click();
    await promoteModal.getByRole('button', { name: /تأكيد اعتماد الجاهزية|Confirm Promotion/i }).click();
    await expect(promoteModal).toBeHidden({ timeout: 15000 });
  }
  await expect(auditRow.getByText(/جاهز للبدء|Ready/i).first()).toBeVisible({ timeout: 15000 });

  // Classify SYNTH-REQ-01 Applicable and SYNTH-REQ-02 NotApplicable
  await auditRow.getByRole('button', { name: /النطاق|Scope/i }).click();
  const scopeModal = page.locator('div.fixed', { hasText: /نطاق التدقيق|Audit Scope/i }).first();
  await expect(scopeModal.getByText(/SYNTH-REQ-01/)).toBeVisible({ timeout: 10000 });
  await expect(scopeModal.getByText(/SYNTH-REQ-02/)).toBeVisible();

  const req1Card = scopeModal
    .locator('div.rounded-xl, div.rounded-lg, div.border')
    .filter({ hasText: 'SYNTH-REQ-01' })
    .filter({ hasNotText: 'SYNTH-REQ-02' })
    .last();
  await req1Card.getByRole('button', { name: /^ينطبق$|^Applicable$/i }).click();

  const req2Card = scopeModal
    .locator('div.rounded-xl, div.rounded-lg, div.border')
    .filter({ hasText: 'SYNTH-REQ-02' })
    .filter({ hasNotText: 'SYNTH-REQ-01' })
    .last();
  await req2Card.getByRole('button', { name: /لا ينطبق|Not Applicable/i }).click();
  await req2Card.locator('input, textarea').first().fill('متطلب خارج نطاق العيادة التجريبية لاختبار E2E');

  await scopeModal.getByRole('button', { name: /حفظ تصنيفات النطاق|Save Classifications/i }).click();
  await expect(scopeModal.getByText(/تم حفظ|saved/i).first()).toBeVisible({ timeout: 10000 });

  await scopeModal.getByRole('button', { name: /اعتماد وتجميد لقطة النطاق|Ratify & Freeze/i }).click();
  await expect(scopeModal.getByText(/النطاق معتمد ومجمّد|Scope Ratified & Frozen/i)).toBeVisible({ timeout: 15000 });
  await scopeModal.locator('button').first().click();
  await expect(scopeModal).toBeHidden({ timeout: 10000 });

  await auditRow.getByRole('button', { name: /بدء جمع الأدلة|Start Collection/i }).click();
  const startCollModal = page.locator('div.fixed', { hasText: /جمع الأدلة|Evidence Collection/i }).first();
  await startCollModal.locator('textarea').first().fill('بدء مرحلة جمع الأدلة لاختبار استخراج الملفات الفعلية.');
  await startCollModal.getByRole('button', { name: /التالي|مراجعة الطلب|Next/i }).click();
  await startCollModal.getByRole('button', { name: /تأكيد وبدء جمع الأدلة|Confirm/i }).click();
  await expect(startCollModal).toBeHidden({ timeout: 15000 });
  await expect(auditRow.getByText(/^جمع الأدلة$|^Evidence Collection$/i).first()).toBeVisible({ timeout: 15000 });

  // 3. Upload physical evidence file via UI & complete test-only scanner fixture
  await auditRow.getByRole('button', { name: /^الأدلة$|^Evidence$/i }).click();
  const evWorkspace = page.locator('div.fixed', { hasText: /ساحة الأدلة|Evidence Workspace/i }).first();
  await expect(evWorkspace).toBeVisible({ timeout: 10000 });

  await evWorkspace.getByRole('button', { name: /تعريف وثيقة|New Document/i }).click();
  const createDocModal = page.locator('div.fixed', { hasText: /تعريف وثيقة دليل تدقيقي جديدة|Define New Evidence Document/i }).last();
  await createDocModal.locator('input').nth(0).fill(docCode);
  await createDocModal.locator('input').nth(1).fill(`سجل تدقيق المركز الصحي التجريبي ${runTag}`);
  await createDocModal.getByRole('button', { name: /حفظ الوثيقة|Save Document/i }).click();
  await expect(createDocModal).toBeHidden({ timeout: 15000 });

  await evWorkspace.getByRole('button', { name: /رفع نسخة دليل|Upload Evidence/i }).click();
  const uploadModal = page.locator('div.fixed', { hasText: /رفع نسخة دليل تدقيقي جديدة|Upload Evidence Version|Upload New Evidence/i }).last();
  await selectOptionMatching(uploadModal.locator('select').nth(0), new RegExp(docCode));
  await uploadModal.locator('select').nth(1).selectOption(SYNTH_E2E_REQ_1_ID);
  await uploadModal.locator('#evidence-file-input').setInputFiles(uploadFile);
  await uploadModal.locator('textarea').first().fill(`دليل تشغيلي فعلي لاختبار استخراج المحتوى ${runTag}`);
  await uploadModal.getByRole('button', { name: /رفع النسخة واعتمادها|Upload Version/i }).click();
  await expect(uploadModal).toBeHidden({ timeout: 15000 });

  const v1Rows = await queryAppDb<{ id: string }>(
    `SELECT ev.id::text AS id
     FROM evidence_versions ev
     JOIN evidence_documents ed ON ed.id = ev.evidence_document_id
     WHERE ed.document_code = $1 AND ev.version_number = 1`,
    [docCode]
  );
  expect(v1Rows.length).toBe(1);
  const versionId = v1Rows[0].id;
  await simulateAuthoritativeScannerPassed(versionId, `Clean ClamAV scan for physical evidence E2E (${runTag})`);

  // Verify opaque .bin storage path, Active lifecycle, Passed scan, and Active mapping in Native JSON
  const storedVersions = readStateCollection('evidence_versions');
  const verRecord = storedVersions.find(v => sameUuid(v.id, versionId));
  expect(verRecord).toBeTruthy();
  expect(verRecord?.lifecycleStatus).toBe('Active');
  expect(verRecord?.fileSecurityScanStatus).toBe('Passed');
  expect(verRecord?.sha256Hash).toBe(expectedSha256);
  expect(String(verRecord?.storagePath ?? '')).toMatch(/\.bin$/i);

  const storedMappings = readStateCollection('evidence_requirement_mappings');
  const activeMap = storedMappings.find(m => sameUuid(m.evidenceVersionId, versionId) && sameUuid(m.auditId, auditId));
  expect(activeMap).toBeTruthy();
  expect(activeMap?.isActive).toBe(true);
  expect(activeMap?.mappingOperationalStatus).toBe('Active');

  await evWorkspace.getByRole('button', { name: /إغلاق الساحة|Close Workspace/i }).click();
  await expect(evWorkspace).toBeHidden({ timeout: 10000 });

  return { auditId, auditRow, versionId, expectedSha256 };
}

test.describe('09. Live 4-Tier Physical Evidence Ingestion, AI Grounding & QM Governance (E2E)', () => {
  test.setTimeout(300_000);

  test.beforeAll(async () => {
    await assertIsolatedDisposableDatabase();
    await ensureSyntheticE2eStandard();
  });

  test.afterAll(async () => {
    await closeDbPools();
  });

  test('physical PDF upload (.bin) -> extraction -> retrieval -> live Ollama with zero supplemental text & reload persistence', async ({ page }) => {
    test.setTimeout(300_000);
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [409] });
    const runTag = `${Date.now().toString().slice(-6)}P`;
    const docCode = `HC-PDF-E2E-${runTag}`;
    const pdfFilename = `hc-ai-evidence-${runTag}.pdf`;
    const distinctiveToken = `PHYSICAL-PDF-GROUNDING-PROOF-${runTag}`;
    const pdfBuffer = createSearchableArabicPdfBuffer(
      'متطلب اختباري اصطناعي أول للتغطية بالأدلة معتمد في المركز الصحي',
      distinctiveToken
    );

    const { auditId, auditRow, versionId, expectedSha256 } = await prepareSyntheticAuditAndUploadFileViaUi(
      page,
      runTag,
      docCode,
      {
        name: pdfFilename,
        mimeType: 'application/pdf',
        buffer: pdfBuffer
      }
    );

    // Open Multi-Agent AI Review Panel in UI & verify live READY status
    await auditRow.getByRole('button', { name: /AI استشاري|AI Review/i }).click();
    const aiModal = page.locator('div.fixed', { hasText: /المساعد التحليلي متعدد الوكلاء|Multi-Agent AI Advisory/i }).first();
    await expect(aiModal).toBeVisible({ timeout: 10000 });
    await expect(aiModal.getByText(/State:\s*READY/i)).toBeVisible({ timeout: 20000 });
    await expect(aiModal.getByText(/مخرجات استشارية|Strictly Advisory/i).first()).toBeVisible();

    // MANDATORY: Leave SupplementalEvidenceText completely empty
    const supplementalBox = aiModal.locator('textarea').first();
    await expect(supplementalBox).toHaveValue('');

    const runBtn = aiModal.getByRole('button', { name: /تشغيل التحليل الاستشاري|Run Advisory Analysis/i });
    await expect(runBtn).toBeEnabled({ timeout: 10000 });

    const aiAnalyzePromise = page.waitForResponse(
      res => res.url().includes(`/api/v1/audits/${auditId}/ai-analyze`) && res.request().method() === 'POST',
      { timeout: 240_000 }
    );
    await runBtn.click();
    const aiAnalyzeResp = await aiAnalyzePromise;
    expect(aiAnalyzeResp.status()).toBe(200);

    const requestJson = aiAnalyzeResp.request().postDataJSON() as Record<string, unknown> | null;
    expect(String(requestJson?.supplementalEvidenceText ?? '').trim()).toBe('');

    const aiBundle = await aiAnalyzeResp.json();
    expect(aiBundle.advisoryOnly).toBe(true);
    expect(aiBundle.usedLlmInference).toBe(true);
    expect(aiBundle.degradedMode).toBe(false);
    expect(aiBundle.executionStatus).toBe('COMPLETED_WITH_LLM');
    expect(Array.isArray(aiBundle.drafts)).toBe(true);
    expect(aiBundle.drafts.length).toBe(1);
    expect(Array.isArray(aiBundle.agentTraces)).toBe(true);
    expect(aiBundle.agentTraces.length).toBeGreaterThanOrEqual(5);

    const warnings: string[] = Array.isArray(aiBundle.extractionWarnings) ? aiBundle.extractionWarnings : [];
    expect(warnings.some(w => w.includes('.bin'))).toBe(false);

    const evalVersions: Array<Record<string, unknown>> = Array.isArray(aiBundle.evaluatedEvidenceVersions)
      ? aiBundle.evaluatedEvidenceVersions
      : [];
    const evalPdf = evalVersions.find(v => sameUuid(v.evidenceVersionId, versionId));
    expect(evalPdf).toBeTruthy();
    expect(evalPdf?.originalFileName).toBe(pdfFilename);
    expect(evalPdf?.transmissionMode).toBe('Base64File');
    expect(evalPdf?.sha256Hash).toBe(expectedSha256);

    const draft = aiBundle.drafts[0];
    expect(draft.criticVerdict).toBe('APPROVED');
    const matchedLocators: Array<Record<string, unknown>> = Array.isArray(draft.matchedLocators) ? draft.matchedLocators : [];
    expect(matchedLocators.length).toBeGreaterThanOrEqual(1);
    const pdfLocator = matchedLocators.find(l => sameUuid(l.documentId, versionId));
    expect(pdfLocator).toBeTruthy();
    expect(pdfLocator?.originalFilename).toBe(pdfFilename);
    expect(pdfLocator?.fileHashSha256).toBe(expectedSha256);
    expect(pdfLocator?.pageNumber).toBe(1);
    expect(String(pdfLocator?.verbatimText ?? '')).toContain(distinctiveToken);

    // Toggle traces viewer in UI and verify multi-agent timeline + extracted PDF filename render
    await aiModal.getByRole('button', { name: /سجل الوكلاء|Agent Traces/i }).click();
    await expect(aiModal.getByText(/COMPLIANCE_GAP/i).first()).toBeVisible({ timeout: 10000 });
    await expect(aiModal.getByText(new RegExp(pdfFilename)).first()).toBeVisible();

    // Verify AI never modified formal audit state or created formal AuditFindings on its own
    const persistedAuditBefore = readStateCollection('audits').find(a => sameUuid(a.id, auditId));
    expect(persistedAuditBefore?.currentStatus).toBe('EvidenceCollection');
    expect(readStateCollection('audit_findings').filter(f => sameUuid(f.auditId, auditId)).length).toBe(0);

    const storedRuns = readStateCollection('ai_analysis_runs').filter(r => sameUuid(r.auditId, auditId));
    expect(storedRuns.length).toBe(1);
    expect(storedRuns[0].advisoryOnly).toBe(true);
    expect(storedRuns[0].usedLlmInference).toBe(true);

    const storedRunEv = readStateCollection('ai_analysis_run_evidence_versions').find(
      ev => sameUuid(ev.runId, String(storedRuns[0].id)) && sameUuid(ev.evidenceVersionId, versionId)
    );
    expect(storedRunEv).toBeTruthy();
    expect(storedRunEv?.transmissionMode).toBe('Base64File');
    expect(storedRunEv?.originalFileName).toBe(pdfFilename);
    expect(storedRunEv?.sha256Hash).toBe(expectedSha256);

    const storedDraftsBefore = readStateCollection('ai_finding_drafts').filter(d => sameUuid(d.auditId, auditId));
    expect(storedDraftsBefore.length).toBe(1);
    const firstOriginalSummary = String(storedDraftsBefore[0].aiSummaryAr ?? '');
    expect(firstOriginalSummary.length).toBeGreaterThan(0);

    // Perform sequential QM Human-in-the-Loop Decisions via UI (Reject with mandatory reason guard -> EditAndAccept)
    await aiModal.getByRole('button', { name: /رفض المسودة|^Reject$/i }).nth(0).click();
    const confirmRejectBtn = aiModal.getByRole('button', { name: /تأكيد الرفض المسبب|Confirm Reject/i });
    await expect(confirmRejectBtn).toBeDisabled();
    const rejectReasonText = `مراجعة أولية غير مكتملة الشواهد التكميلية (${runTag})`;
    await aiModal.getByPlaceholder(/سبب رفض مسودة الذكاء الاصطناعي|Mandatory rejection reason/i).fill(rejectReasonText);
    await expect(confirmRejectBtn).toBeEnabled();

    const rejectDecisionRespPromise = page.waitForResponse(
      res => res.url().includes(`/api/v1/audits/${auditId}/ai-drafts/`) && res.url().includes('/decision') && res.request().method() === 'POST'
    );
    await confirmRejectBtn.click();
    expect((await rejectDecisionRespPromise).status()).toBe(200);
    await expect(aiModal.getByText(/Rejected/).first()).toBeVisible({ timeout: 10000 });

    await aiModal.getByRole('button', { name: /تعديل الصياغة والاعتماد|Edit & Accept/i }).nth(0).click();
    const editedSummaryText = `صياغة مدير الجودة المعتمدة للبند الأول (${runTag})`;
    const editReasonText = `اعتماد مع تدقيق الصياغة التنفيذية (${runTag})`;
    await aiModal.getByPlaceholder(/الصياغة المعدلة المعتمدة|Edited authoritative summary/i).fill(editedSummaryText);
    await aiModal.getByPlaceholder(/مبرر تعديل الصياغة|Mandatory rationale for editing wording/i).fill(editReasonText);

    const editDecisionRespPromise = page.waitForResponse(
      res => res.url().includes(`/api/v1/audits/${auditId}/ai-drafts/`) && res.url().includes('/decision') && res.request().method() === 'POST'
    );
    await aiModal.getByRole('button', { name: /حفظ الصياغة واعتماد المسودة|Save Edit & Accept/i }).click();
    expect((await editDecisionRespPromise).status()).toBe(200);
    await expect(aiModal.getByText(/EditedAndAccepted/).first()).toBeVisible({ timeout: 10000 });
    await expect(aiModal.getByText(editedSummaryText).first()).toBeVisible({ timeout: 10000 });

    // Close modal & reload browser page to confirm full Native JSON persistence & grounded locator provenance
    await aiModal.locator('button').first().click();
    await expect(aiModal).toBeHidden({ timeout: 10000 });

    await page.reload({ waitUntil: 'networkidle' });
    await page.getByRole('button', { name: /عمليات التدقيق|Audits/i }).first().click();
    const stdFilterAfter = page.locator('main select').nth(1);
    if ((await stdFilterAfter.locator(`option[value="${SYNTH_E2E_STANDARD_ID}"]`).count()) > 0) {
      await stdFilterAfter.selectOption(SYNTH_E2E_STANDARD_ID);
    }
    const auditRowAfter = page.locator('tbody tr', { hasText: auditId }).first();
    await expect(auditRowAfter).toBeVisible({ timeout: 15000 });
    await expect(auditRowAfter.getByText(/جمع الأدلة|Evidence Collection/i).first()).toBeVisible();

    await auditRowAfter.getByRole('button', { name: /AI استشاري|AI Review/i }).click();
    const aiModalAfter = page.locator('div.fixed', { hasText: /المساعد التحليلي متعدد الوكلاء|Multi-Agent AI Advisory/i }).first();
    await expect(aiModalAfter).toBeVisible({ timeout: 10000 });
    await expect(aiModalAfter.getByText(/EditedAndAccepted/).first()).toBeVisible({ timeout: 15000 });
    await expect(aiModalAfter.getByText(editedSummaryText).first()).toBeVisible();
    await expect(aiModalAfter.getByText(editReasonText).first()).toBeVisible();
    await expect(aiModalAfter.getByText(new RegExp(pdfFilename)).first()).toBeVisible();
    await expect(aiModalAfter.getByText(new RegExp(distinctiveToken)).first()).toBeVisible();

    // Verify original AI summary, grounded locator, evidence hash, and decision ledger persisted cleanly
    const storedDraftsAfter = readStateCollection('ai_finding_drafts').filter(d => sameUuid(d.auditId, auditId));
    expect(storedDraftsAfter.some(d => String(d.aiSummaryAr ?? '') === firstOriginalSummary)).toBe(true);
    const decisions = readStateCollection('ai_draft_review_decisions');
    const matchingDraftIds = new Set(storedDraftsAfter.map(d => String(d.id).toLowerCase()));
    expect(decisions.filter(dec => matchingDraftIds.has(String(dec.draftId ?? '').toLowerCase())).length).toBeGreaterThanOrEqual(2);

    const verAfterReload = readStateCollection('evidence_versions').find(v => sameUuid(v.id, versionId));
    expect(verAfterReload?.sha256Hash).toBe(expectedSha256);
    expect(String(verAfterReload?.storagePath ?? '')).toMatch(/\.bin$/i);

    telemetry.assertClean();
  });

  test('physical DOCX table-cell upload (.bin) -> table locator provenance & Critic APPROVED without retry loops', async ({ page }) => {
    test.setTimeout(300_000);
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [409] });
    const runTag = `${Date.now().toString().slice(-6)}D`;
    const docCode = `HC-DOCX-E2E-${runTag}`;
    const docxFilename = `hc-table-evidence-${runTag}.docx`;
    const distinctiveToken = `PHYSICAL-DOCX-TABLE-CELL-PROOF-${runTag}`;
    const docxBuffer = createMinimalDocxWithTableBuffer(
      'متطلب اختباري اصطناعي أول للتغطية بالأدلة معتمد في المركز الصحي',
      runTag
    );

    const { auditId, auditRow, versionId, expectedSha256 } = await prepareSyntheticAuditAndUploadFileViaUi(
      page,
      runTag,
      docCode,
      {
        name: docxFilename,
        mimeType: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
        buffer: docxBuffer
      }
    );

    await auditRow.getByRole('button', { name: /AI استشاري|AI Review/i }).click();
    const aiModal = page.locator('div.fixed', { hasText: /المساعد التحليلي متعدد الوكلاء|Multi-Agent AI Advisory/i }).first();
    await expect(aiModal).toBeVisible({ timeout: 10000 });
    await expect(aiModal.getByText(/State:\s*READY/i)).toBeVisible({ timeout: 20000 });
    await expect(aiModal.locator('textarea').first()).toHaveValue('');

    const aiAnalyzePromise = page.waitForResponse(
      res => res.url().includes(`/api/v1/audits/${auditId}/ai-analyze`) && res.request().method() === 'POST',
      { timeout: 240_000 }
    );
    await aiModal.getByRole('button', { name: /تشغيل التحليل الاستشاري|Run Advisory Analysis/i }).click();
    const aiAnalyzeResp = await aiAnalyzePromise;
    expect(aiAnalyzeResp.status()).toBe(200);

    const requestJson = aiAnalyzeResp.request().postDataJSON() as Record<string, unknown> | null;
    expect(String(requestJson?.supplementalEvidenceText ?? '').trim()).toBe('');

    const aiBundle = await aiAnalyzeResp.json();
    expect(aiBundle.advisoryOnly).toBe(true);
    expect(aiBundle.usedLlmInference).toBe(true);
    expect(aiBundle.executionStatus).toBe('COMPLETED_WITH_LLM');

    const warnings: string[] = Array.isArray(aiBundle.extractionWarnings) ? aiBundle.extractionWarnings : [];
    expect(warnings.some(w => w.includes('.bin'))).toBe(false);

    const evalDocx = (aiBundle.evaluatedEvidenceVersions as Array<Record<string, unknown>>).find(
      v => sameUuid(v.evidenceVersionId, versionId)
    );
    expect(evalDocx).toBeTruthy();
    expect(evalDocx?.originalFileName).toBe(docxFilename);
    expect(evalDocx?.transmissionMode).toBe('Base64File');
    expect(evalDocx?.sha256Hash).toBe(expectedSha256);

    const draft = aiBundle.drafts[0];
    expect(draft.criticVerdict).toBe('APPROVED');
    const traces: Array<Record<string, unknown>> = Array.isArray(aiBundle.agentTraces) ? aiBundle.agentTraces : [];
    expect(traces.some(t => t.criticVerdict === 'REJECTED_UNGROUNDED_CITATION')).toBe(false);

    const tableLoc = (draft.matchedLocators as Array<Record<string, unknown>>).find(l => sameUuid(l.documentId, versionId));
    expect(tableLoc).toBeTruthy();
    expect(tableLoc?.originalFilename).toBe(docxFilename);
    expect(tableLoc?.fileHashSha256).toBe(expectedSha256);
    expect(tableLoc?.tableIndex).toBe(0);
    expect(tableLoc?.rowIndex).toBe(1);
    expect(tableLoc?.cellIndex).toBe(1);
    expect(String(tableLoc?.verbatimText ?? '')).toContain(distinctiveToken);

    await expect(aiModal.getByText(new RegExp(docxFilename)).first()).toBeVisible();
    await expect(aiModal.getByText(new RegExp(distinctiveToken)).first()).toBeVisible();

    telemetry.assertClean();
  });

  test('unsupported format (.jpg) MetadataOnly warning without false extraction, AI-disabled UI resilience, and Closed audit read-only AI lock', async ({ page }) => {
    test.setTimeout(300_000);
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [409] });
    const runTag = `${Date.now().toString().slice(-6)}J`;
    const docCode = `HC-JPG-E2E-${runTag}`;
    const jpgFilename = `hc-photo-evidence-${runTag}.jpg`;
    const jpgBuffer = Buffer.from([
      0xff, 0xd8, 0xff, 0xe0, 0x00, 0x10, 0x4a, 0x46, 0x49, 0x46, 0x00, 0x01,
      0x01, 0x01, 0x00, 0x48, 0x00, 0x48, 0x00, 0x00, 0xff, 0xd9
    ]);

    const { auditId, auditRow, versionId, expectedSha256 } = await prepareSyntheticAuditAndUploadFileViaUi(
      page,
      runTag,
      docCode,
      {
        name: jpgFilename,
        mimeType: 'image/jpeg',
        buffer: jpgBuffer
      }
    );

    // 1. A4: Unsupported extraction format (.jpg) -> MetadataOnly mode, explicit warning, zero fabricated locators
    await auditRow.getByRole('button', { name: /AI استشاري|AI Review/i }).click();
    const aiModal = page.locator('div.fixed', { hasText: /المساعد التحليلي متعدد الوكلاء|Multi-Agent AI Advisory/i }).first();
    await expect(aiModal).toBeVisible({ timeout: 10000 });
    await expect(aiModal.getByText(/State:\s*READY/i)).toBeVisible({ timeout: 20000 });

    const runBtn = aiModal.getByRole('button', { name: /تشغيل التحليل الاستشاري|Run Advisory Analysis/i });
    const aiAnalyzePromise = page.waitForResponse(
      res => res.url().includes(`/api/v1/audits/${auditId}/ai-analyze`) && res.request().method() === 'POST',
      { timeout: 240_000 }
    );
    await runBtn.click();
    const aiAnalyzeResp = await aiAnalyzePromise;
    expect(aiAnalyzeResp.status()).toBe(200);

    const aiBundle = await aiAnalyzeResp.json();
    const evalJpg = (aiBundle.evaluatedEvidenceVersions as Array<Record<string, unknown>>).find(
      v => sameUuid(v.evidenceVersionId, versionId)
    );
    expect(evalJpg).toBeTruthy();
    expect(evalJpg?.originalFileName).toBe(jpgFilename);
    expect(evalJpg?.transmissionMode).toBe('MetadataOnly');
    expect(evalJpg?.sha256Hash).toBe(expectedSha256);

    const warnings: string[] = Array.isArray(aiBundle.extractionWarnings) ? aiBundle.extractionWarnings : [];
    expect(warnings.some(w => w.includes('.jpg'))).toBe(true);

    const drafts: Array<Record<string, unknown>> = Array.isArray(aiBundle.drafts) ? aiBundle.drafts : [];
    expect(drafts.length).toBeGreaterThanOrEqual(1);
    for (const d of drafts) {
      const locs = Array.isArray(d.matchedLocators) ? (d.matchedLocators as Array<Record<string, unknown>>) : [];
      expect(locs.some(l => sameUuid(l.documentId, versionId))).toBe(false);
    }

    await expect(aiModal.getByText(/تنبيهات استخراج الأدلة|Evidence Extraction Warnings/i)).toBeVisible({ timeout: 10000 });
    await expect(aiModal.getByText(/\.jpg/).first()).toBeVisible();

    const storedRuns = readStateCollection('ai_analysis_runs').filter(r => sameUuid(r.auditId, auditId));
    expect(storedRuns.length).toBe(1);
    const storedRunEv = readStateCollection('ai_analysis_run_evidence_versions').find(
      ev => sameUuid(ev.runId, String(storedRuns[0].id)) && sameUuid(ev.evidenceVersionId, versionId)
    );
    expect(storedRunEv?.transmissionMode).toBe('MetadataOnly');

    // Exercise QM Override decision control with mandatory rationale guard
    await aiModal.getByRole('button', { name: /تعديل بمبرر|Override/i }).nth(0).click();
    const saveOverrideBtn = aiModal.getByRole('button', { name: /حفظ التعديل المسبب|Save Override/i });
    await expect(saveOverrideBtn).toBeDisabled();
    const overrideReasonText = `تجاوز مسبب لعدم قابلية استخراج الصورة النصية (${runTag})`;
    await aiModal.getByPlaceholder(/مبرر مدير الجودة|Mandatory QM override rationale/i).fill(overrideReasonText);
    await expect(saveOverrideBtn).toBeEnabled();
    const overrideRespPromise = page.waitForResponse(
      res => res.url().includes(`/api/v1/audits/${auditId}/ai-drafts/`) && res.url().includes('/decision') && res.request().method() === 'POST'
    );
    await saveOverrideBtn.click();
    expect((await overrideRespPromise).status()).toBe(200);
    await expect(aiModal.getByText(/Overridden/).first()).toBeVisible({ timeout: 10000 });

    await aiModal.locator('button').first().click();
    await expect(aiModal).toBeHidden({ timeout: 10000 });

    // 2. C1: AI-disabled / unavailable state displays accurate warning without blocking normal audit workflows
    await page.route(`**/api/v1/audits/${auditId}/ai-status`, async route => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          isOnline: false,
          ollamaModelReady: false,
          operationalState: 'DISABLED',
          configuredModel: 'qwen3:4b-instruct',
          statusMessage: 'AI service is disabled in configuration.'
        })
      });
    });

    await auditRow.getByRole('button', { name: /AI استشاري|AI Review/i }).click();
    await expect(aiModal).toBeVisible({ timeout: 10000 });
    await expect(aiModal.getByText(/State:\s*DISABLED/i)).toBeVisible({ timeout: 10000 });
    await expect(aiModal.getByText(/خدمة AI غير متصلة|AI Service Offline/i)).toBeVisible();
    await expect(aiModal.getByRole('button', { name: /تشغيل التحليل الاستشاري|Run Advisory Analysis/i })).toBeDisabled();
    await aiModal.locator('button').first().click();
    await expect(aiModal).toBeHidden({ timeout: 10000 });
    await page.unroute(`**/api/v1/audits/${auditId}/ai-status`);

    // Verify core Evidence Workspace and Scope modals remain fully operational
    await auditRow.getByRole('button', { name: /^الأدلة$|^Evidence$/i }).click();
    const evWorkspace = page.locator('div.fixed', { hasText: /ساحة الأدلة|Evidence Workspace/i }).first();
    await expect(evWorkspace.getByText(docCode).first()).toBeVisible({ timeout: 10000 });
    await evWorkspace.getByRole('button', { name: /إغلاق الساحة|Close Workspace/i }).click();
    await expect(evWorkspace).toBeHidden({ timeout: 10000 });

    // 3. C2 / A5: Closed audit enforces read-only lock in AiReviewPanelModal
    let closedAudit = readStateCollection('audits').find(
      a => String(a.currentStatus) === 'Closed' && sameUuid(a.organizationalUnitId, UNIT_IDS.HEALTH_CENTER)
    );
    if (!closedAudit) {
      // Standalone run fallback: cleanly advance current synthetic audit to Closed
      const activeMap = readStateCollection('evidence_requirement_mappings').find(
        m => sameUuid(m.auditId, auditId) && sameUuid(m.evidenceVersionId, versionId)
      );
      expect(activeMap).toBeTruthy();
      const evalRes = await apiRequestAsUser(
        TEST_ACCOUNTS.QM.employeeNumber,
        TEST_ACCOUNTS.QM.password,
        'PUT',
        `/api/v1/evidence/mappings/${String(activeMap?.id)}/evaluation`,
        { sufficiencyStatus: 'Sufficient', auditorComments: 'Sufficient for standalone E2E closure' }
      );
      expect(evalRes.status).toBe(200);
      for (const body of [
        { toStatus: 'Assessment', reason: 'Standalone AI closure lock check', idempotencyKey: `AI-T03-${runTag}` },
        { toStatus: 'QualityReview', reason: 'Standalone AI closure lock check', idempotencyKey: `AI-T04-${runTag}` }
      ]) {
        const tr = await apiRequestAsUser(TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password, 'POST', `/api/v1/audits/${auditId}/transitions`, body);
        expect(tr.status).toBe(200);
      }
      const gateRes = await apiRequestAsUser(
        TEST_ACCOUNTS.QM.employeeNumber,
        TEST_ACCOUNTS.QM.password,
        'PUT',
        `/api/v1/audits/${auditId}/checklist/authorization`,
        {
          authorizationStatus: 'AuthorizedByReference',
          programmeReferenceCode: `ZU-PRG-AI09-${runTag}`,
          cycleLabel: '2026/2027',
          applicableUnitCode: 'HEALTH_CENTER',
          issuingAuthority: 'Deanship of Academic Development & Quality Assurance',
          documentTitle: `Annual Audit Programme Charter AI09-${runTag}`,
          issueDate: '2026-10-01',
          sourceDocumentId: `DEC-AI09-${runTag}`,
          attestationStatement: `Quality Manager attests supporting decree DEC-AI09-${runTag} for cycle 2026/2027 and HEALTH_CENTER.`,
          qmAttestationConfirmed: true
        }
      );
      expect(gateRes.status).toBe(200);
      for (const body of [
        { toStatus: 'ReadyForClosure', reason: 'Standalone AI closure lock check', idempotencyKey: `AI-T07-${runTag}` },
        {
          toStatus: 'Closed',
          reason: 'Standalone AI closure lock check',
          closureSummary: 'Closed for AI modal read-only lock verification',
          finalComplianceRating: 'Compliant',
          idempotencyKey: `AI-T10-${runTag}`
        }
      ]) {
        const tr = await apiRequestAsUser(TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password, 'POST', `/api/v1/audits/${auditId}/transitions`, body);
        expect(tr.status).toBe(200);
      }
      await page.reload({ waitUntil: 'networkidle' });
      await page.getByRole('button', { name: /عمليات التدقيق|Audits/i }).first().click();
      closedAudit = readStateCollection('audits').find(a => sameUuid(a.id, auditId));
    }
    expect(closedAudit).toBeTruthy();
    const closedAuditId = String(closedAudit?.id ?? '');

    await page.locator('main select').nth(0).selectOption(UNIT_IDS.HEALTH_CENTER);
    await page.locator('main select').nth(1).selectOption(String(closedAudit?.isoStandardId ?? SYNTH_E2E_STANDARD_ID));
    await page.locator('main select').nth(2).selectOption('Closed');

    const closedRow = page.locator('tbody tr', { hasText: closedAuditId }).first();
    await expect(closedRow).toBeVisible({ timeout: 15000 });
    await closedRow.getByRole('button', { name: /AI استشاري|AI Review/i }).click();

    await expect(aiModal).toBeVisible({ timeout: 10000 });
    await expect(aiModal.getByText(/عملية التدقيق مغلقة رسمياً \(Closed\)|This audit is Closed/i)).toBeVisible({ timeout: 10000 });
    await expect(aiModal.getByRole('button', { name: /تشغيل التحليل الاستشاري|Run Advisory Analysis/i })).toBeDisabled();

    telemetry.assertClean();
  });
});
