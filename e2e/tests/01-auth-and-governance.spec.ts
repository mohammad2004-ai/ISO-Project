import * as fs from 'node:fs';
import * as path from 'node:path';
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
  queryAppDb,
  resolveJsonStorageRoot
} from '../helpers/db';

function readStateCollection(collectionName: string): Array<Record<string, unknown>> {
  const filePath = path.join(resolveJsonStorageRoot(), 'state', `${collectionName}.json`);
  const parsed = JSON.parse(fs.readFileSync(filePath, 'utf8'));
  return Array.isArray(parsed.records) ? parsed.records : [];
}

function sameUuid(a: unknown, b: string): boolean {
  return String(a ?? '').trim().toLowerCase() === b.trim().toLowerCase();
}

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
    await expect(page.getByTestId('nav-quality-officers-tab')).toHaveCount(0);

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

      const candidatesRes = await apiRequestAsUser(
        account.employeeNumber,
        account.password,
        'GET',
        `/api/v1/quality-officers/candidates?unitId=${UNIT_IDS.HEALTH_CENTER}`
      );
      expect(candidatesRes.status).toBe(403);

      const appointQoRes = await apiRequestAsUser(
        account.employeeNumber,
        account.password,
        'POST',
        '/api/v1/quality-officers/appoint',
        {
          organizationalUnitId: UNIT_IDS.HEALTH_CENTER,
          newOfficerUserId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
          reason: 'Unauthorized QO appoint attempt'
        }
      );
      expect(appointQoRes.status).toBe(403);

      const removeQoRes = await apiRequestAsUser(
        account.employeeNumber,
        account.password,
        'POST',
        '/api/v1/quality-officers/remove',
        {
          organizationalUnitId: UNIT_IDS.HEALTH_CENTER,
          reason: 'Unauthorized QO remove attempt'
        }
      );
      expect(removeQoRes.status).toBe(403);
    }

    telemetry.assertClean();
  });

  test('QM restores and executes full Quality Officer lifecycle (appoint, replace, revoke, history) while HC Rep stays separate and Lead Auditor route stays retired', async ({ page }) => {
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [400] });
    const runTag = Date.now().toString().slice(-6);
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    // 1. Both Governance tabs exist and remain cleanly separated under Governance
    await page.getByTestId('nav-governance-tab').click();
    const repTab = page.getByTestId('nav-submission-officer-tab');
    const qoTab = page.getByTestId('nav-quality-officers-tab');
    await expect(repTab).toBeVisible({ timeout: 10000 });
    await expect(qoTab).toBeVisible({ timeout: 10000 });

    await repTab.click();
    await expect(page.getByTestId('hc-rep-section')).toBeVisible({ timeout: 10000 });
    await expect(page.getByTestId('qo-management-section')).toHaveCount(0);

    // 2. Open Quality Officers tab -> inspect HEALTH_CENTER -> Appoint first eligible candidate
    await qoTab.click();
    await expect(page.getByTestId('qo-management-section')).toBeVisible({ timeout: 10000 });
    await expect(page.getByTestId('hc-rep-section')).toHaveCount(0);

    const hcCard = page.getByTestId('qo-unit-card-HEALTH_CENTER');
    await expect(hcCard).toBeVisible({ timeout: 10000 });

    // If seeded baseline starts with an Active QO on HEALTH_CENTER, revoke it via UI first so Appoint -> Replace -> Revoke runs end-to-end
    const initialBadgeText = (await page.getByTestId('qo-status-badge-HEALTH_CENTER').textContent()) || '';
    if (/Active|معين ونشط/i.test(initialBadgeText)) {
      await page.getByTestId('qo-remove-btn-HEALTH_CENTER').click();
      const seedRemoveTextarea = page.locator('#termination-reason');
      await expect(seedRemoveTextarea).toBeVisible({ timeout: 10000 });
      await seedRemoveTextarea.fill(`إنهاء التكليف التمهيدي قبل دورة اختبار E2E-${runTag}`);
      await page.getByRole('button', { name: /متابعة للمراجعة|Proceed to Review/i }).click();
      const seedRemoveRespPromise = page.waitForResponse(
        (res) => res.url().endsWith('/api/v1/quality-officers/remove') && res.request().method() === 'POST'
      );
      await page.getByRole('button', { name: /تأكيد إنهاء التكليف والإزالة|Confirm Termination & Removal/i }).click();
      expect((await seedRemoveRespPromise).status()).toBe(200);
      await expect(seedRemoveTextarea).toBeHidden({ timeout: 10000 });
    }

    await expect(page.getByTestId('qo-status-badge-HEALTH_CENTER')).toContainText(/غير مكلّف|Unassigned/i, { timeout: 10000 });

    await page.getByTestId('qo-appoint-btn-HEALTH_CENTER').click();
    const appointModal = page.getByTestId('qo-appoint-modal');
    await expect(appointModal).toBeVisible({ timeout: 10000 });

    const candidateSelect = page.getByTestId('qo-candidate-select');
    await expect(candidateSelect).toBeVisible({ timeout: 10000 });
    const candOptions = await candidateSelect.locator('option').evaluateAll((opts) =>
      opts
        .map((o) => ({ value: (o as HTMLOptionElement).value, text: o.textContent || '' }))
        .filter((o) => !!o.value)
    );
    expect(candOptions.length).toBeGreaterThanOrEqual(2);
    const firstCand = candOptions.find((o) => /48920|samer/i.test(o.text)) || candOptions[0];
    const secondCand = candOptions.find((o) => o.value !== firstCand.value && /42015|43108/i.test(o.text))
      || candOptions.find((o) => o.value !== firstCand.value)!;

    const appointReason1 = `تكليف أولي لمسؤول جودة المركز الصحي E2E-${runTag}`;
    await candidateSelect.selectOption(firstCand.value);
    await page.getByTestId('qo-reason-input').fill(appointReason1);

    const appointRespPromise = page.waitForResponse(
      (res) => res.url().endsWith('/api/v1/quality-officers/appoint') && res.request().method() === 'POST'
    );
    await page.getByTestId('qo-submit-appoint-btn').click();
    expect([200, 201]).toContain((await appointRespPromise).status());
    await expect(appointModal).toBeHidden({ timeout: 10000 });
    await expect(page.getByTestId('qo-status-badge-HEALTH_CENTER')).toContainText(/Active|معين ونشط/i, { timeout: 10000 });

    // 3. Reload browser & confirm active QO appointment persists from backend
    await page.reload({ waitUntil: 'networkidle' });
    await page.getByTestId('nav-governance-tab').click();
    await page.getByTestId('nav-quality-officers-tab').click();
    await expect(page.getByTestId('qo-status-badge-HEALTH_CENTER')).toContainText(/Active|معين ونشط/i, { timeout: 15000 });
    await expect(page.getByTestId('qo-current-officer-HEALTH_CENTER')).toContainText(appointReason1);

    // 4. Replace active QO with second candidate
    await page.getByTestId('qo-replace-btn-HEALTH_CENTER').click();
    await expect(page.getByTestId('qo-outgoing-officer-box')).toBeVisible({ timeout: 10000 });
    const replaceReason2 = `استبدال إداري لمسؤول جودة المركز الصحي E2E-${runTag}`;
    await page.getByTestId('qo-candidate-select').selectOption(secondCand.value);
    await page.getByTestId('qo-reason-input').fill(replaceReason2);

    const replaceRespPromise = page.waitForResponse(
      (res) => res.url().endsWith('/api/v1/quality-officers/appoint') && res.request().method() === 'POST'
    );
    await page.getByTestId('qo-submit-appoint-btn').click();
    expect([200, 201]).toContain((await replaceRespPromise).status());
    await expect(appointModal).toBeHidden({ timeout: 10000 });
    await expect(page.getByTestId('qo-current-officer-HEALTH_CENTER')).toContainText(replaceReason2, { timeout: 10000 });

    // Verify Superceded + single Active invariant in persisted JSON storage
    const apptsAfterReplace = readStateCollection('quality_officer_appointments').filter((a) =>
      sameUuid(a.organizationalUnitId, UNIT_IDS.HEALTH_CENTER)
    );
    expect(apptsAfterReplace.filter((a) => a.appointmentStatus === 'Active' && !a.effectiveToUtc).length).toBe(1);
    expect(apptsAfterReplace.some((a) => a.appointmentStatus === 'Superceded' && !!a.effectiveToUtc)).toBe(true);

    // 5. Remove/Revoke active QO via 2-step RemoveOfficerModal with mandatory reason validation
    await page.getByTestId('qo-remove-btn-HEALTH_CENTER').click();
    const removeReasonTextarea = page.locator('#termination-reason');
    await expect(removeReasonTextarea).toBeVisible({ timeout: 10000 });
    const proceedBtn = page.getByRole('button', { name: /متابعة للمراجعة|Proceed to Review/i });
    await expect(proceedBtn).toBeDisabled();
    await removeReasonTextarea.fill('قصير');
    await expect(proceedBtn).toBeDisabled();

    const revokeReason3 = `إنهاء تكليف مسؤول الجودة واختبار الحفظ التاريخي E2E-${runTag}`;
    await removeReasonTextarea.fill(revokeReason3);
    await expect(proceedBtn).toBeEnabled();
    await proceedBtn.click();

    const removeRespPromise = page.waitForResponse(
      (res) => res.url().endsWith('/api/v1/quality-officers/remove') && res.request().method() === 'POST'
    );
    await page.getByRole('button', { name: /تأكيد إنهاء التكليف والإزالة|Confirm Termination & Removal/i }).click();
    expect((await removeRespPromise).status()).toBe(200);
    await expect(removeReasonTextarea).toBeHidden({ timeout: 10000 });
    await expect(page.getByTestId('qo-status-badge-HEALTH_CENTER')).toContainText(/غير مكلّف|Unassigned/i, { timeout: 10000 });

    // 6. Reload & inspect preserved history (Terminated + Superceded) in UI & Native JSON
    await page.reload({ waitUntil: 'networkidle' });
    await page.getByTestId('nav-governance-tab').click();
    await page.getByTestId('nav-quality-officers-tab').click();
    await expect(page.getByTestId('qo-status-badge-HEALTH_CENTER')).toContainText(/غير مكلّف|Unassigned/i, { timeout: 15000 });

    await page.getByTestId('qo-history-btn-HEALTH_CENTER').click();
    const historyModal = page.getByTestId('qo-history-modal');
    await expect(historyModal).toBeVisible({ timeout: 10000 });
    await expect(historyModal.getByTestId('qo-history-item-Terminated').first()).toBeVisible();
    await expect(historyModal.getByTestId('qo-history-item-Superceded').first()).toBeVisible();
    await expect(historyModal).toContainText(revokeReason3);
    await expect(historyModal).toContainText(appointReason1);
    await page.getByTestId('qo-close-history-btn').click();
    await expect(historyModal).toBeHidden({ timeout: 10000 });

    // 7. Confirm Health Center Submission Officer section remains independent & unaffected
    await page.getByTestId('nav-submission-officer-tab').click();
    await expect(page.getByTestId('hc-rep-section')).toBeVisible({ timeout: 10000 });

    // 8. Confirm historical QO records remain preserved in storage
    const historyRows = await queryAppDb<{ count: string }>(
      `SELECT COUNT(*)::text AS count FROM quality_officer_appointments`
    );
    expect(parseInt(historyRows[0].count, 10)).toBeGreaterThanOrEqual(2);

    // 9. Verify obsolete Lead Auditor assignment endpoint remains retired with 400 LEAD_AUDITOR_ASSIGNMENT_RETIRED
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

  test('Non-pilot / structural units (PRESIDENCY) show read-only restriction and block operational mutations (403)', async ({ page }) => {
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [400, 403, 422] });
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    // UI Check in Schedule Audit Modal
    await page.getByRole('button', { name: /عمليات التدقيق|Audits/i }).first().click();
    await page.getByRole('button', { name: /جدولة تدقيق إداري جديد|جدولة تدقيق جديد|Schedule New Audit|Schedule Audit/i }).first().click();

    const modal = page.locator('div.fixed', { hasText: /جدولة عملية تدقيق|Schedule Audit/i }).first();
    const unitSelect = modal.locator('select').nth(1);
    await unitSelect.selectOption(UNIT_IDS.PRESIDENCY);
    await expect(
      modal.getByText(/تنبيه حوكمة:|Governance Notice:|غير مشمولة في النطاق التشغيلي|outside the active operational audit scope/i).first()
    ).toBeVisible();

    // Direct API write rejection on non-operational structural units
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
        scopeDescription: 'Non-operational write attempt must be blocked'
      }
    );
    expect([400, 403, 422]).toContain(nonPilotAuditRes.status);

    const nonPilotPolicyRes = await apiRequestAsUser(
      TEST_ACCOUNTS.QM.employeeNumber,
      TEST_ACCOUNTS.QM.password,
      'POST',
      '/api/v1/policies',
      {
        unitCode: 'PRESIDENCY',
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
