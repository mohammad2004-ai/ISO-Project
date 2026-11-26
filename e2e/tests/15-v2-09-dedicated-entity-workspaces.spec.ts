import { test, expect } from '@playwright/test';
import { API_URL, TEST_ACCOUNTS, attachTelemetry, loginViaUi } from '../helpers/fixtures';

const ALL_16_COLLEGES = [
  'FAC_SHARIA',
  'FAC_ARTS',
  'FAC_ECON_ADMIN',
  'FAC_EDU',
  'FAC_LAW',
  'FAC_ARTS_DESIGN',
  'FAC_MEDIA',
  'FAC_DENTISTRY',
  'FAC_PHARMACY',
  'FAC_NURSING',
  'FAC_ALLIED_MEDICAL',
  'FAC_SCIENCE',
  'FAC_IT',
  'FAC_TECH_ENG',
  'FAC_GRADUATE_STUDIES',
  'FAC_TECHNICAL_COLLEGE'
];

const ALL_7_ADMIN_SERVICE = [
  'HEALTH_CENTER',
  'LIBRARY',
  'COMPUTER_CENTER',
  'ADMISSIONS_REGISTRATION',
  'PROCUREMENT',
  'SCIENTIFIC_RESEARCH',
  'PRESIDENCY_DIWAN'
];

test.describe('15. TASK V2-09 — Dedicated 23 Entity Workspaces & End-to-End Backend Integration', () => {
  test('QM resolves all 23 dedicated entity workspaces and enforces cross-unit policy-to-audit scope', async ({ page, request }) => {
    const telemetry = attachTelemetry(page);
    await loginViaUi(page, '9901', TEST_ACCOUNTS.QM.password);

    await page.getByTestId('nav-directory-tab').click();
    await page.getByTestId('nav-v2-entities-tab').click();
    await expect(page.getByTestId('v2-colleges-directory')).toBeVisible({ timeout: 15000 });

    for (const code of ALL_16_COLLEGES) {
      await page.getByTestId(`v2-college-selector-${code}`).click();
      await expect(page.getByTestId(`dedicated-workspace-${code}`)).toBeVisible({ timeout: 10000 });
    }

    for (const code of ALL_7_ADMIN_SERVICE) {
      await page.getByTestId(`v2-entity-tab-${code}`).click();
      await expect(page.getByTestId(`dedicated-workspace-${code}`)).toBeVisible({ timeout: 10000 });
    }

    // Verify backend cross-unit policy-to-audit link rejection (403)
    const loginResp = await request.post(`${API_URL}/api/v1/auth/login`, {
      data: { employeeNumber: '9901', password: TEST_ACCOUNTS.QM.password }
    });
    expect(loginResp.ok()).toBeTruthy();
    const token = (await loginResp.json()).accessToken as string;

    const overview = await (await request.get(`${API_URL}/api/v1/dashboard/v2/overview`, {
      headers: { Authorization: `Bearer ${token}` }
    })).json();
    const itUnitId = overview.entities.find((e: { code: string; unitId: string }) => e.code === 'FAC_IT').unitId;
    const libUnitId = overview.entities.find((e: { code: string; unitId: string }) => e.code === 'LIBRARY').unitId;

    const standards = await (await request.get(`${API_URL}/api/v1/standards`, {
      headers: { Authorization: `Bearer ${token}` }
    })).json();
    const stdId = standards[0].id;

    const tag = Date.now().toString().slice(-6);
    const itPolicy = await (await request.post(`${API_URL}/api/v1/policies`, {
      headers: { Authorization: `Bearer ${token}` },
      data: {
        policyCode: `E2E-V209-${tag}`,
        titleAr: 'سياسة اختبار نطاق الربط',
        titleEn: 'Policy Link Scope E2E',
        category: 'QualityPolicy',
        unitCode: 'FAC_IT',
        version: '1.0',
        status: 'Active',
        summaryAr: 'ملخص'
      }
    })).json();

    const libAudit = await (await request.post(`${API_URL}/api/v1/audits`, {
      headers: { Authorization: `Bearer ${token}` },
      data: {
        organizationalUnitId: libUnitId,
        isoStandardId: stdId,
        startDate: new Date(Date.now() + 86400000).toISOString(),
        endDate: new Date(Date.now() + 864000000).toISOString(),
        idempotencyKey: `E2E_V209_LIB_${tag}`
      }
    })).json();

    const crossLinkResp = await request.post(`${API_URL}/api/v1/policies/${itPolicy.id}/links/audits`, {
      headers: { Authorization: `Bearer ${token}` },
      data: { auditId: libAudit.id, notes: 'Cross-unit link attempt' }
    });
    expect(crossLinkResp.status()).toBe(403);
    expect(itUnitId).toBeTruthy();

    telemetry.assertClean();
  });

  test('V2 Unit Representatives (FAC_IT 9920, LIBRARY 9924) route directly to their own dedicated workspace and fail cross-entity APIs', async ({ page, request }) => {
    const telemetry = attachTelemetry(page);

    // 1. FAC_IT representative (9920)
    await loginViaUi(page, '9920', TEST_ACCOUNTS.QM.password);
    await expect(page.getByTestId('v2-rep-nav')).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('dedicated-workspace-FAC_IT')).toBeVisible({ timeout: 15000 });
    await page.getByTestId('hc-nav-guide-tab').click();
    await expect(page.getByTestId('hc-requirements-guide')).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('hc-guide-total-domains')).not.toHaveText('0');

    // Verify RTL/LTR toggle inside dedicated workspace
    await page.locator('button[title*="تبديل اللغة"], button[title*="Toggle Language"]').click();
    await expect(page.getByTestId('dedicated-workspace-FAC_IT')).toHaveAttribute('dir', 'ltr');

    await page.locator('button[title*="تسجيل الخروج"], button[title*="Sign Out"]').click();

    // 2. LIBRARY representative (9924)
    await loginViaUi(page, '9924', TEST_ACCOUNTS.QM.password);
    await expect(page.getByTestId('v2-rep-nav')).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('dedicated-workspace-LIBRARY')).toBeVisible({ timeout: 15000 });

    const libLogin = await request.post(`${API_URL}/api/v1/auth/login`, {
      data: { employeeNumber: '9924', password: TEST_ACCOUNTS.QM.password }
    });
    const libToken = (await libLogin.json()).accessToken as string;
    const forbiddenProc = await request.get(`${API_URL}/api/v1/checklist/entities/PROCUREMENT/guide`, {
      headers: { Authorization: `Bearer ${libToken}` }
    });
    expect(forbiddenProc.status()).toBe(403);

    telemetry.assertClean();
  });
});
