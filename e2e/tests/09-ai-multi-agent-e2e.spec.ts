import * as fs from 'node:fs';
import * as path from 'node:path';
import { test, expect, type Locator } from '@playwright/test';
import {
  TEST_ACCOUNTS,
  apiRequestAsUser,
  attachTelemetry,
  createMinimalCleanPdfBuffer,
  loginViaUi
} from '../helpers/fixtures';
import {
  CYCLE_ID,
  SYNTH_E2E_REQ_1_ID,
  SYNTH_E2E_STANDARD_CODE,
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

test.describe('09. Live 4-Tier Multi-Agent AI Analysis, Advisory Boundary & QM Decision Persistence (E2E)', () => {
  test.setTimeout(300_000);

  test.beforeAll(async () => {
    await assertIsolatedDisposableDatabase();
    await ensureSyntheticE2eStandard();
  });

  test.afterAll(async () => {
    await closeDbPools();
  });

  test('executes live React -> .NET -> FastAPI -> LangGraph -> Ollama analysis with advisory-only & QM decision persistence', async ({ page }) => {
    test.setTimeout(300_000);
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [409] });
    const runTag = Date.now().toString().slice(-6);

    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    // Ensure synthetic standard is ratified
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
    await schedModal.locator('textarea').first().fill(`AI Multi-Agent Live E2E Audit ${runTag}`);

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

    // 2. Promote Draft -> Ready (if created in Draft), then Start Collection -> EvidenceCollection
    if (createdAuditJson.currentStatus === 'Draft') {
      await auditRow.getByRole('button', { name: /اعتماد الجاهزية|Promote/i }).click();
      const promoteModal = page.locator('div.fixed', { hasText: /جاهز للبدء|Promote Audit/i }).first();
      await promoteModal.locator('textarea').first().fill('اعتماد جاهزية التدقيق لاختبار المسار الذكي المتكامل E2E.');
      await promoteModal.getByRole('button', { name: /متابعة للمراجعة|Proceed to Review|التالي|Next/i }).click();
      await promoteModal.getByRole('button', { name: /تأكيد اعتماد الجاهزية|Confirm Promotion/i }).click();
      await expect(promoteModal).toBeHidden({ timeout: 15000 });
    }
    await expect(auditRow.getByText(/جاهز للبدء|Ready/i).first()).toBeVisible({ timeout: 15000 });

    // Classify SYNTH-REQ-01 Applicable and SYNTH-REQ-02 NotApplicable (justified exclusion per catalog definition)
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

    const ratifyScopeBtn = scopeModal.getByRole('button', { name: /اعتماد وتجميد لقطة النطاق|Ratify & Freeze/i });
    await ratifyScopeBtn.click();
    await expect(scopeModal.getByText(/النطاق معتمد ومجمّد|Scope Ratified & Frozen/i)).toBeVisible({ timeout: 15000 });
    await scopeModal.locator('button').first().click();
    await expect(scopeModal).toBeHidden({ timeout: 10000 });

    await auditRow.getByRole('button', { name: /بدء جمع الأدلة|Start Collection/i }).click();
    const startCollModal = page.locator('div.fixed', { hasText: /جمع الأدلة|Evidence Collection/i }).first();
    await startCollModal.locator('textarea').first().fill('بدء مرحلة جمع الأدلة لاختبار التحليل متعدد الوكلاء عبر الواجهة.');
    await startCollModal.getByRole('button', { name: /التالي|مراجعة الطلب|Next/i }).click();
    await startCollModal.getByRole('button', { name: /تأكيد وبدء جمع الأدلة|Confirm/i }).click();
    await expect(startCollModal).toBeHidden({ timeout: 15000 });
    await expect(auditRow.getByText(/^جمع الأدلة$|^Evidence Collection$/i).first()).toBeVisible({ timeout: 15000 });

    // 3. Upload clean PDF evidence and mark security scan Passed
    const docCode = `HC-AI-E2E-${runTag}`;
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
    await uploadModal.locator('#evidence-file-input').setInputFiles({
      name: `hc-ai-evidence-${runTag}.pdf`,
      mimeType: 'application/pdf',
      buffer: createMinimalCleanPdfBuffer(`ZU Health Center Quality Evidence Report ${runTag} Internal Audit Approved Plan`)
    });
    await uploadModal.locator('textarea').first().fill(`دليل تشغيلي نظيف لاختبار الذكاء الاصطناعي ${runTag}`);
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
    const v1Id = v1Rows[0].id;
    await simulateAuthoritativeScannerPassed(v1Id, `Clean ClamAV scan for live AI E2E (${runTag})`);

    await evWorkspace.getByRole('button', { name: /إغلاق الساحة|Close Workspace/i }).click();
    await expect(evWorkspace).toBeHidden({ timeout: 10000 });

    // 4. Open Multi-Agent AI Review Panel in UI & verify live READY status
    await auditRow.getByRole('button', { name: /AI استشاري|AI Review/i }).click();
    const aiModal = page.locator('div.fixed', { hasText: /المساعد التحليلي متعدد الوكلاء|Multi-Agent AI Advisory/i }).first();
    await expect(aiModal).toBeVisible({ timeout: 10000 });

    // Must show real live READY status (qwen3:4b-instruct via FastAPI + Ollama)
    await expect(aiModal.getByText(/State:\s*READY/i)).toBeVisible({ timeout: 20000 });
    await expect(aiModal.getByText(/مخرجات استشارية|Strictly Advisory/i).first()).toBeVisible();

    const runBtn = aiModal.getByRole('button', { name: /تشغيل التحليل الاستشاري|Run Advisory Analysis/i });
    await expect(runBtn).toBeEnabled({ timeout: 10000 });

    // Add matching Arabic supplemental evidence text so RapidFuzz retrieves it for live qwen3:4b-instruct inference
    await aiModal.locator('textarea').first().fill(
      'سجل التغطية بالأدلة المعتمد - متطلب اختباري أول للتغطية بالأدلة'
    );

    const aiAnalyzePromise = page.waitForResponse(
      res => res.url().includes(`/api/v1/audits/${auditId}/ai-analyze`) && res.request().method() === 'POST',
      { timeout: 240_000 }
    );
    await runBtn.click();
    const aiAnalyzeResp = await aiAnalyzePromise;
    expect(aiAnalyzeResp.status()).toBe(200);
    const aiBundle = await aiAnalyzeResp.json();

    expect(aiBundle.advisoryOnly).toBe(true);
    expect(aiBundle.usedLlmInference).toBe(true);
    expect(aiBundle.degradedMode).toBe(false);
    expect(aiBundle.executionStatus).toBe('COMPLETED_WITH_LLM');
    expect(Array.isArray(aiBundle.drafts)).toBe(true);
    expect(aiBundle.drafts.length).toBe(1);
    expect(Array.isArray(aiBundle.agentTraces)).toBe(true);
    expect(aiBundle.agentTraces.length).toBeGreaterThanOrEqual(5);

    // Toggle traces viewer in UI and verify multi-agent timeline renders
    await aiModal.getByRole('button', { name: /سجل الوكلاء|Agent Traces/i }).click();
    await expect(aiModal.getByText(/COMPLIANCE_GAP/i).first()).toBeVisible({ timeout: 10000 });

    // Verify AI never modified formal audit state or created formal AuditFindings on its own
    const auditsBeforeDecision = readStateCollection('audits');
    const persistedAuditBefore = auditsBeforeDecision.find(a => sameUuid(a.id, auditId));
    expect(persistedAuditBefore?.currentStatus).toBe('EvidenceCollection');
    const formalFindingsBefore = readStateCollection('audit_findings').filter(f => sameUuid(f.auditId, auditId));
    expect(formalFindingsBefore.length).toBe(0);

    const storedRuns = readStateCollection('ai_analysis_runs').filter(r => sameUuid(r.auditId, auditId));
    expect(storedRuns.length).toBe(1);
    expect(storedRuns[0].advisoryOnly).toBe(true);
    expect(storedRuns[0].usedLlmInference).toBe(true);

    const storedDraftsBefore = readStateCollection('ai_finding_drafts').filter(d => sameUuid(d.auditId, auditId));
    expect(storedDraftsBefore.length).toBe(1);
    const firstOriginalSummary = String(storedDraftsBefore[0].aiSummaryAr ?? '');
    expect(firstOriginalSummary.length).toBeGreaterThan(0);

    // 5. Perform sequential QM Human-in-the-Loop Decisions via UI (Reject with mandatory reason guard -> EditAndAccept)
    const rejectButtons = aiModal.getByRole('button', { name: /رفض المسودة|^Reject$/i });
    await rejectButtons.nth(0).click();
    const confirmRejectBtn = aiModal.getByRole('button', { name: /تأكيد الرفض المسبب|Confirm Reject/i });
    await expect(confirmRejectBtn).toBeDisabled();
    const rejectReasonText = `مراجعة أولية غير مكتملة الشواهد التكميلية (${runTag})`;
    await aiModal.getByPlaceholder(/سبب رفض مسودة الذكاء الاصطناعي|Mandatory rejection reason/i).fill(rejectReasonText);
    await expect(confirmRejectBtn).toBeEnabled();

    const rejectDecisionRespPromise = page.waitForResponse(
      res => res.url().includes(`/api/v1/audits/${auditId}/ai-drafts/`) && res.url().includes('/decision') && res.request().method() === 'POST'
    );
    await confirmRejectBtn.click();
    const rejectDecisionResp = await rejectDecisionRespPromise;
    expect(rejectDecisionResp.status()).toBe(200);
    await expect(aiModal.getByText(/Rejected/).first()).toBeVisible({ timeout: 10000 });

    const editAcceptButtons = aiModal.getByRole('button', { name: /تعديل الصياغة والاعتماد|Edit & Accept/i });
    await editAcceptButtons.nth(0).click();
    const editedSummaryText = `صياغة مدير الجودة المعتمدة للبند الأول (${runTag})`;
    const editReasonText = `اعتماد مع تدقيق الصياغة التنفيذية (${runTag})`;
    await aiModal.getByPlaceholder(/الصياغة المعدلة المعتمدة|Edited authoritative summary/i).fill(editedSummaryText);
    await aiModal.getByPlaceholder(/مبرر تعديل الصياغة|Mandatory rationale for editing wording/i).fill(editReasonText);

    const editDecisionRespPromise = page.waitForResponse(
      res => res.url().includes(`/api/v1/audits/${auditId}/ai-drafts/`) && res.url().includes('/decision') && res.request().method() === 'POST'
    );
    await aiModal.getByRole('button', { name: /حفظ الصياغة واعتماد المسودة|Save Edit & Accept/i }).click();
    const editDecisionResp = await editDecisionRespPromise;
    expect(editDecisionResp.status()).toBe(200);
    await expect(aiModal.getByText(/EditedAndAccepted/).first()).toBeVisible({ timeout: 10000 });
    await expect(aiModal.getByText(editedSummaryText).first()).toBeVisible({ timeout: 10000 });

    // Close modal & reload browser page to confirm full Native JSON persistence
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

    // Verify original AI summary remained immutable in Native JSON storage and decision ledger recorded both actions
    const storedDraftsAfter = readStateCollection('ai_finding_drafts').filter(d => sameUuid(d.auditId, auditId));
    expect(storedDraftsAfter.some(d => String(d.aiSummaryAr ?? '') === firstOriginalSummary)).toBe(true);
    const decisions = readStateCollection('ai_draft_review_decisions');
    const matchingDraftIds = new Set(storedDraftsAfter.map(d => String(d.id).toLowerCase()));
    const auditDecisions = decisions.filter(dec => matchingDraftIds.has(String(dec.draftId ?? '').toLowerCase()));
    expect(auditDecisions.length).toBeGreaterThanOrEqual(2);

    telemetry.assertClean();
  });
});
