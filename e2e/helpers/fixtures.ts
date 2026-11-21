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

export function createSearchableArabicPdfBuffer(arabicLogicalText: string, asciiDistinctiveText: string): Buffer {
  const arVisual = Array.from(arabicLogicalText).reverse().join('');
  const safeAscii = asciiDistinctiveText.replace(/[()\\]/g, '');

  const uniqueChars: string[] = [];
  const seen = new Set<string>();
  for (const ch of arVisual + safeAscii) {
    if (!seen.has(ch)) {
      seen.add(ch);
      uniqueChars.push(ch);
    }
  }
  if (uniqueChars.length > 250) {
    throw new Error('createSearchableArabicPdfBuffer supports at most 250 unique glyphs.');
  }

  const charToCode = new Map<string, number>();
  uniqueChars.forEach((ch, idx) => charToCode.set(ch, idx + 1));

  const encodeHex = (text: string) =>
    Array.from(text)
      .map(ch => charToCode.get(ch)!.toString(16).padStart(2, '0').toUpperCase())
      .join('');

  const bfcharLines = uniqueChars
    .map(ch => {
      const codeHex = charToCode.get(ch)!.toString(16).padStart(2, '0').toUpperCase();
      const unicodeHex = ch.charCodeAt(0).toString(16).padStart(4, '0').toUpperCase();
      return `<${codeHex}> <${unicodeHex}>`;
    })
    .join('\n');

  const cmapStream =
    '/CIDInit /ProcSet findresource begin\n' +
    '12 dict begin\n' +
    'begincmap\n' +
    '/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n' +
    '/CMapName /Custom-UTF16 def\n' +
    '/CMapType 2 def\n' +
    '1 begincodespacerange\n' +
    '<00> <FF>\n' +
    'endcodespacerange\n' +
    `${uniqueChars.length} beginbfchar\n` +
    `${bfcharLines}\n` +
    'endbfchar\n' +
    'endcmap\n' +
    'CMapName currentdict /CMap defineresource pop\n' +
    'end\n' +
    'end';

  const contentStream =
    `BT /F1 12 Tf 72 740 Td <${encodeHex(arVisual)}> Tj 0 -18 Td <${encodeHex(safeAscii)}> Tj ET`;

  const objs = [
    '1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n',
    '2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n',
    '3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>\nendobj\n',
    `4 0 obj\n<< /Length ${Buffer.byteLength(contentStream, 'ascii')} >>\nstream\n${contentStream}\nendstream\nendobj\n`,
    '5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /ToUnicode 6 0 R >>\nendobj\n',
    `6 0 obj\n<< /Length ${Buffer.byteLength(cmapStream, 'ascii')} >>\nstream\n${cmapStream}\nendstream\nendobj\n`,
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

function crc32(buf: Buffer): number {
  let crc = 0xffffffff;
  for (let i = 0; i < buf.length; i++) {
    crc ^= buf[i];
    for (let j = 0; j < 8; j++) {
      crc = (crc >>> 1) ^ (crc & 1 ? 0xedb88320 : 0);
    }
  }
  return (crc ^ 0xffffffff) >>> 0;
}

function escapeXml(value: string): string {
  return value
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&apos;');
}

export function createMinimalDocxWithTableBuffer(cellText: string, runTag: string): Buffer {
  const safeCell = escapeXml(`${cellText} PHYSICAL-DOCX-TABLE-CELL-PROOF-${runTag}`);
  const safeTag = escapeXml(runTag);

  const entries: Array<{ name: string; data: Buffer }> = [
    {
      name: '[Content_Types].xml',
      data: Buffer.from(
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' +
          '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">' +
          '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>' +
          '<Default Extension="xml" ContentType="application/xml"/>' +
          '<Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>' +
          '</Types>',
        'utf8'
      ),
    },
    {
      name: '_rels/.rels',
      data: Buffer.from(
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' +
          '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">' +
          '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>' +
          '</Relationships>',
        'utf8'
      ),
    },
    {
      name: 'word/document.xml',
      data: Buffer.from(
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' +
          '<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">' +
          '<w:body>' +
          `<w:p><w:r><w:t>ZU Health Center Evidence Table ${safeTag}</w:t></w:r></w:p>` +
          '<w:tbl>' +
          '<w:tr><w:tc><w:p><w:r><w:t>Requirement</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Evidence Record</w:t></w:r></w:p></w:tc></w:tr>' +
          `<w:tr><w:tc><w:p><w:r><w:t>SYNTH-REQ-01</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>${safeCell}</w:t></w:r></w:p></w:tc></w:tr>` +
          '</w:tbl>' +
          '</w:body>' +
          '</w:document>',
        'utf8'
      ),
    },
  ];

  const localParts: Buffer[] = [];
  const centralParts: Buffer[] = [];
  let offset = 0;

  for (const entry of entries) {
    const nameBuf = Buffer.from(entry.name, 'utf8');
    const crc = crc32(entry.data);
    const size = entry.data.length;

    const localHeader = Buffer.alloc(30);
    localHeader.writeUInt32LE(0x04034b50, 0);
    localHeader.writeUInt16LE(20, 4); // version needed
    localHeader.writeUInt16LE(0x0800, 6); // UTF-8 filename flag
    localHeader.writeUInt16LE(0, 8); // stored (no compression)
    localHeader.writeUInt16LE(0, 10);
    localHeader.writeUInt16LE(0, 12);
    localHeader.writeUInt32LE(crc, 14);
    localHeader.writeUInt32LE(size, 18);
    localHeader.writeUInt32LE(size, 22);
    localHeader.writeUInt16LE(nameBuf.length, 26);
    localHeader.writeUInt16LE(0, 28);

    const centralHeader = Buffer.alloc(46);
    centralHeader.writeUInt32LE(0x02014b50, 0);
    centralHeader.writeUInt16LE(20, 4);
    centralHeader.writeUInt16LE(20, 6);
    centralHeader.writeUInt16LE(0x0800, 8);
    centralHeader.writeUInt16LE(0, 10);
    centralHeader.writeUInt16LE(0, 12);
    centralHeader.writeUInt16LE(0, 14);
    centralHeader.writeUInt32LE(crc, 16);
    centralHeader.writeUInt32LE(size, 20);
    centralHeader.writeUInt32LE(size, 24);
    centralHeader.writeUInt16LE(nameBuf.length, 28);
    centralHeader.writeUInt16LE(0, 30);
    centralHeader.writeUInt16LE(0, 32);
    centralHeader.writeUInt16LE(0, 34);
    centralHeader.writeUInt16LE(0, 36);
    centralHeader.writeUInt32LE(0, 38);
    centralHeader.writeUInt32LE(offset, 42);

    localParts.push(localHeader, nameBuf, entry.data);
    centralParts.push(centralHeader, nameBuf);
    offset += localHeader.length + nameBuf.length + entry.data.length;
  }

  const centralDir = Buffer.concat(centralParts);
  const eocd = Buffer.alloc(22);
  eocd.writeUInt32LE(0x06054b50, 0);
  eocd.writeUInt16LE(0, 4);
  eocd.writeUInt16LE(0, 6);
  eocd.writeUInt16LE(entries.length, 8);
  eocd.writeUInt16LE(entries.length, 10);
  eocd.writeUInt32LE(centralDir.length, 12);
  eocd.writeUInt32LE(offset, 16);
  eocd.writeUInt16LE(0, 20);

  return Buffer.concat([...localParts, centralDir, eocd]);
}

