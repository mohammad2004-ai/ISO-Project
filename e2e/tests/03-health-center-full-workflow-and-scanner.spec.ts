import * as fs from 'node:fs';
import * as path from 'node:path';
import { test, expect, type Locator } from '@playwright/test';
import {
  API_URL,
  TEST_ACCOUNTS,
  apiRequestAsUser,
  attachTelemetry,
  createMinimalCleanPdfBuffer,
  getSessionJwt,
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
  simulateAuthoritativeScannerPassed
} from '../helpers/db';

const WORKFLOW_STATE_PATH = path.resolve(process.cwd(), 'test-results', 'workflow-state.json');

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

test.describe('03. Complete HEALTH_CENTER Audit Lifecycle, Scanner Fail-Closed Gate, CAP Event Ledger, Policies & Official Report', () => {
  test.setTimeout(180_000);

  test.beforeAll(async () => {
    await assertIsolatedDisposableDatabase();
    await ensureSyntheticE2eStandard();
  });

  test.afterAll(async () => {
    await closeDbPools();
  });

  test('executes full HEALTH_CENTER end-to-end audit workflow from Draft -> Closed with fail-closed scanner, sequential CAP, policy links & finalized reports', async ({ page }) => {
    test.setTimeout(300_000);
    const telemetry = attachTelemetry(page, {
      allowHttpStatuses: [400, 403, 409, 422],
      // CAP projection returns 404 by API design before a finding's first CAP event is recorded (frontend maps 404 -> null/NotAssigned)
      ignore404UrlPatterns: [/\/api\/v1\/cap\/findings\/[^/]+\/projection\?/]
    });
    const runTag = Date.now().toString().slice(-6);
    const startDate = '2026-11-18';
    const endDate = '2026-12-22';

    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    // Ensure E2E_SYNTH_2026 is ratified (idempotent if spec 02 ran earlier)
    const stdCheck = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      `/api/v1/standards/${SYNTH_E2E_STANDARD_ID}/ratify`,
      { ratificationDecreeRef: `E2E-SYNTH-DECREE-${runTag}` }
    );
    expect([200, 409]).toContain(stdCheck.status);

    // 1. Schedule HEALTH_CENTER Audit on E2E_SYNTH_2026 via UI
    await page.getByRole('button', { name: /عمليات التدقيق|Audits/i }).first().click();
    // Filter the Audits table to the synthetic E2E standard to avoid rendering 680+ background rows behind modals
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
    await dateInputs.nth(0).fill(startDate);
    await dateInputs.nth(1).fill(endDate);
    await schedModal.locator('textarea').first().fill(`Full E2E Lifecycle Audit ${runTag}`);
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

    const createdAuditRows = await queryAppDb<{ id: string }>(
      `SELECT id::text AS id FROM audits WHERE id = $1 AND organizational_unit_id = $2 AND iso_standard_id = $3`,
      [auditId, UNIT_IDS.HEALTH_CENTER, SYNTH_E2E_STANDARD_ID]
    );
    expect(createdAuditRows.length).toBe(1);
    const auditRow = page.locator('tbody tr', { hasText: auditId }).first();
    await expect(auditRow).toBeVisible({ timeout: 15000 });

    // 2. Inspect Audit Details modal and promote T-01 (Draft -> Ready if created as Draft)
    await auditRow.getByRole('button', { name: /^التفاصيل$|^Details$/i }).click();
    const detailsModal = page.locator('div.fixed', { hasText: auditId }).first();
    await expect(detailsModal).toBeVisible({ timeout: 10000 });
    await detailsModal.getByRole('button', { name: /إغلاق|Close/i }).first().click();
    await expect(detailsModal).toBeHidden({ timeout: 10000 });

    if (createdAuditJson.currentStatus === 'Draft') {
      await auditRow.getByRole('button', { name: /اعتماد الجاهزية|Promote/i }).click();
      const promoteModal = page.locator('div.fixed', { hasText: /جاهز للبدء|Promote Audit/i }).first();
      await promoteModal.locator('textarea').first().fill('اعتماد جاهزية عملية التدقيق للانتقال إلى مرحلة جمع الأدلة في اختبار E2E.');
      await promoteModal.getByRole('button', { name: /متابعة للمراجعة|Proceed to Review|التالي|Next/i }).click();
      await promoteModal.getByRole('button', { name: /تأكيد اعتماد الجاهزية|Confirm Promotion/i }).click();
      await expect(promoteModal).toBeHidden({ timeout: 15000 });
    }
    await expect(auditRow.getByText(/جاهز للبدء|Ready/i).first()).toBeVisible({ timeout: 15000 });

    // 3. T-02: Ready -> EvidenceCollection
    await auditRow.getByRole('button', { name: /بدء جمع الأدلة|Start Collection/i }).click();
    const startCollModal = page.locator('div.fixed', { hasText: /جمع الأدلة|Evidence Collection/i }).first();
    await startCollModal.locator('textarea').first().fill('بدء مرحلة جمع الأدلة الميدانية لوحدة المركز الصحي وفق خطة التدقيق E2E.');
    await startCollModal.getByRole('button', { name: /التالي|مراجعة الطلب|Next/i }).click();
    await startCollModal.getByRole('button', { name: /تأكيد وبدء جمع الأدلة|Confirm/i }).click();
    await expect(auditRow.getByText(/جمع الأدلة|Evidence Collection/i).first()).toBeVisible({ timeout: 15000 });

    // Check Timeline modal
    await auditRow.getByRole('button', { name: /عرض سجل الحالة|Transitions/i }).click();
    const timelineModal = page.locator('div.fixed', { hasText: /سجل الانتقالات|Workflow Transitions/i }).first();
    await expect(timelineModal).toBeVisible({ timeout: 10000 });
    await timelineModal.getByRole('button', { name: /إغلاق|Close/i }).first().click();

    // 4. Evidence Workspace: Create Document, test invalid filename, upload clean PDF v1 -> PendingScan gate
    const docCode = `HC-E2E-DOC-${runTag}`;
    await auditRow.getByRole('button', { name: /الأدلة|Evidence/i }).click();
    const evWorkspace = page.locator('div.fixed', { hasText: /ساحة الأدلة|Evidence Workspace/i }).first();
    await expect(evWorkspace).toBeVisible({ timeout: 10000 });

    await evWorkspace.getByRole('button', { name: /تعريف وثيقة|New Document/i }).click();
    const createDocModal = page.locator('div.fixed', { hasText: /تعريف وثيقة دليل تدقيقي جديدة|Define New Evidence Document/i }).last();
    await createDocModal.locator('input').nth(0).fill(docCode);
    await createDocModal.locator('input').nth(1).fill(`بروتوكول التوثيق الطبي التجريبي ${runTag}`);
    await createDocModal.getByRole('button', { name: /حفظ الوثيقة|Save Document/i }).click();
    await expect(createDocModal).toBeHidden({ timeout: 20000 });
    await expect(evWorkspace.getByText(docCode).first()).toBeVisible({ timeout: 20000 });

    // Try double-extension malicious file client rejection first
    await evWorkspace.getByRole('button', { name: /رفع نسخة دليل|Upload Evidence/i }).click();
    const uploadModal = page.locator('div.fixed', { hasText: /رفع نسخة دليل تدقيقي جديدة|Upload Evidence Version|Upload New Evidence/i }).last();
    await selectOptionMatching(uploadModal.locator('select').nth(0), new RegExp(docCode));
    await uploadModal.locator('select').nth(1).selectOption(SYNTH_E2E_REQ_1_ID);

    await uploadModal.locator('#evidence-file-input').setInputFiles({
      name: 'malicious.pdf.exe',
      mimeType: 'application/octet-stream',
      buffer: Buffer.from('MZ-fake-executable')
    });
    await expect(uploadModal.getByText(/غير مدعوم|مرفوض|extensions|ext|PDF|DOCX/i).first()).toBeVisible({ timeout: 5000 });

    // Now upload genuine minimal PDF v1
    await uploadModal.locator('#evidence-file-input').setInputFiles({
      name: `hc-evidence-v1-${runTag}.pdf`,
      mimeType: 'application/pdf',
      buffer: createMinimalCleanPdfBuffer(`ZU Health Center E2E Evidence v1 ${runTag}`)
    });
    await uploadModal.locator('textarea').first().fill(`الإصدار الأولي للدليل التحققي ${runTag}`);
    await uploadModal.getByRole('button', { name: /رفع النسخة واعتمادها|Upload Version/i }).click();
    await expect(uploadModal).toBeHidden({ timeout: 15000 });

    await expect(evWorkspace.getByText('PendingScan').first()).toBeVisible({ timeout: 15000 });

    const v1Rows = await queryAppDb<{ id: string }>(
      `SELECT ev.id::text AS id
       FROM evidence_versions ev
       JOIN evidence_documents ed ON ed.id = ev.evidence_document_id
       WHERE ed.document_code = $1 AND ev.version_number = 1`,
      [docCode]
    );
    expect(v1Rows.length).toBe(1);
    const v1Id = v1Rows[0].id;

    // Verify Mappings tab blocks Evaluate Sufficiency while PendingScan
    await evWorkspace.getByRole('button', { name: /مصفوفة المتطلبات|Mappings/i }).click();
    const evalBtnBlocked = evWorkspace
      .locator('tbody tr', { hasText: 'SYNTH-REQ-01' })
      .getByRole('button', { name: /تقييم الكفاية|Evaluate/i });
    await expect(evalBtnBlocked).toBeDisabled();

    // Verify human QM receives 403 when attempting to spoof authoritative security scan endpoint (with valid DTO fields)
    const spoofScanRes = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      `/api/v1/evidence/versions/${v1Id}/security-scan`,
      {
        scanStatus: 'Passed',
        scannerName: 'ClamAV',
        engineVersion: '1.4.2',
        expectedFileSha256: 'a'.repeat(64),
        scanReportId: `SPOOF-${runTag}`,
        scannedAtUtc: new Date().toISOString(),
        notes: 'Spoof attempt by human QM'
      }
    );
    expect(spoofScanRes.status).toBe(403);

    // Close Evidence workspace temporarily & verify T-03 is blocked while evidence is PendingScan and scope is unclassified
    await evWorkspace.getByRole('button', { name: /إغلاق الساحة|Close Workspace/i }).click();
    await expect(evWorkspace).toBeHidden({ timeout: 10000 });

    const blockedT03 = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      `/api/v1/audits/${auditId}/transitions`,
      { toStatus: 'Assessment', reason: 'Attempt T-03 before Passed scan must fail', idempotencyKey: `T03_BLOCK_${runTag}` }
    );
    expect([400, 409, 422]).toContain(blockedT03.status);

    // 5. Simulated Authoritative Scanner (zu_iso_scanner_worker on disposable DB ONLY) marks v1 Passed
    await simulateAuthoritativeScannerPassed(v1Id, `Simulated ClamAV clean verdict for E2E v1 (${runTag})`);

    // Re-open Evidence workspace -> verify Passed, Evaluate enabled -> evaluate Sufficient!
    await auditRow.getByRole('button', { name: /الأدلة|Evidence/i }).click();
    await expect(evWorkspace).toBeVisible({ timeout: 10000 });
    await expect(evWorkspace.getByText('Passed').first()).toBeVisible({ timeout: 10000 });

    // Also upload v2 (left PendingScan!) so CAP negative test later can verify PendingScan version is rejected!
    await evWorkspace.getByRole('button', { name: /رفع نسخة دليل|Upload Evidence/i }).click();
    const uploadV2Modal = page.locator('div.fixed', { hasText: /رفع نسخة دليل تدقيقي جديدة|Upload Evidence Version|Upload New Evidence/i }).last();
    await selectOptionMatching(uploadV2Modal.locator('select').nth(0), new RegExp(docCode));
    await uploadV2Modal.locator('#evidence-file-input').setInputFiles({
      name: `hc-evidence-v2-unscanned-${runTag}.pdf`,
      mimeType: 'application/pdf',
      buffer: createMinimalCleanPdfBuffer(`ZU Health Center Unscanned v2 ${runTag}`)
    });
    await uploadV2Modal.locator('textarea').first().fill(`إصدار ثانٍ بانتظار الفحص لاختبار CAP ${runTag}`);
    await uploadV2Modal.getByRole('button', { name: /رفع النسخة واعتمادها|Upload Version/i }).click();
    await expect(uploadV2Modal).toBeHidden({ timeout: 15000 });
    await expect(evWorkspace.getByText(new RegExp(`hc-evidence-v2-unscanned-${runTag}`)).first()).toBeVisible({ timeout: 15000 });

    const v2Rows = await queryAppDb<{ id: string }>(
      `SELECT ev.id::text AS id
       FROM evidence_versions ev
       JOIN evidence_documents ed ON ed.id = ev.evidence_document_id
       WHERE ed.document_code = $1 AND ev.version_number = 2`,
      [docCode]
    );
    expect(v2Rows.length).toBe(1);
    const v2UnscannedId = v2Rows[0].id;

    // Evaluate v1 Sufficiency in Mappings tab
    await evWorkspace.getByRole('button', { name: /مصفوفة المتطلبات|Mappings/i }).click();
    const evalBtnEnabled = evWorkspace
      .locator('tbody tr', { hasText: 'SYNTH-REQ-01' })
      .getByRole('button', { name: /تقييم الكفاية|Evaluate/i });
    await expect(evalBtnEnabled).toBeEnabled({ timeout: 10000 });
    await evalBtnEnabled.click();

    const evalModal = page.locator('div.fixed', { hasText: /التقييم الفني لكفاية|Evaluate Sufficiency|Sufficiency Status/i }).last();
    await evalModal.getByText(/مستوف.? \/ كاف.?|Sufficient/i).first().click();
    await evalModal.locator('textarea').first().fill('الدليل المرفق مستوفٍ ومطابق للمتطلب التجريبي.');
    await evalModal.getByRole('button', { name: /اعتماد التقييم الفني|Submit Evaluation/i }).click();
    await expect(evalModal).toBeHidden({ timeout: 15000 });
    await expect(evWorkspace.locator('tbody tr', { hasText: 'SYNTH-REQ-01' }).getByText(/مستوف|Sufficient/i).first()).toBeVisible({ timeout: 10000 });

    // Verify Evidence PDF download returns real %PDF- bytes using browser JWT
    const jwt = await getSessionJwt(page);
    expect(jwt).toBeTruthy();
    const dlRes = await page.request.get(`${API_URL}/api/v1/evidence/versions/${v1Id}/download`, {
      headers: { Authorization: `Bearer ${jwt}` }
    });
    expect(dlRes.status()).toBe(200);
    const dlBuf = await dlRes.body();
    expect(dlBuf.subarray(0, 5).toString('ascii')).toBe('%PDF-');

    await evWorkspace.getByRole('button', { name: /إغلاق الساحة|Close Workspace/i }).click();

    // 6. T-03: EvidenceCollection -> Assessment (now succeeds with Active Passed-scanned evidence)
    await auditRow.getByRole('button', { name: /بدء التقييم|Start Assessment|التقييم الميداني|T-03/i }).click();
    const t03Modal = page.locator('div.fixed', { hasText: /T-03|التقييم الميداني|Assessment/i }).first();
    const t03Textarea = t03Modal.locator('textarea').first();
    if (await t03Textarea.isVisible().catch(() => false)) {
      await t03Textarea.fill('تم التحقق من اكتمال الفحص الأمني وصلاحية الأدلة للمرحلة الميدانية.');
    }
    await t03Modal.getByRole('button', { name: /تأكيد الانتقال|Confirm Transition/i }).click();
    await expect(auditRow.getByText(/التقييم الميداني|Assessment/i).first()).toBeVisible({ timeout: 15000 });

    // 7. Log Finding & Execute Sequential CAP Event Ledger + Negative Gates
    await auditRow.getByRole('button', { name: /الملاحظات و CAP|Findings\/CAP/i }).click();
    const capModal = page.locator('div.fixed', { hasText: /الإجراءات التصحيحية|Findings & CAP/i }).first();
    await expect(capModal).toBeVisible({ timeout: 10000 });

    await capModal.locator('select').nth(0).selectOption(SYNTH_E2E_REQ_1_ID);
    await capModal.locator('select').nth(1).selectOption('MinorNonConformance');
    await capModal.locator('input[type="date"]').first().fill('2026-12-20');
    await capModal.locator('textarea').first().fill(`ملاحظة عدم مطابقة فرعية لاختبار CAP E2E ${runTag}`);
    const createFindingRespPromise = page.waitForResponse(
      res => res.url().includes(`/api/v1/audits/${auditId}/findings`) && res.request().method() === 'POST'
    );
    await capModal.getByRole('button', { name: /تسجيل الملاحظة|Log Finding/i }).click();
    const createFindingResp = await createFindingRespPromise;
    expect([200, 201]).toContain(createFindingResp.status());
    await expect(capModal.locator('button, span, p, div').filter({ hasText: runTag }).first()).toBeVisible({ timeout: 15000 });

    const findingRows = await queryAppDb<{ id: string }>(
      `SELECT id::text AS id FROM audit_findings WHERE audit_id = $1 ORDER BY logged_at_utc DESC LIMIT 1`,
      [auditId]
    );
    expect(findingRows.length).toBe(1);
    const findingId = findingRows[0].id;

    // Negative CAP Gate A: Illegal direct skip Open -> ActionVerifiedAndClosed rejected (409)
    const illegalCapSkip = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      '/api/v1/cap/events',
      {
        findingId,
        auditId,
        eventType: 'ActionVerifiedAndClosed',
        idempotencyKey: `CAP_SKIP_${runTag}`,
        reviewNotes: 'Illegal state skip attempt'
      }
    );
    expect([400, 409, 422]).toContain(illegalCapSkip.status);

    // Execute legal sequential CAP steps 1..3 in UI
    const capForm = capModal.locator('form', { hasText: /تسجيل خطوة CAP جديدة|Submit Next CAP Event/i }).first();
    await expect(capForm).toBeVisible({ timeout: 10000 });
    const capEventSelect = capForm.locator('select').nth(0);
    await capEventSelect.selectOption('ActionAssigned');
    const assigneeSelect = capForm.locator('select').nth(1);
    if ((await assigneeSelect.locator('option', { hasText: /سمر|48920|samer/i }).count()) > 0) {
      await selectOptionMatching(assigneeSelect, /سمر|48920|samer/i);
    }
    const submitCapStep = async (expectedBadge: RegExp) => {
      await Promise.all([
        page.waitForResponse((res) => res.url().includes('/api/v1/cap/events') && res.request().method() === 'POST' && res.status() === 200),
        page.waitForResponse((res) => res.url().includes('/api/v1/cap/findings/') && res.url().includes('/events') && res.status() === 200),
        capForm.getByRole('button', { name: /اعتماد الحدث|Submit CAP Event/i }).click()
      ]);
      await expect(capModal.getByText(/جاري تحميل حالة وأحداث CAP|Loading CAP state/i)).toBeHidden({ timeout: 15000 });
      await expect(capModal.getByText(expectedBadge).first()).toBeVisible({ timeout: 15000 });
    };

    await capForm.locator('input[type="text"]').first().fill('تعيين المسؤول عن خطة الإجراء التصحيحي E2E');
    await submitCapStep(/#1 · ActionAssigned/);

    await capEventSelect.selectOption('ActionPlanSubmitted');
    await capForm.locator('textarea').first().fill('تحديث بروتوكول المتابعة وتدريب الكادر الصحي خلال 7 أيام');
    await capForm.locator('input[type="text"]').first().fill('تقديم خطة العمل التصحيحية E2E');
    await submitCapStep(/#2 · ActionPlanSubmitted/);

    await capEventSelect.selectOption('ActionPlanApproved');
    await capForm.locator('input[type="text"]').first().fill('اعتماد خطة التصحيح المقترحة من مدير الجودة');
    await submitCapStep(/#3 · ActionPlanApproved/);

    // Negative CAP Gate B: Reject PendingScan evidence v2 on VerificationEvidenceSubmitted (422)
    const unscannedCapRes = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      '/api/v1/cap/events',
      {
        findingId,
        auditId,
        eventType: 'VerificationEvidenceSubmitted',
        idempotencyKey: `CAP_UNSCANNED_${runTag}`,
        evidenceVersionId: v2UnscannedId,
        reviewNotes: 'Must reject unscanned verification evidence'
      }
    );
    expect([400, 422]).toContain(unscannedCapRes.status);

    // Step 4: VerificationEvidenceSubmitted with Passed-scanned v1 in UI
    await capEventSelect.selectOption('VerificationEvidenceSubmitted');
    const verSelect = capForm.locator('select').nth(1);
    await expect(verSelect.locator(`option[value="${v1Id}"]`)).toBeAttached({ timeout: 10000 });
    await verSelect.selectOption(v1Id);
    await capForm.locator('input[type="text"]').first().fill('إرفاق دليل التحقق المفحوص أمنياً لإغلاق الملاحظة');
    await submitCapStep(/#4 · VerificationEvidenceSubmitted/);

    // Step 5: ActionVerifiedAndClosed in UI -> Closed (#5) + Rebuild Projection verification
    await capEventSelect.selectOption('ActionVerifiedAndClosed');
    await capForm.locator('input[type="text"]').first().fill('التحقق النهائي وإغلاق الإجراء التصحيحي بنجاح');
    await submitCapStep(/#5 · ActionVerifiedAndClosed/);

    await capModal.getByRole('button', { name: /إعادة بناء المسقط|Rebuild Projection/i }).click();
    await expect(capModal.locator('strong', { hasText: /^Closed$/i }).first()).toBeVisible({ timeout: 10000 });
    await capModal.locator('button:has(svg)').first().click();
    await expect(capModal).toBeHidden({ timeout: 10000 });

    // 8. Scope Classification & Ratification on this Audit
    await auditRow.getByRole('button', { name: /النطاق|Scope/i }).click();
    const scopeModal = page.locator('div.fixed', { hasText: /نطاق التدقيق|Audit Scope/i }).first();
    await expect(scopeModal.getByText('SYNTH-REQ-01')).toBeVisible({ timeout: 10000 });
    const req1ScopeCard = scopeModal
      .locator('div.rounded-xl, div.rounded-lg, div.border')
      .filter({ hasText: 'SYNTH-REQ-01' })
      .filter({ hasNotText: 'SYNTH-REQ-02' })
      .last();
    await req1ScopeCard.getByRole('button', { name: /^ينطبق$|^Applicable$/i }).click();
    const req2ScopeCard = scopeModal
      .locator('div.rounded-xl, div.rounded-lg, div.border')
      .filter({ hasText: 'SYNTH-REQ-02' })
      .filter({ hasNotText: 'SYNTH-REQ-01' })
      .last();
    await req2ScopeCard.getByRole('button', { name: /^لا ينطبق$|^Not Applicable$/i }).click();
    await req2ScopeCard.locator('input[type="text"]').first().fill('متطلب خارج نطاق العيادات الخارجية في المركز الصحي لدورة E2E.');
    await scopeModal.getByRole('button', { name: /حفظ تصنيفات النطاق|Save Classifications/i }).click();
    await expect(scopeModal.getByText(/تم حفظ|saved/i).first()).toBeVisible({ timeout: 10000 });
    await scopeModal.getByRole('button', { name: /اعتماد وتجميد لقطة النطاق|Ratify & Freeze/i }).click();
    await expect(scopeModal.getByText(/Scope SHA-256:/i)).toBeVisible({ timeout: 15000 });
    await scopeModal.locator('button:has(svg)').first().click();
    await expect(scopeModal).toBeHidden({ timeout: 10000 });

    // 9. Policies Management Tab: Create Policy -> Add v2.0 -> Upload Clean PDF -> Link Req + Active Audit (before Closure)
    const policyCode = `ZU-HC-E2E-POL-${runTag}`;
    await page.getByRole('button', { name: /السياسات|Policies/i }).first().click();
    await page.getByRole('button', { name: /إضافة سياسة|Add Policy/i }).click();

    const polModal = page.locator('div.fixed', { hasText: /إضافة سياسة|New Policy/i }).first();
    const polInputs = polModal.locator('input');
    await polInputs.nth(0).fill(policyCode);
    await polInputs.nth(1).fill('1.0');
    await polInputs.nth(2).fill(`سياسة ضبط العدوى وسلامة المختبر ${runTag}`);
    await polInputs.nth(3).fill(`Health Center Safety Policy ${runTag}`);
    const polSelects = polModal.locator('select');
    await page.getByTestId('policy-form-unit-select').selectOption('HEALTH_CENTER');
    await polSelects.nth(1).selectOption('HealthCenterProtocol');
    await polSelects.nth(2).selectOption('Active');
    await polModal.locator('textarea').first().fill('سياسة مرجعية تجريبية لدورة تدقيق المركز الصحي الكاملة.');
    await polModal.getByRole('button', { name: /حفظ السياسة|Save Policy/i }).click();
    await expect(polModal).toBeHidden({ timeout: 15000 });

    const polRow = page.locator('tbody tr', { hasText: policyCode }).first();
    await expect(polRow).toBeVisible({ timeout: 15000 });

    await polRow.locator('button[title*="الإصدارات والمرفقات"], button[title*="Versions"]').click();
    const polDetailModal = page.locator('div.fixed', { hasText: policyCode }).first();
    await expect(polDetailModal).toBeVisible({ timeout: 10000 });

    const verForm = polDetailModal.locator('form', { hasText: /إصدار نسخة جديدة|Create New Policy Version/i });
    await verForm.locator('input[placeholder="2.0"]').fill('2.0');
    await verForm.locator('select').first().selectOption('Active');
    await verForm.locator('input').nth(1).fill(`تحديث الإصدار الثاني ${runTag}`);
    await verForm.locator('input').nth(2).fill('إدراج ضوابط التحقق من العينات');
    await verForm.getByRole('button', { name: /اعتماد إصدار جديد|Create Version/i }).click();
    await expect(polDetailModal.getByText(/v2\.0 \(#2\)/i).first()).toBeVisible({ timeout: 10000 });

    const attachForm = polDetailModal.locator('form', { hasText: /رفع وثيقة السياسة|Upload Policy Document/i });
    await selectOptionMatching(attachForm.locator('select').first(), /v2\.0/i);
    await attachForm.locator('input[type="file"]').setInputFiles({
      name: `policy-v2-${runTag}.pdf`,
      mimeType: 'application/pdf',
      buffer: createMinimalCleanPdfBuffer(`ZU Health Center Policy v2 ${runTag}`)
    });
    await attachForm.getByRole('button', { name: /رفع المرفق|Upload Attachment/i }).click();
    await expect(polDetailModal.getByText(new RegExp(`policy-v2-${runTag}\\.pdf`)).first()).toBeVisible({ timeout: 15000 });

    await polDetailModal.getByRole('button', { name: /الربط بالمعايير|Requirement & Audit Links/i }).click();
    const reqLinkForm = polDetailModal.locator('form', { has: page.locator('select[multiple]') });
    await reqLinkForm.locator('select').nth(0).selectOption(SYNTH_E2E_STANDARD_ID);
    await expect(reqLinkForm.locator(`select[multiple] option[value="${SYNTH_E2E_REQ_1_ID}"]`)).toBeAttached({ timeout: 10000 });
    await reqLinkForm.locator('select[multiple]').selectOption([SYNTH_E2E_REQ_1_ID]);
    await reqLinkForm.getByRole('button', { name: /ربط المتطلبات المحددة|Link Selected Requirements/i }).click();
    await expect(polDetailModal.getByText(/SYNTH-REQ-01/).first()).toBeVisible({ timeout: 10000 });

    const auditLinkForm = polDetailModal.locator('form', { hasText: /ربط وتثبيت النسخة|Link & Pin to Audit/i });
    await auditLinkForm.locator('select').first().selectOption(auditId);
    await auditLinkForm.getByRole('button', { name: /ربط وتثبيت النسخة|Link & Pin to Audit/i }).click();
    await expect(polDetailModal.getByText(new RegExp(auditId.slice(0, 8))).first()).toBeVisible({ timeout: 10000 });

    await polDetailModal.locator('button:has(svg)').first().click();
    await expect(polDetailModal).toBeHidden({ timeout: 10000 });

    // 10. T-04 -> T-07 -> T-10 -> Closed in UI
    await page.getByRole('button', { name: /عمليات التدقيق|Audits/i }).first().click();
    await expect(auditRow).toBeVisible({ timeout: 15000 });

    await auditRow.getByRole('button', { name: /T-04|إحالة إلى مراجعة الجودة|Submit to Quality Review/i }).click();
    const t04Modal = page.locator('div.fixed', { hasText: /T-04|مراجعة الجودة|Quality Review/i }).first();
    const t04Text = t04Modal.locator('textarea').first();
    if (await t04Text.isVisible().catch(() => false)) {
      await t04Text.fill('رفع مخرجات التقييم الميداني للمراجعة النهائية');
    }
    await t04Modal.getByRole('button', { name: /تأكيد الانتقال|Confirm Transition/i }).click();
    await expect(t04Modal).toBeHidden({ timeout: 15000 });
    await expect(auditRow.getByText(/مراجعة الجودة|Quality Review/i).first()).toBeVisible({ timeout: 15000 });

    await auditRow.getByRole('button', { name: /T-07|اعتماد الجاهزية للإغلاق|Approve Ready for Closure/i }).click();
    const t07Modal = page.locator('div.fixed', { hasText: /T-07|الجاهزية للإغلاق|Ready for Closure/i }).first();
    const t07Text = t07Modal.locator('textarea').first();
    if (await t07Text.isVisible().catch(() => false)) {
      await t07Text.fill('جميع الملاحظات مغلقة وأدلة الإغلاق مستوفاة');
    }
    await t07Modal.getByRole('button', { name: /تأكيد الانتقال|Confirm Transition/i }).click();
    await expect(t07Modal).toBeHidden({ timeout: 15000 });
    await expect(auditRow.getByText(/جاهز للإغلاق|Ready For Closure/i).first()).toBeVisible({ timeout: 15000 });

    // 10b. DEV-08 Gate Verification + Official Report Modal (while ReadyForClosure):
    // First confirm Finalize is blocked while PendingCurrentAuthorization, then record AuthorizedByReference, then Finalize & Export!
    await auditRow.getByRole('button', { name: /التقرير|Report/i }).click();

    const reportModal = page.locator('div.fixed', { hasText: /التقرير الرسمي|Official Audit Report/i }).first();
    await expect(reportModal).toBeVisible({ timeout: 15000 });
    await expect(reportModal.getByTestId('report-auth-gate-warning')).toBeVisible({ timeout: 10000 });
    await expect(reportModal.getByRole('button', { name: /اعتماد وتثبيت التقرير الرسمي|Finalize Official Report/i })).toBeDisabled();
    await reportModal.locator('div.border-b button').last().click();
    await expect(reportModal).toBeHidden({ timeout: 10000 });

    // Record valid non-historical annual programme authorization reference + full DEV-09 provenance in Official Checklist Modal
    await auditRow.getByRole('button', { name: /قائمة التحقق|Checklist/i }).first().click();
    const gateChecklistModal = page.getByTestId('audit-checklist-modal');
    await expect(gateChecklistModal).toBeVisible({ timeout: 15000 });
    await gateChecklistModal.getByLabel('Authorization Gate Status').selectOption('AuthorizedByReference');
    await gateChecklistModal.getByLabel('Programme Reference Code').fill(`ZU-PRG-E2E03-${runTag}`);
    await gateChecklistModal.getByLabel('Academic Cycle Label').fill('2026/2027');
    await gateChecklistModal.getByLabel('Applicable Unit').fill('HEALTH_CENTER');
    await gateChecklistModal.getByLabel('Issuing Authority').fill('Deanship of Academic Development & Quality Assurance');
    await gateChecklistModal.getByLabel('Document Title').fill(`Annual Audit Programme Charter E2E03-${runTag}`);
    await gateChecklistModal.getByLabel('Issue Date').fill('2026-10-01');
    await gateChecklistModal.getByLabel('Source Document ID').fill(`DEC-E2E03-${runTag}`);
    await gateChecklistModal.getByLabel('Attestation Statement').fill(`Quality Manager attests supporting decree DEC-E2E03-${runTag} for cycle 2026/2027 and HEALTH_CENTER.`);
    await gateChecklistModal.getByLabel('QM Attestation Confirmed').check();
    await gateChecklistModal.getByRole('button', { name: /تحديث بوابة التفويض|Update Gate/i }).click();
    await expect(gateChecklistModal).toContainText(/تم تحديث بوابة التفويض المعتمد|Audit authorization gate/i);
    await expect(gateChecklistModal.getByLabel('Programme Reference Code')).toHaveValue(`ZU-PRG-E2E03-${runTag}`);
    await gateChecklistModal.locator('button', { has: page.locator('svg.lucide-x') }).first().click();
    await expect(gateChecklistModal).toBeHidden({ timeout: 10000 });

    // Re-open Official Report Modal now that AuthorizedByReference is recorded -> Toggle Bilingual/AR/EN, Preview Overrides, Finalize, Verify PDF & DOCX Downloads
    await auditRow.getByRole('button', { name: /التقرير|Report/i }).click();
    await expect(reportModal).toBeVisible({ timeout: 15000 });

    const arToggle = reportModal.getByRole('button', { name: /^AR$|^عربي$/i });
    const enToggle = reportModal.getByRole('button', { name: /^EN$|^English$/i });
    const biToggle = reportModal.getByRole('button', { name: /^ثنائي$|Bilingual/i });
    if (await enToggle.isVisible().catch(() => false)) {
      await enToggle.click();
      await arToggle.click();
      await biToggle.click();
    }

    await reportModal.locator('input[placeholder*="ممثل الجهة"], input[placeholder*="representative"]').fill('د. ممثل المركز الصحي التجريبي');
    await reportModal.locator('textarea[placeholder*="العربية"], textarea[placeholder*="Summary (AR)"]').fill('المركز الصحي أتم دورة التدقيق التجريبية بنجاح كامل.');
    await reportModal.locator('textarea[placeholder*="Summary (EN)"]').fill('Health Center completed the full E2E audit cycle cleanly.');
    await reportModal.getByRole('button', { name: /معاينة بالتعديلات|Preview Overrides/i }).click();

    await reportModal.getByRole('button', { name: /اعتماد وتثبيت التقرير الرسمي|Finalize Official Report/i }).click();
    await expect(reportModal.getByText(/Finalized SHA-256:/i)).toBeVisible({ timeout: 15000 });

    const pdfDownloadPromise = page.waitForEvent('download');
    await reportModal.getByRole('button', { name: /PDF/i }).click();
    const pdfDownload = await pdfDownloadPromise;
    const pdfPath = await pdfDownload.path();
    expect(pdfPath).toBeTruthy();
    const pdfBytes = fs.readFileSync(pdfPath!);
    expect(pdfBytes.subarray(0, 5).toString('ascii')).toBe('%PDF-');

    const docxDownloadPromise = page.waitForEvent('download');
    await reportModal.getByRole('button', { name: /DOCX|Word/i }).click();
    const docxDownload = await docxDownloadPromise;
    const docxPath = await docxDownload.path();
    expect(docxPath).toBeTruthy();
    const docxBytes = fs.readFileSync(docxPath!);
    expect(docxBytes.subarray(0, 2).toString('ascii')).toBe('PK');

    await reportModal.locator('div.border-b button').last().click();
    await expect(reportModal).toBeHidden({ timeout: 10000 });

    // 11. T-10 -> Closed in UI + Verify Post-Closure Report & Policy Link Immutability
    await auditRow.getByRole('button', { name: /T-10|إغلاق التدقيق نهائياً|Finalize & Close Audit/i }).click();
    const t10Modal = page.locator('div.fixed', { hasText: /T-10|إغلاق التدقيق|Close Audit/i }).first();
    await t10Modal.locator('select').first().selectOption('Compliant');
    const t10Textareas = t10Modal.locator('textarea');
    await t10Textareas.nth(0).fill('المركز الصحي استوفى متطلبات خطة التصحيح وأُغلق التدقيق باعتماد مدير الجودة.');
    if ((await t10Textareas.count()) > 1) {
      await t10Textareas.nth(1).fill('إغلاق رسمي بعد إغلاق CAP والتحقق الكامل من الأدلة.');
    }
    await t10Modal.getByRole('button', { name: /تأكيد الانتقال|Confirm Transition/i }).click();
    await expect(t10Modal).toBeHidden({ timeout: 15000 });
    await expect(auditRow.getByText(/مغلق ومعتمد|Closed/i).first()).toBeVisible({ timeout: 15000 });

    await auditRow.getByRole('button', { name: /التقرير|Report/i }).click();
    await expect(reportModal).toBeVisible({ timeout: 15000 });
    await expect(reportModal.getByText(/Finalized SHA-256:/i)).toBeVisible({ timeout: 10000 });
    await expect(reportModal.getByRole('button', { name: /اعتماد وتثبيت التقرير الرسمي|Finalize Official Report/i })).toHaveCount(0);
    await reportModal.locator('div.border-b button').last().click();
    await expect(reportModal).toBeHidden({ timeout: 10000 });

    fs.mkdirSync(path.dirname(WORKFLOW_STATE_PATH), { recursive: true });
    fs.writeFileSync(
      WORKFLOW_STATE_PATH,
      JSON.stringify(
        {
          auditId,
          standardCode: SYNTH_E2E_STANDARD_CODE,
          policyCode,
          docCode,
          evidenceVersion1Id: v1Id,
          findingId,
          recordedAtUtc: new Date().toISOString()
        },
        null,
        2
      ),
      'utf-8'
    );

    telemetry.assertClean();
  });
});
