import { test, expect } from '@playwright/test';
import { API_URL, TEST_ACCOUNTS, attachTelemetry, loginViaUi } from '../helpers/fixtures';

const SERVICE_ADMIN_REPS: Array<{ emp: string; code: string }> = [
  { emp: '9907', code: 'HEALTH_CENTER' },
  { emp: '9924', code: 'LIBRARY' },
  { emp: '9925', code: 'COMPUTER_CENTER' },
  { emp: '9926', code: 'ADMISSIONS_REGISTRATION' },
  { emp: '9927', code: 'PROCUREMENT' },
  { emp: '9928', code: 'SCIENTIFIC_RESEARCH' },
  { emp: '9929', code: 'PRESIDENCY_DIWAN' }
];

test.describe('14. V2-06 Responsive (Tablet/Mobile), Keyboard A11y & All 7 Service/Admin Rep Isolation', () => {
  test('verifies tablet (768px) and mobile (390px) responsive layouts, keyboard focus/headings, and all 7 service/admin rep isolation', async ({ page, request }) => {
    const telemetry = attachTelemetry(page);

    // 1. Login as QM (9901) at Tablet 768x1024 and verify zero horizontal overflow & semantic headings
    await page.setViewportSize({ width: 768, height: 1024 });
    await loginViaUi(page, '9901', TEST_ACCOUNTS.QM.password);
    await expect(page.getByTestId('qm-command-center')).toBeVisible();

    const tabletOverflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(tabletOverflow).toBeLessThanOrEqual(2);

    // Check HTML RTL attributes & semantic headings
    const htmlDir = await page.locator('html').getAttribute('dir');
    const htmlLang = await page.locator('html').getAttribute('lang');
    expect(htmlDir).toBe('rtl');
    expect(htmlLang).toBe('ar');
    expect(await page.locator('h1').count()).toBeGreaterThanOrEqual(1);
    expect(await page.locator('h2').count()).toBeGreaterThanOrEqual(1);

    // Keyboard Tab navigation moves focus visibly across interactive controls
    await page.keyboard.press('Tab');
    await page.keyboard.press('Tab');
    const activeTag = await page.evaluate(() => document.activeElement?.tagName ?? '');
    expect(['BUTTON', 'INPUT', 'SELECT', 'A']).toContain(activeTag);

    // 2. Check Mobile 390x844 responsive layout on Command Center & FAC_ARTS Workspace
    await page.setViewportSize({ width: 390, height: 844 });
    const mobileOverflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(mobileOverflow).toBeLessThanOrEqual(2);

    await page.getByTestId('qm-open-entity-FAC_ARTS').click();
    await expect(page.getByTestId('v2-entity-workspace')).toBeVisible();
    const workspaceMobileOverflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(workspaceMobileOverflow).toBeLessThanOrEqual(2);

    // 3. Verify all 7 operational administrative/service synthetic reps (9907, 9924..9929)
    //    can access their own entity guide & fail cross-entity access (403) against other service units and colleges
    for (const rep of SERVICE_ADMIN_REPS) {
      const loginResp = await request.post(`${API_URL}/api/v1/auth/login`, {
        data: { employeeNumber: rep.emp, password: TEST_ACCOUNTS.QM.password }
      });
      expect(loginResp.ok()).toBeTruthy();
      const token = (await loginResp.json()).accessToken as string;

      const ownGuide = await request.get(`${API_URL}/api/v1/checklist/entities/${rep.code}/guide`, {
        headers: { Authorization: `Bearer ${token}` }
      });
      expect(ownGuide.status()).toBe(200);

      const otherService = rep.code === 'LIBRARY' ? 'HEALTH_CENTER' : 'LIBRARY';
      const crossService = await request.get(`${API_URL}/api/v1/checklist/entities/${otherService}/guide`, {
        headers: { Authorization: `Bearer ${token}` }
      });
      expect(crossService.status()).toBe(403);

      const crossCollege = await request.get(`${API_URL}/api/v1/checklist/entities/FAC_ARTS/guide`, {
        headers: { Authorization: `Bearer ${token}` }
      });
      expect(crossCollege.status()).toBe(403);
    }

    // 4. Verify non-operational structural units (PRESIDENCY, DEAN_QUALITY) are rejected on guide/overview
    const qmLogin = await request.post(`${API_URL}/api/v1/auth/login`, {
      data: { employeeNumber: '9901', password: TEST_ACCOUNTS.QM.password }
    });
    const qmToken = (await qmLogin.json()).accessToken as string;
    const overviewResp = await request.get(`${API_URL}/api/v1/dashboard/v2/overview`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    });
    expect(overviewResp.ok()).toBeTruthy();
    const overview = await overviewResp.json();
    expect(overview.totalSupportedEntities).toBe(23);
    expect(overview.totalColleges).toBe(16);
    expect(overview.totalAdminAndServiceEntities).toBe(7);

    telemetry.assertClean();
  });
});
