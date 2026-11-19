import { test, expect, type Locator } from '@playwright/test';
import {
  BASE_URL,
  TEST_ACCOUNTS,
  apiRequestAsUser,
  attachTelemetry,
  loginViaUi
} from '../helpers/fixtures';
import {
  CYCLE_ID,
  UNIT_IDS,
  assertIsolatedDisposableDatabase,
  closeDbPools,
  queryAppDb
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

test.describe('01. Authentication, Role Boundaries, Quality Officer Governance & Non-Pilot Read-Only Mode', () => {
  test.beforeAll(async () => {
    await assertIsolatedDisposableDatabase();
  });

  test.afterAll(async () => {
    await closeDbPools();
  });

  test('rejects invalid credentials on login form cleanly', async ({ page }) => {
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [401] });
    await page.goto(BASE_URL);

    await page.locator('#employeeNumber').fill('99999');
    await page.locator('#password').fill('WrongPassword#2026!');
    await page.locator('button[type="submit"]').click();

    await expect(page.locator('#employeeNumber')).toBeVisible();
    await expect(page.getByText(/غير صحيح|Invalid|بيانات الدخول|401/i).first()).toBeVisible({ timeout: 10000 });
    telemetry.assertClean();
  });

  test('QM (41082) login persists across reload and logs out cleanly', async ({ page }) => {
    const telemetry = attachTelemetry(page);
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    await expect(page.getByRole('button', { name: /عمليات التدقيق|Audits/i }).first()).toBeVisible();
    await expect(page.getByText(/مدير الجودة|Quality Manager/i).first()).toBeVisible();

    await page.reload();
    await expect(page.getByRole('button', { name: /عمليات التدقيق|Audits/i }).first()).toBeVisible({ timeout: 15000 });

    await page.locator('button[title*="تسجيل الخروج"], button[title*="Sign Out"]').click();
    await expect(page.locator('#employeeNumber')).toBeVisible({ timeout: 10000 });
    telemetry.assertClean();
  });

  test('non-QM accounts (Lead Auditor 42015, QO_IT 43108) see restricted non-operational landing and receive 403 on operational APIs', async ({ page }) => {
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [403] });
    await loginViaUi(page, TEST_ACCOUNTS.LEAD_AUDITOR.employeeNumber, TEST_ACCOUNTS.LEAD_AUDITOR.password);

    // Header role badge must reflect out of V1 scope
    await expect(page.getByText(/المدقق الرئيس|Lead Auditor/i).first()).toBeVisible();

    // Out of scope non-operational landing is rendered for non-QM / non-HC Rep accounts
    await expect(page.getByTestId('non-operational-landing')).toBeVisible({ timeout: 10000 });
    await expect(page.getByRole('button', { name: /جدولة تدقيق|Schedule New Audit|Schedule Audit/i })).toHaveCount(0);
    await expect(page.getByTestId('nav-submission-officer-tab')).toHaveCount(0);

    // Direct API authorization enforcement (403 Forbidden) for Lead Auditor and QO_IT
    for (const account of [TEST_ACCOUNTS.LEAD_AUDITOR, TEST_ACCOUNTS.QO_IT]) {
      const dashboardRes = await apiRequestAsUser(account.employeeNumber, account.password, 'GET', '/api/v1/dashboard/metrics');
      expect(dashboardRes.status).toBe(403);

      const auditsRes = await apiRequestAsUser(account.employeeNumber, account.password, 'GET', '/api/v1/audits');
      expect(auditsRes.status).toBe(403);

      const createAuditRes = await apiRequestAsUser(account.employeeNumber, account.password, 'POST', '/api/v1/audits', {
        auditCycleId: CYCLE_ID,
        organizationalUnitId: UNIT_IDS.HEALTH_CENTER,
        isoStandardId: '99999999-9999-9999-9999-999999999999',
        startDate: '2026-11-20',
        endDate: '2026-12-20',
        scopeDescription: 'Unauthorized E2E attempt'
      });
      expect(createAuditRes.status).toBe(403);

      const createPolicyRes = await apiRequestAsUser(account.employeeNumber, account.password, 'POST', '/api/v1/policies', {
        unitCode: 'HEALTH_CENTER',
        policyCode: 'UNAUTH-POL-1',
        titleAr: 'غير مصرح',
        titleEn: 'Unauthorized',
        category: 'QualityPolicy',
        status: 'Active',
        version: '1.0'
      });
      expect(createPolicyRes.status).toBe(403);
    }

    telemetry.assertClean();
  });

  test('QO appointment management removed from V1 UI, historical DB records preserved, and Lead Auditor route retired', async ({ page }) => {
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [400] });
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    // 1. QO appointment administration is completely absent from V1 UI
    await expect(page.getByText('مسؤولو الجودة والتكليف')).toHaveCount(0);
    await expect(page.getByRole('button', { name: /إزالة مسؤول الجودة|استبدال وتسليم المهام|تكليف مسؤول جودة/i })).toHaveCount(0);

    // 2. Submission Officer tab is present and displays HealthCenterRepSection
    const repTab = page.getByTestId('nav-submission-officer-tab');
    await expect(repTab).toBeVisible({ timeout: 10000 });
    await repTab.click();
    await expect(page.getByTestId('hc-rep-section')).toBeVisible({ timeout: 10000 });

    // 3. Organizational Units table does NOT display "Assigned Quality Officer" column
    await page.getByRole('button', { name: /الهيكل المؤسسي|Organizational Units/i }).first().click();
    await expect(page.getByText(/مسؤول الجودة المعيّن|Assigned Quality Officer/i)).toHaveCount(0);

    // 4. Verify historical Quality Officer records remain preserved in PostgreSQL
    const historyRows = await queryAppDb<{ count: string }>(
      `SELECT COUNT(*)::text AS count FROM quality_officer_appointments`
    );
    expect(parseInt(historyRows[0].count, 10)).toBeGreaterThan(0);

    // 5. Verify Lead Auditor assignment endpoint is cleanly retired with 400 LEAD_AUDITOR_ASSIGNMENT_RETIRED
    const retiredLeadAuditorRes = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'PATCH',
      `/api/v1/audits/00000000-0000-0000-0000-000000000001/lead-auditor`,
      { leadAuditorUserId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2' }
    );
    expect(retiredLeadAuditorRes.status).toBe(400);
    const retiredJson = retiredLeadAuditorRes.json;
    expect(retiredJson.errorCode).toBe('LEAD_AUDITOR_ASSIGNMENT_RETIRED');

    telemetry.assertClean();
  });

  test('Non-pilot units (PRESIDENCY / FAC_IT) show V1 read-only restriction and block operational mutations (403)', async ({ page }) => {
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [400, 403, 422] });
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    // UI Check in Schedule Audit Modal
    await page.getByRole('button', { name: /عمليات التدقيق|Audits/i }).first().click();
    await page.getByRole('button', { name: /جدولة تدقيق إداري جديد|جدولة تدقيق جديد|Schedule New Audit|Schedule Audit/i }).first().click();

    const modal = page.locator('div.fixed', { hasText: /جدولة عملية تدقيق|Schedule Audit/i }).first();
    const unitSelect = modal.locator('select').nth(1);
    await unitSelect.selectOption(UNIT_IDS.FAC_IT);
    await expect(
      modal.getByText(/تنبيه حوكمة V1|V1 governance notice|مفعلة في الإصدار الأول لوحدة المركز الصحي|enabled exclusively for HEALTH_CENTER/i).first()
    ).toBeVisible();

    // Direct API write rejection on non-pilot units
    const nonPilotAuditRes = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      '/api/v1/audits',
      {
        auditCycleId: CYCLE_ID,
        organizationalUnitId: UNIT_IDS.PRESIDENCY,
        isoStandardId: '99999999-9999-9999-9999-999999999999',
        startDate: '2026-11-20',
        endDate: '2026-12-20',
        scopeDescription: 'Non-pilot write attempt must be blocked'
      }
    );
    expect([400, 403, 422]).toContain(nonPilotAuditRes.status);

    const nonPilotPolicyRes = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      '/api/v1/policies',
      {
        unitCode: 'FAC_IT',
        policyCode: 'NON-PILOT-POL-01',
        titleAr: 'سياسة خارج النطاق',
        titleEn: 'Out of V1 Scope',
        category: 'QualityPolicy',
        status: 'Active',
        version: '1.0'
      }
    );
    expect([400, 403, 422]).toContain(nonPilotPolicyRes.status);

    telemetry.assertClean();
  });
});
