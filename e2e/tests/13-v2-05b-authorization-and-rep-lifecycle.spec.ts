import { test, expect } from '@playwright/test';
import { API_URL, TEST_ACCOUNTS, attachTelemetry, loginViaUi } from '../helpers/fixtures';

const ALL_16_COLLEGE_REPS: Array<{ emp: string; code: string }> = [
  { emp: '9908', code: 'FAC_SHARIA' },
  { emp: '9909', code: 'FAC_ARTS' },
  { emp: '9910', code: 'FAC_ECON_ADMIN' },
  { emp: '9911', code: 'FAC_EDU' },
  { emp: '9912', code: 'FAC_LAW' },
  { emp: '9913', code: 'FAC_ARTS_DESIGN' },
  { emp: '9914', code: 'FAC_MEDIA' },
  { emp: '9915', code: 'FAC_DENTISTRY' },
  { emp: '9916', code: 'FAC_PHARMACY' },
  { emp: '9917', code: 'FAC_NURSING' },
  { emp: '9918', code: 'FAC_ALLIED_MEDICAL' },
  { emp: '9919', code: 'FAC_SCIENCE' },
  { emp: '9920', code: 'FAC_IT' },
  { emp: '9921', code: 'FAC_TECH_ENG' },
  { emp: '9922', code: 'FAC_GRADUATE_STUDIES' },
  { emp: '9923', code: 'FAC_TECHNICAL_COLLEGE' }
];

test.describe('13. V2-05-B Institutional Authorization, Rep Lifecycle & All 16-College Isolation', () => {
  test('QM manages representative replacement lifecycle, preserves history, and verifies all 16 college reps are strictly isolated', async ({ page, request }) => {
    const telemetry = attachTelemetry(page);

    // 1. QM logs in and verifies university-wide command center & 16 colleges
    await loginViaUi(page, '9901', TEST_ACCOUNTS.QM.password);
    await expect(page.getByTestId('qm-command-center')).toBeVisible();
    await expect(page.getByTestId('kpi-total-colleges')).toHaveText('16');

    // 2. QM opens Representative Governance tab & inspects 23-entity assignment table + history
    await page.getByTestId('nav-governance-tab').click();
    await page.getByTestId('nav-unit-reps-tab').click();
    const repSection = page.getByTestId('unit-representatives-section');
    await expect(repSection).toBeVisible();
    await expect(page.getByTestId('unit-rep-row-FAC_ARTS')).toBeVisible();
    await expect(page.getByTestId('unit-rep-row-FAC_PHARMACY')).toBeVisible();

    await page.getByTestId('unit-rep-toggle-history-btn').click();
    await expect(page.getByTestId('unit-rep-history-list')).toBeVisible();

    // 3. Log in as FAC_ARTS rep (9909) in browser UI -> sees ONLY FAC_ARTS portal, NO QM controls, NO other colleges
    await page.locator('button[title="تسجيل الخروج"], button[title="Sign Out"]').click();
    await loginViaUi(page, '9909', TEST_ACCOUNTS.QM.password);
    await expect(page.getByTestId('qm-command-center')).toHaveCount(0);
    await expect(page.getByTestId('nav-submission-officer-tab')).toHaveCount(0);

    await page.getByTestId('hc-nav-guide-tab').click();
    await expect(page.getByText('FAC_ARTS').first()).toBeVisible();

    // Direct backend API attempts by FAC_ARTS rep (9909) to FAC_PHARMACY & QM endpoints must be 403 Forbidden
    const artsLogin = await request.post(`${API_URL}/api/v1/auth/login`, {
      data: { employeeNumber: '9909', password: TEST_ACCOUNTS.QM.password }
    });
    expect(artsLogin.ok()).toBeTruthy();
    const artsToken = (await artsLogin.json()).accessToken as string;

    const crossGuide = await request.get(`${API_URL}/api/v1/checklist/entities/FAC_PHARMACY/guide`, {
      headers: { Authorization: `Bearer ${artsToken}` }
    });
    expect(crossGuide.status()).toBe(403);

    const qmApi = await request.get(`${API_URL}/api/v1/dashboard/v2/overview`, {
      headers: { Authorization: `Bearer ${artsToken}` }
    });
    expect(qmApi.status()).toBe(403);

    const repMgmtApi = await request.get(`${API_URL}/api/v1/unit-representatives`, {
      headers: { Authorization: `Bearer ${artsToken}` }
    });
    expect(repMgmtApi.status()).toBe(403);

    // 4. Verify all 16 synthetic college reps (9908..9923) are strictly isolated to their own college
    for (const rep of ALL_16_COLLEGE_REPS) {
      const loginResp = await request.post(`${API_URL}/api/v1/auth/login`, {
        data: { employeeNumber: rep.emp, password: TEST_ACCOUNTS.QM.password }
      });
      expect(loginResp.ok()).toBeTruthy();
      const token = (await loginResp.json()).accessToken as string;

      const ownGuide = await request.get(`${API_URL}/api/v1/checklist/entities/${rep.code}/guide`, {
        headers: { Authorization: `Bearer ${token}` }
      });
      expect(ownGuide.status()).toBe(200);

      const otherCode = rep.code === 'FAC_SHARIA' ? 'FAC_ARTS' : 'FAC_SHARIA';
      const forbiddenGuide = await request.get(`${API_URL}/api/v1/checklist/entities/${otherCode}/guide`, {
        headers: { Authorization: `Bearer ${token}` }
      });
      expect(forbiddenGuide.status()).toBe(403);
    }

    // 5. QM replaces FAC_ARTS rep (9909) via UI -> 9909 immediately loses FAC_ARTS access (403)
    await page.locator('button[title="تسجيل الخروج"], button[title="Sign Out"]').click();
    await loginViaUi(page, '9901', TEST_ACCOUNTS.QM.password);
    await page.getByTestId('nav-governance-tab').click();
    await page.getByTestId('nav-unit-reps-tab').click();

    const qmLogin = await request.post(`${API_URL}/api/v1/auth/login`, {
      data: { employeeNumber: '9901', password: TEST_ACCOUNTS.QM.password }
    });
    const qmToken = (await qmLogin.json()).accessToken as string;
    const repOv = await (await request.get(`${API_URL}/api/v1/unit-representatives`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    })).json();
    const facArtsUnit = repOv.operationalUnits.find((u: { code: string }) => u.code === 'FAC_ARTS');
    const replacementUser = repOv.candidates.find((c: { employeeNumber?: string }) => c.employeeNumber === '9904');
    expect(facArtsUnit).toBeTruthy();
    expect(replacementUser).toBeTruthy();

    await page.getByTestId('unit-rep-select-unit').selectOption(facArtsUnit.unitId);
    await page.getByTestId('unit-rep-select-user').selectOption(replacementUser.id);
    await page.getByTestId('unit-rep-replace-btn').click();
    await expect(page.getByTestId('unit-rep-row-FAC_ARTS')).toContainText('9904');

    // Old rep (9909) immediately receives 403 on FAC_ARTS even with existing token
    const revokedAccess = await request.get(`${API_URL}/api/v1/checklist/entities/FAC_ARTS/guide`, {
      headers: { Authorization: `Bearer ${artsToken}` }
    });
    expect(revokedAccess.status()).toBe(403);

    // QM still has full university-wide command center access
    await page.getByTestId('nav-dashboard-tab').click();
    await expect(page.getByTestId('qm-command-center')).toBeVisible();

    telemetry.assertClean();
  });
});
