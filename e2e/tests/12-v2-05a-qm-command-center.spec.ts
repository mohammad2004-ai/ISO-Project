import * as fs from 'node:fs';
import * as path from 'node:path';
import { test, expect } from '@playwright/test';
import { attachTelemetry, loginViaUi, TEST_ACCOUNTS } from '../helpers/fixtures';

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

const SCREENSHOT_DIR = path.resolve(__dirname, '..', 'test-results', 'v2-05a-screenshots');

test.describe('12. V2-05-A Quality Manager University Command Center & Entity Integration', () => {
  test('QM logs in with synthetic 9901, inspects 16 colleges + HC, verifies cross-entity isolation, workflows, and RTL/LTR', async ({ page }) => {
    fs.mkdirSync(SCREENSHOT_DIR, { recursive: true });
    const telemetry = attachTelemetry(page);

    // 1. Login via real UI using synthetic Quality Manager 9901
    await loginViaUi(page, '9901', TEST_ACCOUNTS.QM.password);

    // 2. Open university-wide command center
    const cmdCenter = page.getByTestId('qm-command-center');
    await expect(cmdCenter).toBeVisible();
    await expect(page.getByTestId('kpi-total-entities')).toHaveText('23');
    await expect(page.getByTestId('kpi-total-colleges')).toHaveText('16');

    // 3. Verify all 16 colleges appear independently + Health Center + Library
    for (const code of ALL_16_COLLEGE_CODES) {
      await expect(page.getByTestId(`qm-entity-card-${code}`)).toBeVisible();
    }
    await expect(page.getByTestId('qm-entity-card-HEALTH_CENTER')).toBeVisible();
    await expect(page.getByTestId('qm-entity-card-LIBRARY')).toBeVisible();
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, '01-qm-command-center-rtl.png'), fullPage: true });

    // 4. Search for Faculty of Arts & open it
    await page.getByTestId('qm-entity-search-input').fill('FAC_ARTS');
    await expect(page.getByTestId('qm-entity-card-FAC_ARTS')).toBeVisible();
    await expect(page.getByTestId('qm-entity-card-FAC_SHARIA')).toHaveCount(0);

    // 5. Open Faculty of Arts workspace & verify identity
    await page.getByTestId('qm-open-entity-FAC_ARTS').click();
    await expect(page.getByTestId('v2-entity-workspace')).toBeVisible();
    await expect(page.getByText('FAC_ARTS').first()).toBeVisible();
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, '02-fac-arts-workspace.png'), fullPage: true });

    // 6. Return to university-wide dashboard
    await page.getByTestId('v2-return-to-command-center').click();
    await expect(page.getByTestId('qm-command-center')).toBeVisible();

    // 7. Open Faculty of Information Technology (FAC_IT) & verify isolated identity
    await page.getByTestId('qm-open-entity-FAC_IT').click();
    await expect(page.getByTestId('v2-entity-workspace')).toBeVisible();
    await expect(page.getByText('FAC_IT').first()).toBeVisible();
    await page.getByTestId('v2-subtab-findings').click();
    await expect(page.getByTestId('v2-entity-findings-panel')).toBeVisible();
    await page.getByTestId('v2-subtab-reports').click();
    await expect(page.getByTestId('v2-entity-reports-panel')).toBeVisible();

    // 8. Return & open Faculty of Graduate Studies (FAC_GRADUATE_STUDIES)
    await page.getByTestId('v2-return-to-command-center').click();
    await page.getByTestId('qm-open-entity-FAC_GRADUATE_STUDIES').click();
    await expect(page.getByText('FAC_GRADUATE_STUDIES').first()).toBeVisible();

    // 9. Return & open Zarqa Technical College (FAC_TECHNICAL_COLLEGE)
    await page.getByTestId('v2-return-to-command-center').click();
    await page.getByTestId('qm-open-entity-FAC_TECHNICAL_COLLEGE').click();
    await expect(page.getByText('FAC_TECHNICAL_COLLEGE').first()).toBeVisible();

    // 10. Return & open Health Center (HEALTH_CENTER)
    await page.getByTestId('v2-return-to-command-center').click();
    await page.getByTestId('qm-open-entity-HEALTH_CENTER').click();
    await expect(page.getByText('HEALTH_CENTER').first()).toBeVisible();
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, '03-health-center-workspace.png'), fullPage: true });

    // 11. Return to Command Center and test Findings, Evidence, Reports, Submissions workflows
    await page.getByTestId('v2-return-to-command-center').click();
    await page.getByTestId('qm-view-tab-findings').click();
    await expect(page.getByTestId('qm-cross-findings-panel')).toBeVisible();
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, '04-cross-entity-findings.png'), fullPage: true });

    await page.getByTestId('qm-view-tab-evidence').click();
    await expect(page.getByTestId('qm-cross-evidence-panel')).toBeVisible();

    await page.getByTestId('qm-view-tab-reports').click();
    await expect(page.getByTestId('qm-cross-reports-panel')).toBeVisible();

    await page.getByTestId('nav-submissions-tab').click();
    await expect(page.getByTestId('qm-submissions-view')).toBeVisible();

    // 12. Switch to English LTR on Command Center & capture screenshot
    await page.getByTitle('تبديل اللغة / Toggle Language').click();
    await page.getByText('Quality Manager Dashboard').click();
    await expect(page.getByText('University-Wide Quality Manager Command Center')).toBeVisible();
    await page.screenshot({ path: path.join(SCREENSHOT_DIR, '05-qm-command-center-ltr.png'), fullPage: true });

    telemetry.assertClean();
  });
});
