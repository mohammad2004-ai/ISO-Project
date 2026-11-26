import { test, expect } from '@playwright/test';
import {
  API_URL,
  TEST_ACCOUNTS,
  apiRequestAsUser,
  attachTelemetry,
  createMinimalCleanPdfBuffer,
  getSessionJwt,
  loginViaUi,
} from '../helpers/fixtures';
import {
  CYCLE_ID,
  SYNTH_E2E_STANDARD_ID,
  UNIT_IDS,
  assertIsolatedDisposableDatabase,
  closeDbPools,
  ensureSyntheticE2eStandard,
  queryAppDb,
  queryDbaDb,
  simulateSubmissionAttachmentScannerPassed,
} from '../helpers/db';

const HC_REP_1_ACCOUNT = {
  employeeNumber: '46201',
  username: 'hc.rep.e2e',
  fullNameAr: 'أ. ليلى ممثل المركز الصحي E2E',
  fullNameEn: 'Layla E2E Health Center Rep',
  email: 'hc.rep.e2e@zu.edu.jo',
  password: TEST_ACCOUNTS.QM.password,
};

const HC_REP_2_ACCOUNT = {
  employeeNumber: '46202',
  username: 'hc.rep2.e2e',
  fullNameAr: 'د. طارق بديل المركز الصحي E2E',
  fullNameEn: 'Tariq E2E Replacement Health Center Rep',
  email: 'hc.rep2.e2e@zu.edu.jo',
  password: TEST_ACCOUNTS.QM.password,
};

async function ensureCandidateUserWithoutHcRole(
  emp: typeof HC_REP_1_ACCOUNT,
  sharedHash: string
): Promise<string> {
  const existing = await queryDbaDb<{ id: string }>(
    `SELECT id FROM public.users WHERE employee_number = $1 OR username = $2 LIMIT 1`,
    [emp.employeeNumber, emp.username]
  );

  let userId = '';
  if (existing.length > 0) {
    userId = existing[0].id;
    await queryDbaDb(
      `UPDATE public.users
          SET is_active = TRUE,
              password_hash = $2,
              employee_number = $3,
              full_name_ar = $4,
              full_name_en = $5
        WHERE id = $1`,
      [userId, sharedHash, emp.employeeNumber, emp.fullNameAr, emp.fullNameEn]
    );
  } else {
    const inserted = await queryDbaDb<{ id: string }>(
      `INSERT INTO public.users
         (id, username, email, employee_number, full_name_ar, full_name_en, password_hash, is_active, created_at_utc)
       VALUES
         (gen_random_uuid(), $1, $2, $3, $4, $5, $6, TRUE, NOW())
       RETURNING id`,
      [emp.username, emp.email, emp.employeeNumber, emp.fullNameAr, emp.fullNameEn, sharedHash]
    );
    userId = inserted[0].id;
  }

  await queryDbaDb(
    `UPDATE public.user_role_assignments
        SET revoked_at_utc = NOW()
      WHERE user_id = $1 AND revoked_at_utc IS NULL`,
    [userId]
  );

  return userId;
}

