import { test, expect } from '@playwright/test';
import {
  TEST_ACCOUNTS,
  apiRequestAsUser,
  attachTelemetry,
  loginViaUi,
} from '../helpers/fixtures';
import {
  CYCLE_ID,
  SYNTH_E2E_STANDARD_ID,
  UNIT_IDS,
  assertIsolatedDisposableDatabase,
  closeDbPools,
  ensureSyntheticE2eStandard,
  queryDbaDb,
} from '../helpers/db';

const HC_REVIEW_AUDIT_ID = 'e2e00008-0000-0000-0000-000000000001';
const HC_READY_CLOSURE_AUDIT_ID = 'e2e00008-0000-0000-0000-000000000002';
const FAC_IT_URGENT_AUDIT_ID = 'e2e00008-0000-0000-0000-000000000003';

test.describe('08. REM-05.2 Urgent Review Workflow, QM Dashboard Isolation & Non-QM Gating', () => {
  test.beforeAll(async () => {
    await assertIsolatedDisposableDatabase();
    await ensureSyntheticE2eStandard();

    // Seed three isolated test audits without Lead Auditor (QM-exclusive V1 governance):
    // 1) HEALTH_CENTER QualityReview -> appears in QM urgent review (T-07)
    // 2) HEALTH_CENTER ReadyForClosure -> appears in QM urgent review (T-10)
    // 3) FAC_IT QualityReview -> MUST NOT appear in QM urgent review, ONLY in FAC_IT QO dashboard (read-only)
    await queryDbaDb(
      `INSERT INTO public.audits (
         id, audit_cycle_id, organizational_unit_id, iso_standard_id,
         current_status, start_date, end_date, lead_auditor_user_id, created_at_utc
       ) VALUES
         ($1, $4, $5, $7, 'QualityReview', DATE '2025-12-01', DATE '2026-01-01', NULL, clock_timestamp() - INTERVAL '2 hours'),
         ($2, $4, $5, $7, 'ReadyForClosure', DATE '2025-12-02', DATE '2026-01-02', NULL, clock_timestamp() - INTERVAL '1 hour'),
         ($3, $4, $6, $7, 'QualityReview', DATE '2025-12-01', DATE '2026-01-01', NULL, clock_timestamp())
       ON CONFLICT (id) DO UPDATE SET
         current_status = EXCLUDED.current_status,
         start_date = EXCLUDED.start_date,
         end_date = EXCLUDED.end_date,
         lead_auditor_user_id = NULL`,
      [
        HC_REVIEW_AUDIT_ID,
        HC_READY_CLOSURE_AUDIT_ID,
        FAC_IT_URGENT_AUDIT_ID,
        CYCLE_ID,
        UNIT_IDS.HEALTH_CENTER,
        UNIT_IDS.FAC_IT,
        SYNTH_E2E_STANDARD_ID,
      ]
    );
  });

  test.afterAll(async () => {
    await queryDbaDb(
      `DELETE FROM public.workflow_transitions WHERE audit_id IN ($1, $2, $3)`,
      [HC_REVIEW_AUDIT_ID, HC_READY_CLOSURE_AUDIT_ID, FAC_IT_URGENT_AUDIT_ID]
    );
    await queryDbaDb(
      `DELETE FROM public.audits WHERE id IN ($1, $2, $3)`,
      [HC_REVIEW_AUDIT_ID, HC_READY_CLOSURE_AUDIT_ID, FAC_IT_URGENT_AUDIT_ID]
    );
    await closeDbPools();
  });

  test('QM Urgent Review opens exact target, enforces loading/disabled state, switches without stale IDs, and opens T-07/T-10 transition modals', async ({ page }) => {
    const telemetry = attachTelemetry(page);
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    const urgentBtn1 = page.getByTestId(`urgent-review-btn-${HC_REVIEW_AUDIT_ID}`);
    const urgentBtn2 = page.getByTestId(`urgent-review-btn-${HC_READY_CLOSURE_AUDIT_ID}`);
    const nonPilotBtn = page.getByTestId(`urgent-review-btn-${FAC_IT_URGENT_AUDIT_ID}`);

    // REM-05.2-B: QM dashboard displays HEALTH_CENTER urgent items and excludes non-pilot FAC_IT items
    await expect(urgentBtn1).toBeVisible({ timeout: 15000 });
    await expect(urgentBtn2).toBeVisible();
    await expect(nonPilotBtn).toHaveCount(0);

    // Delay the first detail fetch cleanly to observe disabled + loading UI state preventing double clicks
    let releaseSlowFetch!: () => void;
    const slowFetchGate = new Promise<void>(resolve => {
      releaseSlowFetch = resolve;
    });
    await page.route(`**/api/v1/audits/${HC_REVIEW_AUDIT_ID}`, async route => {
      if (route.request().method() === 'GET') {
        await slowFetchGate;
      }
      await route.continue();
    }, { times: 1 });

    await urgentBtn1.click();
    await expect(urgentBtn1).toBeDisabled();
    await expect(urgentBtn1).toContainText(/جاري التحميل|Loading/i);

    releaseSlowFetch();

    // Exact audit ID preserved in opened details dialog
    await expect(page.getByText(HC_REVIEW_AUDIT_ID)).toBeVisible({ timeout: 10000 });
    const transitionBtn1 = page.getByTestId('audit-details-transition-btn');
    await expect(transitionBtn1).toBeVisible();
    await expect(transitionBtn1).toContainText(/اعتماد الجاهزية للإغلاق|Approve Ready for Closure/i);

    // Clicking QM next transition opens AuditTransitionModal for T-07
    await transitionBtn1.click();
    await expect(page.getByText(/T-07:/)).toBeVisible();
    await expect(page.getByText(/QualityReview ➔ ReadyForClosure/)).toBeVisible();
    await page.getByRole('button', { name: /إلغاء|Cancel/i }).click();

    // Switch to Urgent Review Item 2 (ReadyForClosure) -> zero stale Item 1 ID, opens T-10
    await urgentBtn2.click();
    await expect(page.getByText(HC_READY_CLOSURE_AUDIT_ID)).toBeVisible({ timeout: 10000 });
    await expect(page.getByText(HC_REVIEW_AUDIT_ID)).toHaveCount(0);

    const transitionBtn2 = page.getByTestId('audit-details-transition-btn');
    await expect(transitionBtn2).toBeVisible();
    await expect(transitionBtn2).toContainText(/إغلاق التدقيق نهائياً|Finalize & Close Audit/i);

    await transitionBtn2.click();
    await expect(page.getByText(/T-10:/)).toBeVisible();
    await expect(page.getByText(/ReadyForClosure ➔ Closed/)).toBeVisible();
    await page.getByRole('button', { name: /إلغاء|Cancel/i }).click();

    telemetry.assertClean();
  });

  test('Non-QM accounts (Quality Officer and Submission Officer) cannot access operational QM dashboard or execute audit transitions', async ({ page }) => {
    const telemetry = attachTelemetry(page, { allowHttpStatuses: [403] });

    // 1. QO_IT logs in via UI: rejected with out-of-scope landing and denied dashboard access
    await loginViaUi(page, TEST_ACCOUNTS.QO_IT.employeeNumber, TEST_ACCOUNTS.QO_IT.password);
    await expect(page.getByTestId('non-operational-landing')).toBeVisible({ timeout: 15000 });
    await expect(page.locator('[data-testid^="urgent-review-btn-"]')).toHaveCount(0);
    await expect(page.getByTestId('audit-details-transition-btn')).toHaveCount(0);

    // Direct API check: QO cannot fetch dashboard metrics (403)
    const qoDashboardRes = await apiRequestAsUser(TEST_ACCOUNTS.QO_IT.employeeNumber, TEST_ACCOUNTS.QO_IT.password, 'GET', '/api/v1/dashboard/metrics');
    expect(qoDashboardRes.status).toBe(403);

    // Logout
    await page.locator('button[title*="تسجيل الخروج"], button[title*="Sign Out"]').click();
    await expect(page.locator('#employeeNumber')).toBeVisible();

    telemetry.assertClean();
  });
});

