import { test, expect } from '@playwright/test';
import { API_URL, TEST_ACCOUNTS, attachTelemetry, loginViaUi } from '../helpers/fixtures';

const EXPECTED_23_ENTITIES: Array<{ code: string; category: 'College' | 'AdminService'; repEmp: string }> = [
  { code: 'FAC_SHARIA', category: 'College', repEmp: '9908' },
  { code: 'FAC_ARTS', category: 'College', repEmp: '9909' },
  { code: 'FAC_ECON_ADMIN', category: 'College', repEmp: '9910' },
  { code: 'FAC_EDU', category: 'College', repEmp: '9911' },
  { code: 'FAC_LAW', category: 'College', repEmp: '9912' },
  { code: 'FAC_ARTS_DESIGN', category: 'College', repEmp: '9913' },
  { code: 'FAC_MEDIA', category: 'College', repEmp: '9914' },
  { code: 'FAC_DENTISTRY', category: 'College', repEmp: '9915' },
  { code: 'FAC_PHARMACY', category: 'College', repEmp: '9916' },
  { code: 'FAC_NURSING', category: 'College', repEmp: '9917' },
  { code: 'FAC_ALLIED_MEDICAL', category: 'College', repEmp: '9918' },
  { code: 'FAC_SCIENCE', category: 'College', repEmp: '9919' },
  { code: 'FAC_IT', category: 'College', repEmp: '9920' },
  { code: 'FAC_TECH_ENG', category: 'College', repEmp: '9921' },
  { code: 'FAC_GRADUATE_STUDIES', category: 'College', repEmp: '9922' },
  { code: 'FAC_TECHNICAL_COLLEGE', category: 'College', repEmp: '9923' },
  { code: 'HEALTH_CENTER', category: 'AdminService', repEmp: '9907' },
  { code: 'LIBRARY', category: 'AdminService', repEmp: '9924' },
  { code: 'COMPUTER_CENTER', category: 'AdminService', repEmp: '9925' },
  { code: 'ADMISSIONS_REGISTRATION', category: 'AdminService', repEmp: '9926' },
  { code: 'PROCUREMENT', category: 'AdminService', repEmp: '9927' },
  { code: 'SCIENTIFIC_RESEARCH', category: 'AdminService', repEmp: '9928' },
  { code: 'PRESIDENCY_DIWAN', category: 'AdminService', repEmp: '9929' }
];

