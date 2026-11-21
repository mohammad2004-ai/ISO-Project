import * as fs from 'node:fs';
import * as path from 'node:path';
import { test, expect } from '@playwright/test';
import {
  TEST_ACCOUNTS,
  attachTelemetry,
  loginViaUi
} from '../helpers/fixtures';
import { closeDbPools } from '../helpers/db';

const SCREENSHOT_DIR = path.resolve(process.cwd(), 'test-results', 'screenshots');

test.describe('04. Arabic RTL / English LTR Bilingual Layout & Visual Responsive Verification', () => {
  test.beforeAll(() => {
    fs.mkdirSync(SCREENSHOT_DIR, { recursive: true });
  });

  test.afterAll(async () => {
    await closeDbPools();
  });

  for (const viewport of [
    { name: 'desktop-1440', width: 1440, height: 900 },
    { name: 'laptop-1024', width: 1024, height: 768 }
  ]) {
    test(`renders all tabs cleanly without overflow in Arabic RTL and English LTR at ${viewport.name}`, async ({ page }) => {
      await page.setViewportSize({ width: viewport.width, height: viewport.height });
      const telemetry = attachTelemetry(page);

      await loginViaUi(page, TEST_ACCOUNTS.QM.employeeNumber, TEST_ACCOUNTS.QM.password);

      // Default Arabic RTL
      const rtlDir = await page.evaluate(() => document.documentElement.dir || document.querySelector('[dir]')?.getAttribute('dir'));
      expect(rtlDir).toBe('rtl');

      const assertNoHorizontalOverflow = async (label: string) => {
        const metrics = await page.evaluate(() => ({
          scrollWidth: document.documentElement.scrollWidth,
          innerWidth: window.innerWidth
        }));
        expect(metrics.scrollWidth, `Horizontal overflow on ${label} (${viewport.name})`).toBeLessThanOrEqual(metrics.innerWidth + 2);
      };

      const tabs: Array<{ name: RegExp; key: string }> = [
        { name: /لوحة تحكم|Dashboard/i, key: 'dashboard' },
        { name: /عمليات التدقيق|Audits/i, key: 'audits' },
        { name: /المعايير القياسية|Standards/i, key: 'standards' },
        { name: /السياسات|Policies/i, key: 'policies' },
        { name: /المكلّف برفع تقارير المركز الصحي|Health Center Submission Officer/i, key: 'submission-officer' },
        { name: /مسؤولو الجودة والتكليف|Quality Officers/i, key: 'quality-officers' },
        { name: /الهيكل المؤسسي|Units/i, key: 'units' }
      ];

      for (const tab of tabs) {
        await page.getByRole('button', { name: tab.name }).first().click();
        await page.waitForLoadState('networkidle');
        await assertNoHorizontalOverflow(`rtl-${tab.key}`);
        if (viewport.name === 'desktop-1440') {
          await page.screenshot({ path: path.join(SCREENSHOT_DIR, `rtl-${tab.key}-${viewport.name}.png`), fullPage: false });
        }
      }

      // Toggle to English LTR
      await page.locator('button[title*="تبديل اللغة"], button[title*="Toggle Language"]').click();
      await page.waitForFunction(() => (document.documentElement.dir || document.querySelector('[dir]')?.getAttribute('dir')) === 'ltr');

      for (const tab of tabs) {
        await page.getByRole('button', { name: tab.name }).first().click();
        await page.waitForLoadState('networkidle');
        await assertNoHorizontalOverflow(`ltr-${tab.key}`);
        if (viewport.name === 'desktop-1440') {
          await page.screenshot({ path: path.join(SCREENSHOT_DIR, `ltr-${tab.key}-${viewport.name}.png`), fullPage: false });
        }
      }

      // Toggle back to Arabic RTL cleanly
      await page.locator('button[title*="تبديل اللغة"], button[title*="Toggle Language"]').click();
      await page.waitForFunction(() => (document.documentElement.dir || document.querySelector('[dir]')?.getAttribute('dir')) === 'rtl');

      telemetry.assertClean();
    });
  }
});
