import { expect, Page } from '@playwright/test';

export const API_URL = process.env.E2E_API_URL || 'http://127.0.0.1:5299';
export const BASE_URL = process.env.E2E_BASE_URL || 'http://127.0.0.1:5174';

export const TEST_ACCOUNTS = {
  QM: { employeeNumber: '41082', username: 'qm.dev', password: process.env.E2E_TEST_PASSWORD || 'ZuIso@2026!' },
  LEAD_AUDITOR: { employeeNumber: '42015', username: 'auditor.lead', password: process.env.E2E_TEST_PASSWORD || 'ZuIso@2026!' },
  QO_IT: { employeeNumber: '43108', username: 'qo.it', password: process.env.E2E_TEST_PASSWORD || 'ZuIso@2026!' },
  SAMER: { employeeNumber: '48920', username: 'samer.khaled', password: process.env.E2E_TEST_PASSWORD || 'ZuIso@2026!' },
};

export interface PageTelemetry {
  consoleErrors: string[];
  pageErrors: string[];
  serverErrors: { status: number; url: string }[];
  failedRequests: { url: string; reason: string }[];
  assertClean: () => void;
}

export function attachTelemetry(
  page: Page,
  options?: { allowHttpStatuses?: number[]; ignore404UrlPatterns?: RegExp[] }
): PageTelemetry {
  const consoleErrors: string[] = [];
  const pageErrors: string[] = [];
  const serverErrors: { status: number; url: string }[] = [];
  const failedRequests: { url: string; reason: string }[] = [];

  page.on('console', msg => {
    if (msg.type() === 'error') {
      const text = msg.text();
      // Browser logs expected 400/403/404 network error messages during negative API tests or expected 404 resource probes,
      // but uncaught React/runtime console errors or 500s should fail immediately.
      if (!text.includes('Failed to load resource: the server responded with a status of 4')) {
        consoleErrors.push(text);
      }
    }
  });

  page.on('pageerror', err => {
    pageErrors.push(String(err));
  });

  page.on('response', res => {
    const status = res.status();
    const url = res.url();
    if (status >= 500) {
      serverErrors.push({ status, url });
    }
    const isExpectedCapProjectionNotCreatedYet =
      status === 404 &&
      options?.ignore404UrlPatterns?.some(pattern => pattern.test(url));
    if (status === 404 && !options?.allowHttpStatuses?.includes(404) && !isExpectedCapProjectionNotCreatedYet) {
      failedRequests.push({ url, reason: `HTTP 404` });
    }
  });

  page.on('requestfailed', req => {
    const reason = req.failure()?.errorText || 'unknown failure';
    // Ignore aborted requests caused intentionally by immediate navigation or download stream handling
    if (!reason.includes('ERR_ABORTED')) {
      failedRequests.push({ url: req.url(), reason });
    }
  });

  return {
    consoleErrors,
    pageErrors,
    serverErrors,
    failedRequests,
    assertClean: () => {
      expect(serverErrors, `Unexpected 5xx HTTP responses: ${JSON.stringify(serverErrors)}`).toEqual([]);
      expect(pageErrors, `Uncaught page errors: ${JSON.stringify(pageErrors)}`).toEqual([]);
      expect(consoleErrors, `Console errors: ${JSON.stringify(consoleErrors)}`).toEqual([]);
      expect(failedRequests, `Failed requests: ${JSON.stringify(failedRequests)}`).toEqual([]);
    },
  };
}

export async function loginViaUi(page: Page, employeeNumber: string, password: string): Promise<void> {
  await page.goto('/');
  await expect(page.locator('#employeeNumber')).toBeVisible();
  await page.locator('#employeeNumber').fill(employeeNumber);
  await page.locator('#password').fill(password);
  await page.locator('button[type="submit"]').click();
  // Wait for either Arabic or English logout button / workspace header to confirm dashboard entered
  await expect(page.locator('button[title="تسجيل الخروج"], button[title="Sign Out"]')).toBeVisible({ timeout: 15_000 });
}

export async function getSessionJwt(page: Page): Promise<string> {
  const token = await page.evaluate(() => sessionStorage.getItem('zu_iso_jwt_token'));
  if (!token) {
    throw new Error('No JWT token found in sessionStorage');
  }
  return token;
}

export async function apiRequestAsUser(
  employeeNumber: string,
  password: string,
  method: 'GET' | 'POST' | 'PUT' | 'DELETE',
  path: string,
  body?: unknown
): Promise<{ status: number; json: any; text: string }> {
  const loginResp = await fetch(`${API_URL}/api/v1/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ employeeNumber, password }),
  });
  if (!loginResp.ok) {
    throw new Error(`API login failed for ${employeeNumber}: HTTP ${loginResp.status}`);
  }
  const loginData = (await loginResp.json()) as { accessToken: string };

  const resp = await fetch(`${API_URL}${path}`, {
    method,
    headers: {
      Authorization: `Bearer ${loginData.accessToken}`,
      ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}),
    },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });

  const text = await resp.text();
  let json: any = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = null;
  }
  return { status: resp.status, json, text };
}

export function createMinimalCleanPdfBuffer(label = 'ZU-ISO E2E Synthetic Evidence Document'): Buffer {
  const safeLabel = label.replace(/[()\\]/g, '');
  const contentStream = `BT /F1 12 Tf 72 720 Td (${safeLabel}) Tj ET`;
  const objs = [
    '1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n',
    '2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n',
    '3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>\nendobj\n',
    `4 0 obj\n<< /Length ${Buffer.byteLength(contentStream, 'ascii')} >>\nstream\n${contentStream}\nendstream\nendobj\n`,
    '5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n',
  ];

  let body = '%PDF-1.4\n';
  const offsets: number[] = [];
  for (const obj of objs) {
    offsets.push(Buffer.byteLength(body, 'ascii'));
    body += obj;
  }
  const xrefPos = Buffer.byteLength(body, 'ascii');
  body += `xref\n0 ${objs.length + 1}\n0000000000 65535 f \n`;
  for (const offset of offsets) {
    body += `${String(offset).padStart(10, '0')} 00000 n \n`;
  }
  body += `trailer\n<< /Size ${objs.length + 1} /Root 1 0 R >>\nstartxref\n${xrefPos}\n%%EOF\n`;
  return Buffer.from(body, 'ascii');
}

