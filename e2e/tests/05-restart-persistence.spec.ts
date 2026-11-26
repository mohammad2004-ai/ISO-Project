import * as fs from 'node:fs';
import * as path from 'node:path';
import { test, expect } from '@playwright/test';
import {
  API_URL,
  TEST_ACCOUNTS,
  attachTelemetry,
  getSessionJwt,
  loginViaUi
} from '../helpers/fixtures';
import {
  UNIT_IDS,
  assertIsolatedDisposableDatabase,
  closeDbPools,
  queryAppDb
} from '../helpers/db';

const WORKFLOW_STATE_PATH = path.resolve(process.cwd(), 'test-results', 'workflow-state.json');

interface WorkflowState {
  auditId: string;
  standardCode: string;
  policyCode: string;
  docCode: string;
  evidenceVersion1Id: string;
  findingId: string;
  recordedAtUtc: string;
}

test.describe('05. Cross-Restart Persistence Verification (After Fresh Backend Restart)', () => {
  test.beforeAll(async () => {
    await assertIsolatedDisposableDatabase();
  });

  test.afterAll(async () => {
    await closeDbPools();
  });

  test('verifies all closed audit, evidence, CAP ledger, policy, scope snapshot, finalized report & QO state survived backend restart', async ({ page }) => {
    expect(fs.existsSync(WORKFLOW_STATE_PATH), 'workflow-state.json must exist from test 03').toBe(true);
    const state: WorkflowState = JSON.parse(fs.readFileSync(WORKFLOW_STATE_PATH, 'utf-8'));

    // 1. Direct PostgreSQL verification
    const auditDb = await queryAppDb<{ current_status: string; final_compliance_rating: string | null }>(
      `SELECT current_status::text AS current_status, final_compliance_rating FROM audits WHERE id = $1`,
      [state.auditId]
    );
    expect(auditDb.length).toBe(1);
    expect(auditDb[0].current_status).toBe('Closed');
    expect(auditDb[0].final_compliance_rating).toBe('Compliant');

    const facItQo = await queryAppDb<{ employee_number: string }>(
      `SELECT u.employee_number
       FROM quality_officer_appointments a
       JOIN users u ON u.id = a.new_officer_user_id
       WHERE a.organizational_unit_id = $1 AND a.appointment_status = 'Active'`,
      [UNIT_IDS.FAC_IT]
    );
    expect(facItQo.length).toBe(1);
    expect(['42015', '43108', '45632']).toContain(facItQo[0].employee_number);

    // 2. UI verification through fresh login against restarted .NET API
    const telemetry = attachTelemetry(page);
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    await page.getByRole('button', { name: /عمليات التدقيق|Audits/i }).first().click();
    const auditRow = page.locator('tbody tr', { hasText: state.auditId }).first();
    await expect(auditRow).toBeVisible({ timeout: 15000 });
    await expect(auditRow.getByText(/مغلق ومعتمد|Closed/i).first()).toBeVisible();

    // Check Finalized Official Report persisted and remains locked
    await auditRow.getByRole('button', { name: /التقرير|Report/i }).click();
    const reportModal = page.locator('div.fixed', { hasText: /التقرير الرسمي|Official Audit Report/i }).first();
    await expect(reportModal.getByText(/Finalized SHA-256:/i)).toBeVisible({ timeout: 15000 });
    await expect(reportModal.getByRole('button', { name: /اعتماد وتثبيت التقرير الرسمي|Finalize Official Report/i })).toHaveCount(0);
    await reportModal.locator('div.border-b button').last().click();
    await expect(reportModal).toBeHidden({ timeout: 10000 });

    // Check Evidence Workspace persisted Passed scan, Sufficient evaluation & file download on disk
    await auditRow.getByRole('button', { name: /الأدلة|Evidence/i }).click();
    const evModal = page.locator('div.fixed', { hasText: /ساحة الأدلة|Evidence Workspace/i }).first();
    await expect(evModal.getByText('Passed').first()).toBeVisible({ timeout: 10000 });
    await evModal.getByRole('button', { name: /مصفوفة المتطلبات|Mappings/i }).click();
    await expect(evModal.locator('tbody tr', { hasText: 'SYNTH-REQ-01' }).getByText(/مستوف|Sufficient/i).first()).toBeVisible({ timeout: 10000 });

    const jwt = await getSessionJwt(page);
    const dlRes = await page.request.get(`${API_URL}/api/v1/evidence/versions/${state.evidenceVersion1Id}/download`, {
      headers: { Authorization: `Bearer ${jwt}` }
    });
    expect(dlRes.status()).toBe(200);
    expect((await dlRes.body()).subarray(0, 5).toString('ascii')).toBe('%PDF-');
    await evModal.getByRole('button', { name: /إغلاق الساحة|Close Workspace/i }).click();

    // Check Findings & CAP Event Ledger persisted Closed at sequence #5
    await auditRow.getByRole('button', { name: /الملاحظات و CAP|Findings\/CAP/i }).click();
    const capModal = page.locator('div.fixed', { hasText: /الإجراءات التصحيحية|Findings & CAP/i }).first();
    await expect(capModal.getByText(state.standardCode).first()).toBeVisible({ timeout: 10000 });
    await capModal.getByRole('button', { name: /إدارة الإجراء التصحيحي|CAP/i }).first().click();
    await expect(capModal.getByText(/ActionVerifiedAndClosed/).first()).toBeVisible({ timeout: 10000 });
    await expect(capModal.getByText(/Closed/).first()).toBeVisible();
    await capModal.locator('button:has(svg)').first().click();

    // Check Immutable Scope Snapshot persisted
    await auditRow.getByRole('button', { name: /النطاق|Scope/i }).click();
    const scopeModal = page.locator('div.fixed', { hasText: /نطاق التدقيق|Audit Scope/i }).first();
    await expect(scopeModal.getByText(/Scope SHA-256:/i)).toBeVisible({ timeout: 10000 });
    await scopeModal.locator('button:has(svg)').first().click();

    // Check Policy v2.0 + attachment + requirement/audit links persisted
    await page.getByRole('button', { name: /السياسات|Policies/i }).first().click();
    const polRow = page.locator('tbody tr', { hasText: state.policyCode }).first();
    await expect(polRow).toBeVisible({ timeout: 15000 });
    await polRow.locator('button[title*="الإصدارات والمرفقات"], button[title*="Versions"]').click();
    const polDetailModal = page.locator('div.fixed', { hasText: state.policyCode }).first();
    await expect(polDetailModal.getByText(/v2\.0 \(#2\)/i).first()).toBeVisible({ timeout: 10000 });
    await polDetailModal.getByRole('button', { name: /الربط بالمعايير|Requirement & Audit Links/i }).click();
    await expect(polDetailModal.getByText(/SYNTH-REQ-01/).first()).toBeVisible({ timeout: 10000 });
    await expect(polDetailModal.getByText(new RegExp(state.auditId.slice(0, 8))).first()).toBeVisible();
    await polDetailModal.locator('button:has(svg)').first().click();

    // Verify restored Quality Officers management tab & preserved appointment history survive backend restart
    await page.getByTestId('nav-governance-tab').click();
    await expect(page.getByTestId('nav-submission-officer-tab')).toBeVisible({ timeout: 10000 });
    await page.getByTestId('nav-quality-officers-tab').click();
    await expect(page.getByTestId('qo-management-section')).toBeVisible({ timeout: 10000 });
    await expect(page.getByTestId('qo-status-badge-HEALTH_CENTER')).toContainText(/غير مكلّف|Unassigned/i, { timeout: 10000 });
    await page.getByTestId('qo-history-btn-HEALTH_CENTER').click();
    const qoHistoryModal = page.getByTestId('qo-history-modal');
    await expect(qoHistoryModal).toBeVisible({ timeout: 10000 });
    await expect(qoHistoryModal.getByTestId('qo-history-item-Terminated').first()).toBeVisible();
    await expect(qoHistoryModal.getByTestId('qo-history-item-Superceded').first()).toBeVisible();
    await page.getByTestId('qo-close-history-btn').click();
    await expect(qoHistoryModal).toBeHidden({ timeout: 10000 });

    telemetry.assertClean();
  });
});
