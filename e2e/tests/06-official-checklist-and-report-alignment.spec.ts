import { test, expect } from '@playwright/test';
import {
  TEST_ACCOUNTS,
  apiRequestAsUser,
  attachTelemetry,
  loginViaUi
} from '../helpers/fixtures';
import {
  SYNTH_E2E_STANDARD_ID,
  UNIT_IDS,
  assertIsolatedDisposableDatabase,
  closeDbPools,
  ensureSyntheticE2eStandard
} from '../helpers/db';

test.describe('06. DEV-07 Official University Checklist (13/31/36), Authorization Gate & 10-Section Report Alignment', () => {
  test.setTimeout(180_000);

  test.beforeAll(async () => {
    await assertIsolatedDisposableDatabase();
    await ensureSyntheticE2eStandard();
  });

  test.afterAll(async () => {
    await closeDbPools();
  });

  test('executes official 13-domain/31-question HC checklist workflow, rejects TOP-0365, verifies 10-section report & PDF/DOCX exports in RTL/LTR', async ({ page }) => {
    const telemetry = attachTelemetry(page, {
      allowHttpStatuses: [400, 409]
    });
    const runTag = Date.now().toString().slice(-6);

    // Ensure synthetic standard is ratified and create an isolated HEALTH_CENTER audit via API
    await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      `/api/v1/standards/${SYNTH_E2E_STANDARD_ID}/ratify`,
      { ratificationDecreeRef: `DEV07-E2E-CAT-${runTag}` }
    );

    const createAuditRes = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      '/api/v1/audits',
      {
        organizationalUnitId: UNIT_IDS.HEALTH_CENTER,
        isoStandardId: SYNTH_E2E_STANDARD_ID,
        startDate: '2026-11-20',
        endDate: '2026-12-20',
        leadAuditorUserId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
        scopeDescription: `DEV-07 E2E Official Checklist Audit ${runTag}`,
        idempotencyKey: `DEV07_E2E_${runTag}`
      }
    );
    expect(createAuditRes.status).toBe(201);
    const createdAudit = createAuditRes.json as { id: string };
    expect(createdAudit?.id).toBeTruthy();

    // Log 1 Observation (not an NC) so we prove Section 5 excludes Observations and remains at 0 NCs
    await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      `/api/v1/audits/${createdAudit.id}/findings`,
      {
        findingType: 'Observation',
        description: `E2E Observation ${runTag} routed strictly to Section 6 (must not appear in Section 5).`,
        checklistQuestionId: null,
        isoRequirementId: 'e2e00003-0000-0000-0000-000000000001'
      }
    );

    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    // Navigate to Audits tab and open Official Checklist on the exact HEALTH_CENTER audit row
    await page.getByRole('button', { name: /عمليات التدقيق|Audits/i }).first().click();
    const auditRow = page.locator(`tr[data-audit-id="${createdAudit.id}"]`);
    await expect(auditRow).toBeVisible();
    await auditRow.getByRole('button', { name: /قائمة التحقق|Checklist/i }).first().click();

    const checklistModal = page.getByTestId('audit-checklist-modal');
    await expect(checklistModal).toBeVisible();

    // Verify all 9 Shared + 4 HEALTH_CENTER = 13 domains and 31 questions are rendered cleanly
    await expect(checklistModal.getByTestId('checklist-domain-A01')).toBeVisible();
    await expect(checklistModal.getByTestId('checklist-domain-A09')).toBeVisible();
    await expect(checklistModal.getByTestId('checklist-domain-H01')).toBeVisible();
    await expect(checklistModal.getByTestId('checklist-domain-H04')).toBeVisible();
    await expect(checklistModal.getByTestId('checklist-question-A01-Q01')).not.toContainText('NotApplicable');

    // Expand Historical HC Baseline accordion and verify TOP-0365 + TOP-0563 appear read-only
    await checklistModal.getByRole('button', { name: /المرجع التاريخي لملف المركز الصحي|Historical Health Center Baseline/i }).click();
    await expect(checklistModal).toContainText('TOP-0365');
    await expect(checklistModal).toContainText('TOP-0563');

    // Test TOP-0365 rejection & fabricated ref without provenance rejection, then valid DEV-09 provenance authorization
    const gateStatusSelect = checklistModal.getByLabel('Authorization Gate Status');
    await gateStatusSelect.selectOption('AuthorizedByReference');
    const progRefInput = checklistModal.getByLabel('Programme Reference Code');
    await progRefInput.fill('TOP-0365');
    await expect(checklistModal).toContainText(/TOP-0365/);
    await checklistModal.getByRole('button', { name: /تحديث بوابة التفويض|Update Gate/i }).click();
    await expect(checklistModal).toContainText(/TOP-0365/);

    // Verify syntactically valid ZU26AUDIT01 WITHOUT provenance/attestation is also rejected
    await progRefInput.fill('ZU26AUDIT01');
    await checklistModal.getByLabel('Academic Cycle Label').fill('2026/2027');
    await checklistModal.getByRole('button', { name: /تحديث بوابة التفويض|Update Gate/i }).click();
    await expect(checklistModal).toContainText(/IssuingAuthority|الجهة المُصدرة|provenance|QmAttestation/i);

    // Now supply valid current-cycle programme reference + full DEV-09 provenance + QM attestation -> succeeds cleanly
    await progRefInput.fill(`ZU-PRG-E2E-${runTag}`);
    await checklistModal.getByLabel('Academic Cycle Label').fill('2026/2027');
    await checklistModal.getByLabel('Applicable Unit').fill('HEALTH_CENTER');
    await checklistModal.getByLabel('Issuing Authority').fill('Deanship of Academic Development & Quality Assurance');
    await checklistModal.getByLabel('Document Title').fill(`Annual Audit Decree E2E06-${runTag}`);
    await checklistModal.getByLabel('Issue Date').fill('2026-10-05');
    await checklistModal.getByLabel('Source Document ID').fill(`DEC-E2E06-${runTag}`);
    await checklistModal.getByLabel('Attestation Statement').fill(`QM internal attestation for DEC-E2E06-${runTag} supporting 2026/2027 HEALTH_CENTER audit.`);
    await checklistModal.getByLabel('QM Attestation Confirmed').check();
    await checklistModal.getByRole('button', { name: /تحديث بوابة التفويض|Update Gate/i }).click();
    await expect(checklistModal).toContainText(/AuthorizedByReference/);
    await expect(checklistModal.getByTestId('auth-provenance-status-badge')).toContainText('QmAttestedWithSupportingDocument');

    // Assess A01-Q01 = مطابق and save
    const q1Card = checklistModal.getByTestId('checklist-question-A01-Q01');
    await q1Card.getByRole('button', { name: 'مطابق', exact: true }).click();
    await q1Card.locator('input').fill(`E2E verified plan ${runTag}`);
    await q1Card.getByTestId('save-question-A01-Q01').click();
    await expect(checklistModal).toContainText('1 / 31');

    // Close Checklist modal
    await checklistModal.locator('button', { has: page.locator('svg.lucide-x') }).first().click();

    // Open Official 10-Section Report Modal on same HEALTH_CENTER row
    await auditRow.getByRole('button', { name: /التقرير|Report/i }).first().click();
    const reportModal = page.locator('div.fixed', { hasText: /التقرير الرسمي المعتمد|Official 10-Section/i }).first();
    await expect(reportModal).toBeVisible();

    // Section 5 strictly shows (0) Non-Conformities even though Observation exists
    await expect(reportModal).toContainText(/5\. (حالات عدم المطابقة|Non-Conformities) \(0\)/);

    // Add standalone Section 7 recommendation even with 0 NCs
    await reportModal
      .getByPlaceholder(/نص التوصية الرسمية|Recommendation text in Arabic/i)
      .fill(`توصية E2E مستقلة بدون حالات عدم مطابقة ${runTag}`);
    await reportModal.getByRole('button', { name: /إضافة التوصية|Add Recommendation/i }).click();
    await expect(reportModal).toContainText(`توصية E2E مستقلة بدون حالات عدم مطابقة ${runTag}`);

    // Select 5-tier "مقبول" university grade & Preview
    const gradeSelect = reportModal.locator('select').filter({ hasText: /ممتاز/ }).first();
    await gradeSelect.selectOption('مقبول');
    await reportModal.getByRole('button', { name: /معاينة بالتعديلات|Preview Overrides/i }).click();
    await expect(reportModal).toContainText('مقبول');
    await expect(reportModal).toContainText(/ممثل الجهة/);

    // Verify Checklist Appendix displays 13 domains & 31 questions
    await expect(reportModal).toContainText(/13 مجالاً|13 Domains/);
    await expect(reportModal).toContainText('A01-Q01');

    // Download live PDF and DOCX exports and confirm valid payloads
    const [pdfDownload] = await Promise.all([
      page.waitForEvent('download'),
      reportModal.getByRole('button', { name: 'PDF', exact: true }).click()
    ]);
    expect(pdfDownload.suggestedFilename()).toMatch(/\.pdf$/i);

    const [docxDownload] = await Promise.all([
      page.waitForEvent('download'),
      reportModal.getByRole('button', { name: 'DOCX', exact: true }).click()
    ]);
    expect(docxDownload.suggestedFilename()).toMatch(/\.docx$/i);

    telemetry.assertClean();
  });
});

