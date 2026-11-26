import { test, expect } from '@playwright/test';
import { API_URL, TEST_ACCOUNTS, attachTelemetry, loginViaUi } from '../helpers/fixtures';

test.describe('16. TASK V2-09.1 — Entity-Aware Representative Submissions & Actor Attribution', () => {
  test('V2 FAC_IT, LIBRARY, and PROCUREMENT reps see entity-aware submission portals (never HEALTH_CENTER), save/submit with ROLE_UNIT_REPRESENTATIVE attribution, handle API error/retry, and fail cross-entity APIs', async ({ page, request }) => {
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [500] });

    // Setup: QM creates a submission request for FAC_IT
    const qmLogin = await request.post(`${API_URL}/api/v1/auth/login`, {
      data: { employeeNumber: '9901', password: TEST_ACCOUNTS.QM.password }
    });
    expect(qmLogin.ok()).toBeTruthy();
    const qmToken = (await qmLogin.json()).accessToken as string;

    const overview = await (await request.get(`${API_URL}/api/v1/dashboard/v2/overview`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    })).json();
    const itUnitId = overview.entities.find((e: { code: string; unitId: string }) => e.code === 'FAC_IT').unitId;

    const standards = await (await request.get(`${API_URL}/api/v1/standards`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    })).json();
    const stdId = standards[0].id;

    const tag = Date.now().toString().slice(-6);
    const itAudit = await (await request.post(`${API_URL}/api/v1/audits`, {
      headers: { Authorization: `Bearer ${qmToken}` },
      data: {
        organizationalUnitId: itUnitId,
        isoStandardId: stdId,
        startDate: new Date(Date.now() + 86400000).toISOString(),
        endDate: new Date(Date.now() + 864000000).toISOString(),
        idempotencyKey: `E2E_V2091_IT_${tag}`
      }
    })).json();

    const subReqTitle = `FAC_IT V2-09.1 Package ${tag}`;
    const subCreateResp = await request.post(`${API_URL}/api/v1/submissions`, {
      headers: { Authorization: `Bearer ${qmToken}` },
      data: {
        auditId: itAudit.id,
        title: subReqTitle,
        description: 'Entity-aware submission & actor attribution verification'
      }
    });
    expect(subCreateResp.ok()).toBeTruthy();
    const createdSub = await subCreateResp.json();
    const requestId = createdSub.request.id as string;

    // 1. FAC_IT representative (9920) logs in -> sees FAC_IT workspace & FAC_IT submission portal (no HEALTH_CENTER)
    await loginViaUi(page, '9920', TEST_ACCOUNTS.QM.password);
    await expect(page.getByTestId('dedicated-workspace-FAC_IT')).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('unit-submissions-workspace-FAC_IT')).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('unit-submissions-code-badge')).toHaveText('FAC_IT');
    await expect(page.getByText(/Health Center Submission Officer Portal|بوابة المكلّف برفع تقارير المركز الصحي/i)).toHaveCount(0);

    await expect(page.getByText(subReqTitle)).toBeVisible({ timeout: 15000 });

    // Open package, save draft, and submit
    await page.getByTestId(`hc-open-package-btn-${requestId}`).click();
    await expect(page.getByTestId('hc-executive-summary-input')).toBeVisible({ timeout: 10000 });
    await page.getByTestId('hc-executive-summary-input').fill(`FAC_IT Executive Summary ${tag}`);
    await page.getByTestId('hc-save-draft-btn').click();
    await expect(page.getByText(/تم حفظ المسودة|Draft saved/i)).toBeVisible({ timeout: 10000 });

    await page.getByTestId('hc-open-submit-confirm-btn').click();
    await page.getByTestId('hc-confirm-submit-btn').click();
    await expect(page.getByTestId('hc-submission-locked-banner')).toBeVisible({ timeout: 15000 });
    await page.locator('div.fixed button[aria-label="إغلاق"], div.fixed button[aria-label="Close"]').click();

    // Verify backend event recorded ROLE_UNIT_REPRESENTATIVE (not ROLE_HEALTH_CENTER_REP)
    const detailAfterSubmit = await (await request.get(`${API_URL}/api/v1/submissions/${requestId}`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    })).json();
    const draftEvent = detailAfterSubmit.events.find((e: { eventType: string }) => e.eventType === 'DraftSaved');
    const submitEvent = detailAfterSubmit.events.find((e: { eventType: string }) => e.eventType === 'Submitted');
    expect(draftEvent.actorRole).toBe('ROLE_UNIT_REPRESENTATIVE');
    expect(submitEvent.actorRole).toBe('ROLE_UNIT_REPRESENTATIVE');

    telemetry.assertClean();

    // Simulate backend 500 on refresh -> shows error + retry (NOT empty state), then retry recovers
    let failOnce = true;
    await page.route('**/api/v1/submissions?*', async (route) => {
      if (failOnce) {
        failOnce = false;
        await route.fulfill({
          status: 500,
          contentType: 'application/json',
          body: JSON.stringify({ message: 'Simulated backend failure' })
        });
      } else {
        await route.continue();
      }
    });
    await page.getByTestId('unit-submissions-refresh-btn').click();
    await expect(page.getByTestId('unit-submissions-error')).toBeVisible({ timeout: 10000 });
    await expect(page.getByTestId('unit-submissions-empty')).toHaveCount(0);
    await page.getByTestId('unit-submissions-retry-btn').click();
    await expect(page.getByText(subReqTitle)).toBeVisible({ timeout: 10000 });
    await page.unroute('**/api/v1/submissions?*');

    await page.locator('button[title*="تسجيل الخروج"], button[title*="Sign Out"]').click();

    // 2. LIBRARY representative (9924) -> LIBRARY portal + cross-entity PROCUREMENT 403
    await loginViaUi(page, '9924', TEST_ACCOUNTS.QM.password);
    await expect(page.getByTestId('unit-submissions-workspace-LIBRARY')).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('unit-submissions-code-badge')).toHaveText('LIBRARY');
    await expect(page.getByText(/HEALTH_CENTER/)).toHaveCount(0);

    const libLogin = await request.post(`${API_URL}/api/v1/auth/login`, {
      data: { employeeNumber: '9924', password: TEST_ACCOUNTS.QM.password }
    });
    const libToken = (await libLogin.json()).accessToken as string;
    const procUnitId = overview.entities.find((e: { code: string; unitId: string }) => e.code === 'PROCUREMENT').unitId;
    expect((await request.get(`${API_URL}/api/v1/submissions?unitId=${procUnitId}`, {
      headers: { Authorization: `Bearer ${libToken}` }
    })).status()).toBe(403);

    await page.locator('button[title*="تسجيل الخروج"], button[title*="Sign Out"]').click();

    // 3. PROCUREMENT representative (9927) -> PROCUREMENT portal + LTR + mobile responsive + cross-entity HEALTH_CENTER 403
    await loginViaUi(page, '9927', TEST_ACCOUNTS.QM.password);
    await expect(page.getByTestId('unit-submissions-workspace-PROCUREMENT')).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('unit-submissions-code-badge')).toHaveText('PROCUREMENT');

    await page.locator('button[title*="تبديل اللغة"], button[title*="Toggle Language"]').click();
    await expect(page.getByTestId('dedicated-workspace-PROCUREMENT')).toHaveAttribute('dir', 'ltr');
    await page.setViewportSize({ width: 390, height: 844 });
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 2);
    expect(overflow).toBe(true);

    const procLogin = await request.post(`${API_URL}/api/v1/auth/login`, {
      data: { employeeNumber: '9927', password: TEST_ACCOUNTS.QM.password }
    });
    const procToken = (await procLogin.json()).accessToken as string;
    const hcUnitId = overview.entities.find((e: { code: string; unitId: string }) => e.code === 'HEALTH_CENTER').unitId;
    expect((await request.get(`${API_URL}/api/v1/submissions?unitId=${hcUnitId}`, {
      headers: { Authorization: `Bearer ${procToken}` }
    })).status()).toBe(403);
  });
});
