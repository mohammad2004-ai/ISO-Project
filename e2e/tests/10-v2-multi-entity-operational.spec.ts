import { test, expect } from '@playwright/test';
import {
  TEST_ACCOUNTS,
  attachTelemetry,
  loginViaUi
} from '../helpers/fixtures';

test.describe('10. V2 Multi-Entity Operational Workflows & Per-College Scoping', () => {
  test('QM switches across all 8 V2 entities, isolates per-college audits (FAC_IT vs FAC_NURSING), and executes LIBRARY audit workflow', async ({ page }) => {
    const telemetry = attachTelemetry(page);
    await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

    // Navigate to Directory -> V2 Entities tab
    await page.getByTestId('nav-directory-tab').click();
    const v2Tab = page.getByTestId('nav-v2-entities-tab');
    await expect(v2Tab).toBeVisible();
    await v2Tab.click();

    // Verify all 8 entity tabs render
    const codes = [
      'HEALTH_CENTER',
      'COLLEGES',
      'LIBRARY',
      'COMPUTER_CENTER',
      'ADMISSIONS_REGISTRATION',
      'PROCUREMENT',
      'SCIENTIFIC_RESEARCH',
      'PRESIDENCY_DIWAN'
    ];
    for (const code of codes) {
      await expect(page.getByTestId(`v2-entity-tab-${code}`)).toBeVisible();
    }

    // 1. COLLEGES: verify distinct per-college selector (FAC_IT, FAC_NURSING, FAC_PHARMACY)
    await page.getByTestId('v2-entity-tab-COLLEGES').click();
    const facItBtn = page.getByTestId('v2-college-selector-FAC_IT');
    const facNursingBtn = page.getByTestId('v2-college-selector-FAC_NURSING');
    await expect(facItBtn).toBeVisible();
    await expect(facNursingBtn).toBeVisible();
    await expect(page.getByTestId('v2-college-selector-FAC_PHARMACY')).toBeVisible();

    // Schedule audit specifically for FAC_IT
    await facItBtn.click();
    await page.getByTestId('v2-schedule-audit-FAC_IT').click();
    const schedDialog = page.locator('form').filter({ hasText: /اعتماد وجدولة التدقيق|Schedule Audit/i }).first();
    await expect(schedDialog).toBeVisible();
    await schedDialog.locator('textarea').fill('FAC_IT isolated E2E audit');
    const submitBtn = schedDialog.locator('button[type="submit"]');
    await submitBtn.click();

    // Verify FAC_IT has >= 1 isolated audit, and FAC_NURSING still has 0
    await page.getByTestId('v2-subtab-audits').click();
    await expect(page.getByTestId('v2-operational-panel').getByText(/Isolated audits for this unit: [1-9]|عدد عمليات التدقيق المعزولة لهذه الوحدة: [1-9]/)).toBeVisible({ timeout: 15000 });
    await facNursingBtn.click();
    await expect(page.getByTestId('v2-operational-panel').getByText(/Isolated audits for this unit: 0|عدد عمليات التدقيق المعزولة لهذه الوحدة: 0/)).toBeVisible();

    // 2. LIBRARY: schedule audit, promote to Ready -> EvidenceCollection, and open Checklist + Report modals
    await page.getByTestId('v2-entity-tab-LIBRARY').click();
    await page.getByTestId('v2-schedule-audit-LIBRARY').click();
    await expect(schedDialog).toBeVisible();
    await schedDialog.locator('textarea').fill('LIBRARY isolated E2E audit');
    await submitBtn.click();

    const opPanel = page.getByTestId('v2-operational-panel');
    await expect(opPanel.getByText(/Isolated audits for this unit: [1-9]|عدد عمليات التدقيق المعزولة لهذه الوحدة: [1-9]/)).toBeVisible({ timeout: 15000 });

    // Promote Draft -> Ready if audit started in Draft (otherwise it starts in Ready when Lead Auditor is pre-selected)
    const promoteBtn = opPanel.getByRole('button', { name: /Promote|اعتماد T-01/i }).first();
    if (await promoteBtn.isVisible().catch(() => false)) {
      await promoteBtn.click();
      await page.locator('textarea').first().fill('Promoting LIBRARY audit to Ready');
      await page.getByRole('button', { name: /متابعة|Proceed|تأكيد/i }).click();
      await expect(opPanel.getByText('Ready')).toBeVisible({ timeout: 15000 });
    }

    // Start Evidence Collection (Ready -> EvidenceCollection)
    await opPanel.getByRole('button', { name: /Collect|بدء جمع الأدلة/i }).first().click();
    const ecModal = page.locator('div.fixed').last();
    await ecModal.locator('textarea').first().fill('Starting LIBRARY evidence collection');
    await ecModal.getByRole('button', { name: /التالي|Next|متابعة/i }).click();
    await ecModal.getByRole('button', { name: /تأكيد|بدء جمع الأدلة|Start|Confirm/i }).click();
    await expect(opPanel.getByText('EvidenceCollection').first()).toBeVisible({ timeout: 15000 });

    // Open Checklist modal directly from V2EntityWorkspace
    await opPanel.getByRole('button', { name: /Checklist|قائمة التحقق/i }).first().click();
    await expect(page.getByText(/قائمة التحقق|Official University Checklist/i).first()).toBeVisible({ timeout: 15000 });
    await page.keyboard.press('Escape').catch(() => {});
    const closeBtn = page.getByRole('button', { name: /إغلاق|Close/i }).first();
    if (await closeBtn.isVisible().catch(() => false)) {
      await closeBtn.click();
    }

    telemetry.assertClean();
  });
});
