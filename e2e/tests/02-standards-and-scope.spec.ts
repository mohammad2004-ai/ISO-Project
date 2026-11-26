import { test, expect } from '@playwright/test';
import {
  TEST_ACCOUNTS,
  apiRequestAsUser,
  attachTelemetry,
  loginViaUi
} from '../helpers/fixtures';
import {
  CYCLE_ID,
  ISO_21001_STANDARD_ID,
  ISO_9001_STANDARD_ID,
  SYNTH_E2E_STANDARD_CODE,
  SYNTH_E2E_STANDARD_ID,
  UNIT_IDS,
  assertIsolatedDisposableDatabase,
  closeDbPools,
  ensureSyntheticE2eStandard,
  queryAppDb
} from '../helpers/db';

test.describe('02. Standards Catalog Honesty, Decree Validation & Scope Snapshot Ratification', () => {
  test.beforeAll(async () => {
    await assertIsolatedDisposableDatabase();
  });

  test.afterAll(async () => {
    await closeDbPools();
  });

  test('ISO 21001:2025 stays honestly empty with 0 requirements and blocks ratification', async ({ page }) => {
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [400, 409, 422] });
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    await page.getByTestId('nav-policies-tab').click();
    await page.getByTestId('policies-subtab-standards').click();
    await page.getByRole('button', { name: /ISO_21001_2025/i }).click();

    await expect(
      page.getByText(/غير مدرج في قاعدة البيانات بعد|لا يقوم النظام بتوليد أو افتراض بنود أيزو|zero requirements/i).first()
    ).toBeVisible({ timeout: 10000 });
    const ratifyBtn = page.getByRole('button', { name: /اعتماد الكتالوج|Ratify Catalog/i });
    if (await ratifyBtn.isVisible().catch(() => false)) {
      await expect(ratifyBtn).toBeDisabled({ timeout: 10000 });
    }

    // Backend gate: cannot ratify empty official ISO_21001_2025 catalog
    const apiRes = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      `/api/v1/standards/${ISO_21001_STANDARD_ID}/ratify`,
      { ratificationDecreeRef: 'DEC-EMPTY-21001-REJECT' }
    );
    expect([400, 409, 422]).toContain(apiRes.status);

    telemetry.assertClean();
  });

  test('ISO 9001:2015 rejects PENDING placeholder decree reference', async ({ page }) => {
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [400] });
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    await page.getByTestId('nav-policies-tab').click();
    await page.getByTestId('policies-subtab-standards').click();
    await page.getByRole('button', { name: /ISO_9001_2015/i }).click();

    const decreeInput = page.locator('input[placeholder*="DECREE"], input[placeholder*="DEC-"], input[placeholder*="قرار"]').first();
    await decreeInput.fill('PENDING');
    await page.getByRole('button', { name: /اعتماد الكتالوج|Ratify Catalog/i }).click();

    await expect(page.getByText(/إلزامي ويجب أن يكون حقيقياً|PENDING|placeholder|يجب أن يكون حقيقياً/i).first()).toBeVisible({ timeout: 10000 });

    const apiRes = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      `/api/v1/standards/${ISO_9001_STANDARD_ID}/ratify`,
      { ratificationDecreeRef: 'PENDING' }
    );
    expect(apiRes.status).toBe(400);

    telemetry.assertClean();
  });

  test('Synthetic test catalog (E2E_SYNTH_2026) ratifies cleanly and enforces complete scope classification before freezing SHA-256 snapshot', async ({ page }) => {
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [400, 422] });
    await ensureSyntheticE2eStandard();

    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    // 1. Ratify synthetic test standard E2E_SYNTH_2026 in UI
    await page.getByTestId('nav-policies-tab').click();
    await page.getByTestId('policies-subtab-standards').click();
    await page.getByRole('button', { name: new RegExp(SYNTH_E2E_STANDARD_CODE, 'i') }).click();

    const alreadyRatified = await page.getByText(/معتمد رسمياً|Officially Ratified/i).first().isVisible().catch(() => false);
    if (!alreadyRatified) {
      const decreeInput = page.locator('input[placeholder*="DECREE"], input[placeholder*="DEC-"], input[placeholder*="قرار"]').first();
      await decreeInput.fill('E2E-SYNTH-DECREE-2026-01');
      await page.getByRole('button', { name: /اعتماد الكتالوج|Ratify Catalog/i }).click();
      await expect(page.getByText(/تم اعتماد|معتمد رسمياً|Officially Ratified/i).first()).toBeVisible({ timeout: 10000 });
    }

    // 2. Schedule & Promote a HEALTH_CENTER audit on E2E_SYNTH_2026 via UI
    await page.getByRole('button', { name: /عمليات التدقيق|Audits/i }).first().click();
    await page.getByRole('button', { name: /جدولة تدقيق إداري جديد|جدولة تدقيق جديد|Schedule New Audit|Schedule Audit/i }).first().click();

    const scopeNote = `Scope Classification E2E Audit ${Date.now()}`;
    const schedModal = page.locator('div.fixed', { hasText: /جدولة عملية تدقيق|Schedule Audit/i }).first();
    const selects = schedModal.locator('select');
    await selects.nth(0).selectOption(CYCLE_ID);
    await selects.nth(1).selectOption(UNIT_IDS.HEALTH_CENTER);
    await selects.nth(2).selectOption(SYNTH_E2E_STANDARD_ID);
    const dateInputs = schedModal.locator('input[type="date"]');
    await dateInputs.nth(0).fill('2026-11-16');
    await dateInputs.nth(1).fill('2026-12-10');
    await schedModal.locator('textarea').first().fill(scopeNote);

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

    const createdRows = await queryAppDb<{ id: string }>(
      `SELECT id::text AS id FROM audits WHERE id = $1`,
      [auditId]
    );
    expect(createdRows.length).toBe(1);

    // Locate the newly created E2E_SYNTH_2026 row by ID and ensure Ready status
    const synthRow = page.locator('tbody tr', { hasText: auditId }).first();
    await expect(synthRow).toBeVisible({ timeout: 15000 });

    if (createdAuditJson.currentStatus === 'Draft') {
      await synthRow.getByRole('button', { name: /اعتماد الجاهزية|Promote/i }).click();
      const promoteModal = page.locator('div.fixed', { hasText: /جاهز للبدء|Promote Audit/i }).first();
      await promoteModal.getByRole('button', { name: /التالي|Next|مراجعة/i }).click().catch(() => {});
      await promoteModal.getByRole('button', { name: /تأكيد واعتماد الجاهزية|تأكيد الانتقال|Confirm Promotion/i }).click();
    }
    await expect(synthRow.getByText(/جاهز|Ready/i).first()).toBeVisible({ timeout: 15000 });

    // 3. Open Scope Modal: confirm incomplete classification blocks ratification
    await synthRow.getByRole('button', { name: /النطاق|Scope/i }).click();
    const scopeModal = page.locator('div.fixed', { hasText: /نطاق التدقيق|Audit Scope/i }).first();
    await expect(scopeModal.getByText(/SYNTH-REQ-01/)).toBeVisible({ timeout: 10000 });
    await expect(scopeModal.getByText(/SYNTH-REQ-02/)).toBeVisible();

    const ratifyScopeBtn = scopeModal.getByRole('button', { name: /اعتماد وتجميد لقطة النطاق|Ratify & Freeze/i });
    await expect(ratifyScopeBtn).toBeDisabled();

    // Also confirm direct API call rejects incomplete scope snapshot ratification
    const incompleteScopeApiRes = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      `/api/v1/audits/${auditId}/scope/ratify`,
      { ratificationNotes: 'Premature snapshot attempt' }
    );
    expect([400, 422]).toContain(incompleteScopeApiRes.status);

    // 4. Classify SYNTH-REQ-01 as Applicable and SYNTH-REQ-02 as NotApplicable + justification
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

    // 5. Ratify & Freeze immutable SHA-256 scope snapshot
    await ratifyScopeBtn.click();
    await expect(scopeModal.getByText(/Scope SHA-256:/i)).toBeVisible({ timeout: 15000 });
    await expect(scopeModal.getByText(/النطاق معتمد ومجمّد|Scope Ratified & Frozen/i)).toBeVisible();

    // 6. Verify PostgreSQL audit_scope_snapshots persisted real SHA-256 & ordinal JSON
    const snapRows = await queryAppDb<{ scope_snapshot_sha256: string; snapshot_payload: string }>(
      `SELECT scope_snapshot_sha256, snapshot_payload::text AS snapshot_payload
       FROM audit_scope_snapshots
       WHERE audit_id = $1
       ORDER BY ratified_at_utc DESC LIMIT 1`,
      [auditId]
    );
    expect(snapRows.length).toBe(1);
    expect(snapRows[0].scope_snapshot_sha256).toMatch(/^[a-f0-9]{64}$/);
    expect(snapRows[0].snapshot_payload).toContain('SYNTH-REQ-01');
    expect(snapRows[0].snapshot_payload).toContain('SYNTH-REQ-02');

    telemetry.assertClean();
  });
});