test.describe('07. Phase 2B & Addendum — Health Center Rep Lifecycle (UI) + Full Submission Workflow', () => {
  test.setTimeout(240_000);

  let rep1UserId = '';
  let rep2UserId = '';
  let createdAuditId = '';

  test.beforeAll(async () => {
    await assertIsolatedDisposableDatabase();
    await ensureSyntheticE2eStandard();

    const qmRows = await queryDbaDb<{ id: string; password_hash: string }>(
      `SELECT id, password_hash FROM public.users WHERE employee_number = $1 LIMIT 1`,
      [TEST_ACCOUNTS.QM.employeeNumber]
    );
    if (qmRows.length === 0 || !qmRows[0].password_hash) {
      throw new Error('QM seed user 41082 not found in disposable DB.');
    }
    const qmId = qmRows[0].id;
    const sharedHash = qmRows[0].password_hash;

    // Reset any lingering active ROLE_HEALTH_CENTER_REP so QM genuinely assigns via UI
    await queryDbaDb(
      `UPDATE public.health_center_rep_assignments
          SET assignment_status = 'Revoked',
              effective_to_utc = NOW(),
              revoked_by_user_id = $1,
              termination_reason = 'E2E clean baseline reset prior to Phase 2B test run'
        WHERE assignment_status = 'Active' AND effective_to_utc IS NULL`,
      [qmId]
    );
    await queryDbaDb(
      `UPDATE public.user_role_assignments
          SET revoked_at_utc = NOW()
        WHERE role_name = 'ROLE_HEALTH_CENTER_REP' AND revoked_at_utc IS NULL`
    );

    // Provision two active eligible university employees with ZERO roles initially
    rep1UserId = await ensureCandidateUserWithoutHcRole(HC_REP_1_ACCOUNT, sharedHash);
    rep2UserId = await ensureCandidateUserWithoutHcRole(HC_REP_2_ACCOUNT, sharedHash);

    // Ensure at least one open HEALTH_CENTER audit exists in disposable DB
    const openAudits = await queryDbaDb<{ id: string }>(
      `SELECT id FROM public.audits
        WHERE organizational_unit_id = $1 AND current_status <> 'Closed'
        ORDER BY created_at_utc DESC LIMIT 1`,
      [UNIT_IDS.HEALTH_CENTER]
    );
    if (openAudits.length > 0) {
      createdAuditId = openAudits[0].id;
    } else {
      const insertedAudit = await queryDbaDb<{ id: string }>(
        `INSERT INTO public.audits
           (id, audit_cycle_id, organizational_unit_id, iso_standard_id, current_status, start_date, end_date, created_at_utc)
         VALUES
           (gen_random_uuid(), $1, $2, $3, 'EvidenceCollection', CURRENT_DATE, CURRENT_DATE + 30, NOW())
         RETURNING id`,
        [CYCLE_ID, UNIT_IDS.HEALTH_CENTER, SYNTH_E2E_STANDARD_ID]
      );
      createdAuditId = insertedAudit[0].id;
    }
  });

  test.afterAll(async () => {
    await closeDbPools();
  });

  test('executes QM assign HC Rep via UI -> full 7-state submission lifecycle -> QM replace Rep 1 with Rep 2 -> stale JWT denial -> Rep 2 access & revoke', async ({ page }) => {
    const telemetry = attachTelemetry(page);
    const runTag = Date.now().toString().slice(-6);
    const requestTitle = `طلب تسليم E2E للمركز الصحي ${runTag}`;
    const returnComment = `يرجى إرفاق ملف التعقيم المصحح والتحديث التنفيذي ${runTag}`;

    const beforeAuditRows = await queryAppDb<{ current_status: string }>(
      `SELECT current_status FROM public.audits WHERE id = $1`,
      [createdAuditId]
    );
    const baselineAuditStatus = beforeAuditRows[0].current_status;
    const beforeReports = await queryAppDb<{ cnt: number }>(
      `SELECT COUNT(*)::int AS cnt FROM public.official_audit_reports WHERE audit_id = $1`,
      [createdAuditId]
    );
    const baselineReportCount = beforeReports[0].cnt;

    // 1. QM logs in, assigns Rep 1 via Submission Officer tab -> Health Center Submission Officer section
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);
    await page.getByTestId('nav-governance-tab').click();
    await page.getByTestId('nav-submission-officer-tab').click();
    await expect(page.getByTestId('hc-rep-section')).toBeVisible();
    await expect(page.getByTestId('hc-rep-unassigned-state')).toBeVisible();

    await page.getByTestId('hc-rep-assign-btn').click();
    await page.getByTestId('hc-rep-candidate-select').selectOption(rep1UserId);
    await page
      .getByTestId('hc-rep-reason-input')
      .fill(`تكليف أولي للممثلة ${HC_REP_1_ACCOUNT.fullNameAr} لاختبار E2E ${runTag}`);
    await page.getByTestId('hc-rep-submit-btn').click();

    await expect(page.getByTestId('hc-rep-current-name')).toContainText(HC_REP_1_ACCOUNT.fullNameAr);

    // QM creates Health Center submission request
    await page.getByTestId('nav-submissions-tab').click();
    await expect(page.getByTestId('qm-submissions-view')).toBeVisible();

    await page.getByTestId('qm-open-create-submission-btn').click();
    await page.getByTestId('qm-create-submission-title-input').fill(requestTitle);
    await page
      .getByTestId('qm-create-submission-description-input')
      .fill('يرجى تسليم التقرير الدوري للمركز الصحي ومرفقات الفحص.');

    const createReqPromise = page.waitForResponse(
      (res) => res.url().endsWith('/api/v1/submissions') && res.request().method() === 'POST'
    );
    await page.getByTestId('qm-create-submission-submit-btn').click();
    const createRes = await createReqPromise;
    expect(createRes.status()).toBe(200);
    const createdJson = await createRes.json();
    const requestId: string = createdJson.request.id;

    await expect(page.getByTestId(`qm-submission-row-${requestId}`)).toBeVisible();

    await page.locator('button[title*="تسجيل الخروج"], button[title*="Sign Out"]').click();
    await expect(page.locator('#employeeNumber')).toBeVisible();

    // 2. Rep 1 logs in: isolated workspace ONLY, zero QM tabs, direct API boundary enforced
    await loginViaUi(page, HC_REP_1_ACCOUNT.employeeNumber, HC_REP_1_ACCOUNT.password);
    const rep1CapturedJwt = await getSessionJwt(page);

    await expect(page.getByTestId('hc-submissions-workspace')).toBeVisible();
    await expect(page.getByRole('button', { name: /عمليات التدقيق|Audits/i })).toHaveCount(0);
    await expect(page.getByRole('button', { name: /مسؤولو الجودة|Quality Officers/i })).toHaveCount(0);

    const auditsApiRes = await apiRequestAsUser(
      HC_REP_1_ACCOUNT.employeeNumber,
      HC_REP_1_ACCOUNT.password,
      'GET',
      '/api/v1/audits'
    );
    expect(auditsApiRes.status).toBe(403);
    const manageRepRes = await apiRequestAsUser(
      HC_REP_1_ACCOUNT.employeeNumber,
      HC_REP_1_ACCOUNT.password,
      'GET',
      '/api/v1/health-center-rep'
    );
    expect(manageRepRes.status).toBe(403);

    // Prepare draft + upload attachment + submit Rev 1
    await page.getByTestId(`hc-open-package-btn-${requestId}`).click();
    await page.getByTestId('hc-executive-summary-input').fill(`ملخص الحزمة الأولى ${runTag}`);
    await page.getByTestId('hc-save-draft-btn').click();
    await expect(page.getByText(/تم حفظ المسودة بنجاح/)).toBeVisible();

    await page.getByTestId('hc-attachment-file-input').setInputFiles({
      name: `hc-rev1-${runTag}.pdf`,
      mimeType: 'application/pdf',
      buffer: createMinimalCleanPdfBuffer(`HC Submission Rev1 ${runTag}`),
    });
    await page.getByTestId('hc-upload-attachment-btn').click();
    await expect(page.getByText(`hc-rev1-${runTag}.pdf`).first()).toBeVisible();

    await page.getByTestId('hc-open-submit-confirm-btn').click();
    await page.getByTestId('hc-confirm-submit-btn').click();
    await expect(page.getByTestId('hc-submission-locked-banner')).toBeVisible();
    await page.locator('div.fixed button[aria-label="إغلاق"], div.fixed button[aria-label="Close"]').click();

    await page.locator('button[title*="تسجيل الخروج"], button[title*="Sign Out"]').click();
    await expect(page.locator('#employeeNumber')).toBeVisible();

    // 3. QM reviews Rev 1 -> Return for Correction with mandatory comment
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);
    await page.getByTestId('nav-submissions-tab').click();
    await page.getByTestId(`qm-open-review-btn-${requestId}`).click();
    await page.getByTestId('qm-start-review-btn').click();
    await expect(page.getByTestId('qm-return-comment-input')).toBeVisible();

    await page.getByTestId('qm-return-comment-input').fill(returnComment);
    await page.getByTestId('qm-return-submit-btn').click();
    await expect(page.locator('div.fixed').getByTestId('submission-status-badge-ReturnedForCorrection')).toBeVisible();
    await page.locator('div.fixed button[aria-label="إغلاق"], div.fixed button[aria-label="Close"]').click();

    await page.locator('button[title*="تسجيل الخروج"], button[title*="Sign Out"]').click();
    await expect(page.locator('#employeeNumber')).toBeVisible();

    // 4. Rep 1 sees return comment + immutable Rev 1, uploads Rev 2 & resubmits
    await loginViaUi(page, HC_REP_1_ACCOUNT.employeeNumber, HC_REP_1_ACCOUNT.password);
    await page.getByTestId(`hc-open-package-btn-${requestId}`).click();
    await expect(page.getByTestId('hc-return-comment-banner')).toContainText(returnComment);
    await expect(page.getByTestId('submission-revision-1')).toBeVisible();

    await page.getByTestId('hc-executive-summary-input').fill(`ملخص الحزمة الثانية المصحح ${runTag}`);
    await page.getByTestId('hc-attachment-file-input').setInputFiles({
      name: `hc-rev2-${runTag}.pdf`,
      mimeType: 'application/pdf',
      buffer: createMinimalCleanPdfBuffer(`HC Submission Rev2 ${runTag}`),
    });
    await page.getByTestId('hc-upload-attachment-btn').click();
    await expect(page.getByText(`hc-rev2-${runTag}.pdf`).first()).toBeVisible();

    await page.getByTestId('hc-open-submit-confirm-btn').click();
    await page.getByTestId('hc-confirm-submit-btn').click();
    await expect(page.locator('div.fixed').getByTestId('submission-status-badge-Resubmitted')).toBeVisible();

    await page.locator('div.fixed button[aria-label="إغلاق"], div.fixed button[aria-label="Close"]').click();
    await page.getByRole('button', { name: 'English' }).click();
    await expect(page.locator('html')).toHaveAttribute('dir', 'ltr');
    await expect(page.getByText('Health Center Submission Officer Portal')).toBeVisible();
    await page.getByRole('button', { name: 'العربية' }).click();
    await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');

    await page.locator('button[title*="تسجيل الخروج"], button[title*="Sign Out"]').click();
    await expect(page.locator('#employeeNumber')).toBeVisible();

    // 5. QM Accepts Rev 2 -> Scanner Passed -> Promote -> then QM Replaces Rep 1 with Rep 2 via UI
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);
    await page.getByTestId('nav-submissions-tab').click();
    await page.getByTestId(`qm-open-review-btn-${requestId}`).click();
    await page.getByTestId('qm-start-review-btn').click();
    await page.getByTestId('qm-accept-comment-input').fill(`اعتماد الحزمة الثانية ${runTag}`);
    await page.getByTestId('qm-accept-submit-btn').click();
    await expect(page.locator('div.fixed').getByTestId('submission-status-badge-AcceptedForAuditReview')).toBeVisible();

    const afterAuditRows = await queryAppDb<{ current_status: string }>(
      `SELECT current_status FROM public.audits WHERE id = $1`,
      [createdAuditId]
    );
    expect(afterAuditRows[0].current_status).toBe(baselineAuditStatus);
    const afterReports = await queryAppDb<{ cnt: number }>(
      `SELECT COUNT(*)::int AS cnt FROM public.official_audit_reports WHERE audit_id = $1`,
      [createdAuditId]
    );
    expect(afterReports[0].cnt).toBe(baselineReportCount);

    const attRows = await queryAppDb<{ id: string }>(
      `SELECT id FROM public.unit_submission_attachments
        WHERE submission_request_id = $1 AND sanitized_file_name LIKE $2
        ORDER BY uploaded_at_utc DESC LIMIT 1`,
      [requestId, `%hc-rev2-${runTag}%`]
    );
    const rev2AttId = attRows[0].id;
    await simulateSubmissionAttachmentScannerPassed(rev2AttId);

    await page.locator('div.fixed button[aria-label="إغلاق"], div.fixed button[aria-label="Close"]').click();
    await page.getByTestId(`qm-open-review-btn-${requestId}`).click();
    const rev2Block = page.getByTestId('submission-revision-2');
    const promoteBtn = rev2Block.getByRole('button', { name: /ترحيل للأدلة الرسمية|Promote to Evidence/i }).first();
    await expect(promoteBtn).toBeEnabled();
    await promoteBtn.click();
    await expect(page.getByText(/تم ترحيل المرفق بنجاح|Promoted to official evidence/i).first()).toBeVisible();
    await page.locator('div.fixed button[aria-label="إغلاق"], div.fixed button[aria-label="Close"]').click();

    // QM opens Submission Officer tab -> Replaces Rep 1 with Rep 2 transactionally via UI
    await page.getByTestId('nav-governance-tab').click();
    await page.getByTestId('nav-submission-officer-tab').click();
    await page.getByTestId('hc-rep-replace-btn').click();
    await page.getByTestId('hc-rep-candidate-select').selectOption(rep2UserId);
    await page
      .getByTestId('hc-rep-reason-input')
      .fill(`استبدال ممثل المركز الصحي وتعيين ${HC_REP_2_ACCOUNT.fullNameAr} E2E ${runTag}`);
    await page.getByTestId('hc-rep-submit-btn').click();

    await expect(page.getByTestId('hc-rep-current-name')).toContainText(HC_REP_2_ACCOUNT.fullNameAr);
    await page.getByTestId('hc-rep-toggle-history-btn').click();
    await expect(page.getByTestId('hc-rep-history-panel')).toContainText(HC_REP_1_ACCOUNT.fullNameAr);
    await expect(page.getByTestId('hc-rep-history-panel')).toContainText(HC_REP_2_ACCOUNT.fullNameAr);

    await page.locator('button[title*="تسجيل الخروج"], button[title*="Sign Out"]').click();
    await expect(page.locator('#employeeNumber')).toBeVisible();

    // 6. CRITICAL: Rep 1 immediately loses access even with stale JWT & cannot log in
    const staleJwtCheck = await fetch(`${API_URL}/api/v1/submissions`, {
      method: 'GET',
      headers: { Authorization: `Bearer ${rep1CapturedJwt}` },
    });
    expect(staleJwtCheck.status).toBe(403);

    const rep1ReloginRes = await fetch(`${API_URL}/api/v1/auth/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        employeeNumber: HC_REP_1_ACCOUNT.employeeNumber,
        password: HC_REP_1_ACCOUNT.password,
      }),
    });
    expect(rep1ReloginRes.status).toBe(401);

    // 7. Rep 2 logs in via UI -> sees Health Center workspace & existing submission intact!
    await loginViaUi(page, HC_REP_2_ACCOUNT.employeeNumber, HC_REP_2_ACCOUNT.password);
    const rep2CapturedJwt = await getSessionJwt(page);
    await expect(page.getByTestId('hc-submissions-workspace')).toBeVisible();
    await expect(page.getByText(requestTitle)).toBeVisible();

    await page.locator('button[title*="تسجيل الخروج"], button[title*="Sign Out"]').click();
    await expect(page.locator('#employeeNumber')).toBeVisible();

    // 8. QM revokes Rep 2 via UI -> verifies Unassigned, Rep 2 stale JWT denied, submissions & history preserved
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);
    await page.getByTestId('nav-governance-tab').click();
    await page.getByTestId('nav-submission-officer-tab').click();
    await page.getByTestId('hc-rep-revoke-btn').click();
    await page
      .getByTestId('hc-rep-reason-input')
      .fill(`إنهاء تكليف ممثل المركز الصحي بعد إغلاق الاختبار ${runTag}`);
    await page.getByTestId('hc-rep-revoke-next-btn').click();
    await page.getByTestId('hc-rep-revoke-confirm-btn').click();

    await expect(page.getByTestId('hc-rep-unassigned-state')).toBeVisible();

    const rep2StaleCheck = await fetch(`${API_URL}/api/v1/submissions`, {
      method: 'GET',
      headers: { Authorization: `Bearer ${rep2CapturedJwt}` },
    });
    expect(rep2StaleCheck.status).toBe(403);

    // Existing submission remains accessible to QM after revocation
    await page.getByTestId('nav-submissions-tab').click();
    await expect(page.getByTestId(`qm-submission-row-${requestId}`)).toBeVisible();

    telemetry.assertClean();
  });
});