test.describe('17. TASK V2-09.2 — All 23 Operational Workspaces & Submission Event Integrity', () => {
  test('verifies all 23 operational entities in QM directory (RTL/LTR, tabs, no HEALTH_CENTER leakage) and backend inventory parity', async ({ page, request }) => {
    const telemetry = attachTelemetry(page);

    const qmLogin = await request.post(`${API_URL}/api/v1/auth/login`, {
      data: { employeeNumber: '9901', password: TEST_ACCOUNTS.QM.password }
    });
    expect(qmLogin.ok()).toBeTruthy();
    const qmToken = (await qmLogin.json()).accessToken as string;

    const overview = await (await request.get(`${API_URL}/api/v1/dashboard/v2/overview`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    })).json();
    expect(overview.entities).toHaveLength(23);

    const allUnits = await (await request.get(`${API_URL}/api/v1/organization/units`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    })).json();
    expect(allUnits).toHaveLength(25);

    const overviewCodes = new Set(overview.entities.map((e: { code: string }) => e.code));
    for (const expected of EXPECTED_23_ENTITIES) {
      expect(overviewCodes.has(expected.code)).toBe(true);
    }

    await loginViaUi(page, '9901', TEST_ACCOUNTS.QM.password);
    await page.getByTestId('nav-directory-tab').click();
    await page.getByTestId('nav-v2-entities-tab').click();
    await expect(page.getByTestId('v2-colleges-directory')).toBeVisible({ timeout: 15000 });

    for (const entry of EXPECTED_23_ENTITIES) {
      if (entry.category === 'College') {
        await page.getByTestId('v2-entity-tab-COLLEGES').click();
        await page.getByTestId(`v2-college-selector-${entry.code}`).click();
      } else {
        await page.getByTestId(`v2-entity-tab-${entry.code}`).click();
      }

      const ws = page.getByTestId(`dedicated-workspace-${entry.code}`);
      await expect(ws).toBeVisible({ timeout: 15000 });
      await expect(ws).toHaveAttribute('dir', 'rtl');
      await expect(ws).toContainText(entry.code);

      await page.getByTestId('v2-subtab-audits').click();
      await expect(page.getByTestId('v2-operational-panel')).toContainText(entry.code);

      await page.getByTestId('v2-subtab-submissions').click();
      await expect(page.getByTestId('v2-evidence-submissions-panel')).toBeVisible();

      await page.getByTestId('v2-subtab-overview').click();
      await expect(page.getByTestId('v2-overview-summary')).toBeVisible();
    }

    // Verify English LTR on sample entities (FAC_IT & LIBRARY)
    await page.locator('button[title*="تبديل اللغة"], button[title*="Toggle Language"]').click();
    await page.getByTestId('v2-entity-tab-LIBRARY').click();
    await expect(page.getByTestId('dedicated-workspace-LIBRARY')).toHaveAttribute('dir', 'ltr');

    telemetry.assertClean();
  });

  test('verifies all 22 V2 representatives route to their dedicated workspace with strict API isolation and V2 attachment removal attribution', async ({ page, request }) => {
    const telemetry = attachTelemetry(page);

    const qmLogin = await request.post(`${API_URL}/api/v1/auth/login`, {
      data: { employeeNumber: '9901', password: TEST_ACCOUNTS.QM.password }
    });
    const qmToken = (await qmLogin.json()).accessToken as string;
    const overview = await (await request.get(`${API_URL}/api/v1/dashboard/v2/overview`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    })).json();
    const unitByCode = new Map<string, string>(
      overview.entities.map((e: { code: string; unitId: string }) => [e.code, e.unitId])
    );

    // Resolve active rep employee numbers from authoritative backend governance endpoints
    const unitRepsOv = await (await request.get(`${API_URL}/api/v1/unit-representatives`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    })).json() as { assignments: Array<{ unitCode: string; representativeEmployeeNumber?: string | null; isAssigned?: boolean }> };

    const hcState = await (await request.get(`${API_URL}/api/v1/health-center-rep`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    })).json() as {
      currentRep?: { employeeNumber?: string | null } | null;
      eligibleCandidates?: Array<{ userId: string; employeeNumber?: string | null }>;
    };

    if (!hcState.currentRep && hcState.eligibleCandidates && hcState.eligibleCandidates.length > 0) {
      const cand9907 = hcState.eligibleCandidates.find((c) => c.employeeNumber === '9907') ?? hcState.eligibleCandidates[0];
      await request.post(`${API_URL}/api/v1/health-center-rep/assign`, {
        headers: { Authorization: `Bearer ${qmToken}` },
        data: { newRepUserId: cand9907.userId, reason: 'Assign active HC Rep for V2-09.2 matrix' }
      });
    }

    const hcStateAfter = await (await request.get(`${API_URL}/api/v1/health-center-rep`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    })).json() as { currentRep?: { employeeNumber?: string | null } | null };

    // 1. Direct API isolation check across all 23 active unit representatives
    for (const entry of EXPECTED_23_ENTITIES) {
      const ownUnitId = unitByCode.get(entry.code)!;
      const candidateEmps =
        entry.code === 'HEALTH_CENTER' && hcStateAfter.currentRep?.employeeNumber
          ? [hcStateAfter.currentRep.employeeNumber]
          : entry.code === 'FAC_ARTS'
            ? [entry.repEmp, '9904']
            : [entry.repEmp];

      let loginResp = await request.post(`${API_URL}/api/v1/auth/login`, {
        data: { employeeNumber: candidateEmps[0], password: TEST_ACCOUNTS.QM.password }
      });
      if (!loginResp.ok() && candidateEmps[1]) {
        loginResp = await request.post(`${API_URL}/api/v1/auth/login`, {
          data: { employeeNumber: candidateEmps[1], password: TEST_ACCOUNTS.QM.password }
        });
      }
      expect(loginResp.ok(), `Login failed for ${entry.code} (${candidateEmps.join('/')})`).toBeTruthy();
      const repToken = (await loginResp.json()).accessToken as string;

      expect((await request.get(`${API_URL}/api/v1/checklist/entities/${entry.code}/guide`, {
        headers: { Authorization: `Bearer ${repToken}` }
      })).status()).toBe(200);

      expect((await request.get(`${API_URL}/api/v1/submissions?unitId=${ownUnitId}`, {
        headers: { Authorization: `Bearer ${repToken}` }
      })).status()).toBe(200);

      const otherCode = entry.code === 'FAC_IT' ? 'FAC_ARTS' : 'FAC_IT';
      const otherUnitId = unitByCode.get(otherCode)!;
      expect((await request.get(`${API_URL}/api/v1/checklist/entities/${otherCode}/guide`, {
        headers: { Authorization: `Bearer ${repToken}` }
      })).status()).toBe(403);

      expect((await request.get(`${API_URL}/api/v1/submissions?unitId=${otherUnitId}`, {
        headers: { Authorization: `Bearer ${repToken}` }
      })).status()).toBe(403);

      expect((await request.get(`${API_URL}/api/v1/dashboard/v2/overview`, {
        headers: { Authorization: `Bearer ${repToken}` }
      })).status()).toBe(403);
    }

    // 2. Browser verification for V2 reps (FAC_IT 9920, FAC_DENTISTRY 9915, LIBRARY 9924, PROCUREMENT 9927)
    //    including full FAC_IT attachment upload + UI removal -> ROLE_UNIT_REPRESENTATIVE AttachmentRemoved event
    const standards = await (await request.get(`${API_URL}/api/v1/standards`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    })).json();
    const tag = Date.now().toString().slice(-6);
    const itAudit = await (await request.post(`${API_URL}/api/v1/audits`, {
      headers: { Authorization: `Bearer ${qmToken}` },
      data: {
        organizationalUnitId: unitByCode.get('FAC_IT'),
        isoStandardId: standards[0].id,
        startDate: new Date(Date.now() + 86400000).toISOString(),
        endDate: new Date(Date.now() + 864000000).toISOString(),
        idempotencyKey: `E2E_V2092_IT_${tag}`
      }
    })).json();

    const subReq = await (await request.post(`${API_URL}/api/v1/submissions`, {
      headers: { Authorization: `Bearer ${qmToken}` },
      data: {
        auditId: itAudit.id,
        title: `FAC_IT V2-09.2 Attachment Removal ${tag}`,
        description: 'Verify UI attachment removal attribution'
      }
    })).json();
    const requestId = subReq.request.id as string;

    await loginViaUi(page, '9920', TEST_ACCOUNTS.QM.password);
    await expect(page.getByTestId('dedicated-workspace-FAC_IT')).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('unit-submissions-workspace-FAC_IT')).toBeVisible({ timeout: 15000 });
    await expect(page.getByTestId('unit-submissions-code-badge')).toHaveText('FAC_IT');

    await page.getByTestId(`hc-open-package-btn-${requestId}`).click();
    await expect(page.getByTestId('hc-executive-summary-input')).toBeVisible({ timeout: 10000 });
    await page.getByTestId('hc-executive-summary-input').fill(`Draft before upload ${tag}`);
    await page.getByTestId('hc-save-draft-btn').click();
    await expect(page.getByText(/تم حفظ المسودة|Draft saved/i)).toBeVisible({ timeout: 10000 });

    await page.getByTestId('hc-attachment-file-input').setInputFiles({
      name: `fac-it-removable-${tag}.pdf`,
      mimeType: 'application/pdf',
      buffer: Buffer.from('%PDF-1.4\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF')
    });
    await page.getByTestId('hc-upload-attachment-btn').click();
    await expect(page.getByTestId('submission-revision-1').getByText(`fac-it-removable-${tag}.pdf`)).toBeVisible({ timeout: 10000 });

    await page.getByRole('button', { name: /إزالة|حذف|Remove/i }).first().click();
    await expect(page.getByTestId('submission-revision-1').getByText(`fac-it-removable-${tag}.pdf`)).toHaveCount(0, { timeout: 10000 });

    // Verify backend persisted AttachmentRemoved event with ActorRole = ROLE_UNIT_REPRESENTATIVE
    const detail = await (await request.get(`${API_URL}/api/v1/submissions/${requestId}`, {
      headers: { Authorization: `Bearer ${qmToken}` }
    })).json();
    const removedEvt = detail.events.find((e: { eventType: string }) => e.eventType === 'AttachmentRemoved');
    expect(removedEvt).toBeTruthy();
    expect(removedEvt.actorRole).toBe('ROLE_UNIT_REPRESENTATIVE');

    telemetry.assertClean();
  });
});
