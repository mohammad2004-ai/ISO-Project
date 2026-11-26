import * as fs from 'node:fs';
import * as path from 'node:path';
import { test, expect } from '@playwright/test';
import {
  API_URL,
  TEST_ACCOUNTS,
  apiRequestAsUser,
  attachTelemetry,
  loginViaUi
} from '../helpers/fixtures';

const ALL_16_COLLEGE_CODES = [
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

const NON_COLLEGE_ENTITIES = [
  'HEALTH_CENTER',
  'LIBRARY',
  'COMPUTER_CENTER',
  'ADMISSIONS_REGISTRATION',
  'PROCUREMENT',
  'SCIENTIFIC_RESEARCH',
  'PRESIDENCY_DIWAN'
];

const SCREENSHOT_DIR = path.resolve(__dirname, '..', 'test-results', 'v2-05-screenshots');

test.describe('11. V2-05 All 16 Official Colleges, 7 Service/Admin Entities & 30 Synthetic Officials', () => {
  test('QM inspects all 16 colleges + 7 entities, schedules FAC_DENTISTRY audit, and captures screenshots', async ({ page }) => {
    fs.mkdirSync(SCREENSHOT_DIR, { recursive: true });
    const telemetry = attachTelemetry(page);
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    await page.getByTestId('nav-directory-tab').click();
    await page.getByTestId('nav-v2-entities-tab').click();
    await expect(page.getByTestId('v2-colleges-directory')).toBeVisible({ timeout: 15000 });
    await page.getByTestId('v2-subtab-audits').click();

    // Verify and screenshot all 16 official colleges
    for (const code of ALL_16_COLLEGE_CODES) {
      const btn = page.getByTestId(`v2-college-selector-${code}`);
      await expect(btn).toBeVisible();
      await btn.click();
      await expect(page.getByTestId('v2-operational-panel')).toContainText(code);
      await page.screenshot({ path: path.join(SCREENSHOT_DIR, `college-${code}.png`), fullPage: false });
    }

    // Schedule audit for FAC_DENTISTRY directly from its independent workspace
    await page.getByTestId('v2-college-selector-FAC_DENTISTRY').click();
    await page.getByTestId('v2-schedule-audit-FAC_DENTISTRY').click();
    const schedDialog = page.locator('form').filter({ hasText: /اعتماد وجدولة التدقيق|Schedule Audit/i }).first();
    await expect(schedDialog).toBeVisible();
    await schedDialog.locator('textarea').fill('FAC_DENTISTRY V2-05 E2E audit');
    await schedDialog.locator('button[type="submit"]').click();
    await expect(
      page.getByTestId('v2-operational-panel').getByText(/Isolated audits for this unit: [1-9]|عدد عمليات التدقيق المعزولة لهذه الوحدة: [1-9]/)
    ).toBeVisible({ timeout: 15000 });

    // Switch to FAC_SHARIA and verify it remains isolated with 0 audits
    await page.getByTestId('v2-college-selector-FAC_SHARIA').click();
    await expect(
      page.getByTestId('v2-operational-panel').getByText(/Isolated audits for this unit: 0|عدد عمليات التدقيق المعزولة لهذه الوحدة: 0/)
    ).toBeVisible();

    // Verify and screenshot all 7 non-college entities
    for (const entityCode of NON_COLLEGE_ENTITIES) {
      await page.getByTestId(`v2-entity-tab-${entityCode}`).click();
      await expect(page.getByTestId('v2-operational-panel')).toBeVisible();
      await page.screenshot({ path: path.join(SCREENSHOT_DIR, `entity-${entityCode}.png`), fullPage: false });
    }

    telemetry.assertClean();
  });

  test('Synthetic College Reps (9915 FAC_DENTISTRY, 9922 FAC_GRADUATE_STUDIES, 9923 FAC_TECHNICAL_COLLEGE) operate in isolated workspaces and fail cross-college access', async ({ page, request }) => {
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [403] });

    // QM creates a FAC_DENTISTRY audit & submission request via real backend API
    const unitsRes = await apiRequestAsUser(TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password, 'GET', '/api/v1/organization/units');
    expect(unitsRes.status).toBe(200);
    const units = unitsRes.json as Array<{ id: string; code: string }>;
    const dentUnit = units.find((u) => u.code === 'FAC_DENTISTRY');
    expect(dentUnit).toBeTruthy();

    const stdsRes = await apiRequestAsUser(TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password, 'GET', '/api/v1/standards');
    const stds = stdsRes.json as Array<{ id: string; code: string }>;
    const std = stds.find((s) => s.code === 'ISO_9001') || stds[0];

    const start = new Date(Date.now() + 86400_000).toISOString().slice(0, 10);
    const end = new Date(Date.now() + 10 * 86400_000).toISOString().slice(0, 10);
    const createAuditResp = await apiRequestAsUser(TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password, 'POST', '/api/v1/audits', {
      organizationalUnitId: dentUnit!.id,
      isoStandardId: std.id,
      startDate: start,
      endDate: end,
      scopeDescription: 'FAC_DENTISTRY rep isolation E2E audit'
    });
    expect([200, 201]).toContain(createAuditResp.status);
    const audit = createAuditResp.json as { id: string };

    const createSubResp = await apiRequestAsUser(TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password, 'POST', '/api/v1/submissions', {
      auditId: audit.id,
      title: 'Dentistry Evidence Package',
      description: 'Submit dentistry academic quality records',
      idempotencyKey: `dent-sub-${Date.now()}`
    });
    expect(createSubResp.status).toBe(200);

    // 1. Login as Synthetic Dentistry Rep (9915)
    await loginViaUi(page, '9915', TEST_ACCOUNTS.QM.password);
    await expect(page.getByTestId('unit-submissions-workspace-FAC_DENTISTRY')).toBeVisible({ timeout: 15000 });
    await expect(page.getByText(/FAC_DENTISTRY/).first()).toBeVisible();
    await expect(page.getByText('Dentistry Evidence Package').first()).toBeVisible({ timeout: 15000 });

    // Open FAC_DENTISTRY Requirements Guide (real backend call to /entities/FAC_DENTISTRY/guide)
    await page.getByTestId('hc-nav-guide-tab').click();
    await expect(page.getByTestId('hc-requirements-guide')).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('hc-guide-total-domains')).not.toHaveText('0', { timeout: 15000 });
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'rep-9915-dentistry-guide.png'), fullPage: false });

    // Verify cross-college guide access (FAC_SHARIA) returns 403 Forbidden for Dentistry Rep
    const crossResp = await apiRequestAsUser('9915', TEST_ACCOUNTS.QM.password, 'GET', '/api/v1/checklist/entities/FAC_SHARIA/guide');
    expect(crossResp.status).toBe(403);

    // Logout & verify Graduate Studies Rep (9922) and Technical College Rep (9923)
    await page.getByRole('button', { name: /خروج|Logout/i }).click();
    await loginViaUi(page, '9922', TEST_ACCOUNTS.QM.password);
    await expect(page.getByText(/FAC_GRADUATE_STUDIES/).first()).toBeVisible({ timeout: 15000 });
    await page.getByTestId('hc-nav-guide-tab').click();
    await expect(page.getByTestId('hc-requirements-guide')).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('hc-guide-total-domains')).not.toHaveText('0', { timeout: 15000 });

    await page.getByRole('button', { name: /خروج|Logout/i }).click();
    await loginViaUi(page, '9923', TEST_ACCOUNTS.QM.password);
    await expect(page.getByText(/FAC_TECHNICAL_COLLEGE/).first()).toBeVisible({ timeout: 15000 });
    await page.getByTestId('hc-nav-guide-tab').click();
    await expect(page.getByTestId('hc-requirements-guide')).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('hc-guide-total-domains')).not.toHaveText('0', { timeout: 15000 });

    telemetry.assertClean();
  });
});
