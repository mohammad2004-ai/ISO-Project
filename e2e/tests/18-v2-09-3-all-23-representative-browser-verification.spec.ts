import { test, expect } from '@playwright/test';
import { API_URL, TEST_ACCOUNTS, attachTelemetry, getSessionJwt, loginViaUi } from '../helpers/fixtures';

const AUTHORITATIVE_23_CODES = [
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
  'FAC_TECHNICAL_COLLEGE',
  'HEALTH_CENTER',
  'LIBRARY',
  'COMPUTER_CENTER',
  'ADMISSIONS_REGISTRATION',
  'PROCUREMENT',
  'SCIENTIFIC_RESEARCH',
  'PRESIDENCY_DIWAN',
] as const;

interface OverviewEntity {
  unitId: string;
  code: string;
  nameAr: string;
  nameEn: string;
  category: string;
}

test.describe('18. TASK V2-09.3 — All 23 Representative Browser Sessions & Strict Isolation', () => {
  test('authenticates all 23 operational representatives in browser, verifies dedicated workspace, submission portal, and strict API isolation', async ({ page, request }) => {
    test.setTimeout(300_000);
    const telemetry = attachTelemetry(page);

    // 1. Verify authoritative 23-entity backend inventory (16 colleges + 7 admin/service, excluding 2 structural units)
    const qmLogin = await request.post(`${API_URL}/api/v1/auth/login`, {
      data: { employeeNumber: TEST_ACCOUNTS.QM.employeeNumber, password: TEST_ACCOUNTS.QM.password },
    });
    expect(qmLogin.ok(), 'QM login failed').toBeTruthy();
    const qmToken = (await qmLogin.json()).accessToken as string;

    const overviewRes = await request.get(`${API_URL}/api/v1/dashboard/v2/overview`, {
      headers: { Authorization: `Bearer ${qmToken}` },
    });
    expect(overviewRes.ok()).toBeTruthy();
    const overview = (await overviewRes.json()) as { entities: OverviewEntity[] };
    expect(overview.entities).toHaveLength(23);

    const unitsRes = await request.get(`${API_URL}/api/v1/organization/units`, {
      headers: { Authorization: `Bearer ${qmToken}` },
    });
    expect(unitsRes.ok()).toBeTruthy();
    const allUnits = (await unitsRes.json()) as Array<{ code: string }>;
    expect(allUnits).toHaveLength(25);

    const entityByCode = new Map<string, OverviewEntity>(overview.entities.map((e) => [e.code, e]));
    for (const code of AUTHORITATIVE_23_CODES) {
      expect(entityByCode.has(code), `Missing authoritative operational entity ${code}`).toBe(true);
    }

    // 2. Resolve active representative assignments from authoritative governance endpoints
    const unitRepsRes = await request.get(`${API_URL}/api/v1/unit-representatives`, {
      headers: { Authorization: `Bearer ${qmToken}` },
    });
    expect(unitRepsRes.ok()).toBeTruthy();
    const unitRepsData = (await unitRepsRes.json()) as {
      activeAssignments: Array<{
        unitCode: string;
        isActive: boolean;
        employeeNumber?: string | null;
        username?: string | null;
        roleName: string;
        revokedAtUtc?: string | null;
      }>;
    };

    const hcStateRes = await request.get(`${API_URL}/api/v1/health-center-rep`, {
      headers: { Authorization: `Bearer ${qmToken}` },
    });
    expect(hcStateRes.ok()).toBeTruthy();
    let hcState = (await hcStateRes.json()) as {
      hasActiveRep?: boolean;
      employeeNumber?: string | null;
      userId?: string | null;
    };

    if (!hcState.hasActiveRep || !hcState.employeeNumber) {
      const candidatesRes = await request.get(`${API_URL}/api/v1/health-center-rep/candidates`, {
        headers: { Authorization: `Bearer ${qmToken}` },
      });
      expect(candidatesRes.ok()).toBeTruthy();
      const candidates = (await candidatesRes.json()) as Array<{
        id: string;
        employeeNumber?: string | null;
        hasQualityOfficerRole?: boolean;
        hasQualityManagerRole?: boolean;
      }>;
      const candidate =
        candidates.find((c) => c.employeeNumber === TEST_ACCOUNTS.SAMER.employeeNumber) ??
        candidates.find((c) => c.employeeNumber && !c.hasQualityOfficerRole && !c.hasQualityManagerRole);
      expect(candidate, 'No eligible V1 Health Center representative candidate found').toBeTruthy();
      const assignRes = await request.post(`${API_URL}/api/v1/health-center-rep/assign`, {
        headers: { Authorization: `Bearer ${qmToken}` },
        data: { userId: candidate!.id, reason: 'Assign active V1 HC Rep for TASK V2-09.3 browser matrix' },
      });
      expect(assignRes.ok(), 'Failed to assign V1 HC Rep').toBeTruthy();
      hcState = await (
        await request.get(`${API_URL}/api/v1/health-center-rep`, {
          headers: { Authorization: `Bearer ${qmToken}` },
        })
      ).json();
    }

    const hcEmp = hcState.employeeNumber;
    expect(hcEmp, 'Active V1 HEALTH_CENTER representative employee number must exist').toBeTruthy();

    // 3. Create disposable foreign submission + attachment on FAC_IT and LIBRARY for 403 cross-entity detail/download checks
    const standards = (await (
      await request.get(`${API_URL}/api/v1/standards`, { headers: { Authorization: `Bearer ${qmToken}` } })
    ).json()) as Array<{ id: string }>;
    const tag = Date.now().toString().slice(-6);

    const createForeignSample = async (targetCode: string, repEmp: string) => {
      const targetUnit = entityByCode.get(targetCode)!;
      const auditRes = await request.post(`${API_URL}/api/v1/audits`, {
        headers: { Authorization: `Bearer ${qmToken}` },
        data: {
          organizationalUnitId: targetUnit.unitId,
          isoStandardId: standards[0].id,
          startDate: new Date(Date.now() + 86_400_000).toISOString(),
          endDate: new Date(Date.now() + 864_000_000).toISOString(),
          idempotencyKey: `E2E_V2093_${targetCode}_${tag}`,
        },
      });
      expect(auditRes.ok(), `Failed to create audit for ${targetCode}`).toBeTruthy();
      const audit = (await auditRes.json()) as { id: string };

      const subRes = await request.post(`${API_URL}/api/v1/submissions`, {
        headers: { Authorization: `Bearer ${qmToken}` },
        data: {
          auditId: audit.id,
          title: `Foreign Isolation Probe ${targetCode} ${tag}`,
          description: 'Disposable isolation probe',
        },
      });
      expect(subRes.ok(), `Failed to create submission for ${targetCode}`).toBeTruthy();
      const sub = (await subRes.json()) as { request: { id: string } };

      const repLogin = await request.post(`${API_URL}/api/v1/auth/login`, {
        data: { employeeNumber: repEmp, password: TEST_ACCOUNTS.QM.password },
      });
      expect(repLogin.ok()).toBeTruthy();
      const repToken = (await repLogin.json()).accessToken as string;

      const attRes = await request.post(`${API_URL}/api/v1/submissions/${sub.request.id}/attachments`, {
        headers: { Authorization: `Bearer ${repToken}` },
        multipart: {
          file: {
            name: `${targetCode.toLowerCase()}-probe-${tag}.pdf`,
            mimeType: 'application/pdf',
            buffer: Buffer.from('%PDF-1.4\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF'),
          },
        },
      });
      expect(attRes.ok(), `Failed to upload foreign probe attachment for ${targetCode}`).toBeTruthy();
      const att = (await attRes.json()) as { id: string };
      return { requestId: sub.request.id, attachmentId: att.id, unitId: targetUnit.unitId, code: targetCode };
    };

    const itAssignment = unitRepsData.activeAssignments.find(
      (a) => a.unitCode === 'FAC_IT' && a.isActive && !a.revokedAtUtc && a.roleName === 'ROLE_UNIT_REPRESENTATIVE'
    );
    const libAssignment = unitRepsData.activeAssignments.find(
      (a) => a.unitCode === 'LIBRARY' && a.isActive && !a.revokedAtUtc && a.roleName === 'ROLE_UNIT_REPRESENTATIVE'
    );
    expect(itAssignment?.employeeNumber).toBeTruthy();
    expect(libAssignment?.employeeNumber).toBeTruthy();

    const itForeignProbe = await createForeignSample('FAC_IT', itAssignment!.employeeNumber!);
    const libForeignProbe = await createForeignSample('LIBRARY', libAssignment!.employeeNumber!);

    // 4. Execute all 23 authenticated browser representative sessions sequentially
    const verifiedEntities: string[] = [];

    for (const code of AUTHORITATIVE_23_CODES) {
      const entityMeta = entityByCode.get(code)!;
      let repEmp: string;

      if (code === 'HEALTH_CENTER') {
        repEmp = hcEmp!;
      } else {
        const assignment = unitRepsData.activeAssignments.find(
          (a) => a.unitCode === code && a.isActive && !a.revokedAtUtc && a.roleName === 'ROLE_UNIT_REPRESENTATIVE'
        );
        expect(assignment?.employeeNumber, `Missing active ROLE_UNIT_REPRESENTATIVE assignment for ${code}`).toBeTruthy();
        repEmp = assignment!.employeeNumber!;
      }

      // Step 1: Real browser login
      await loginViaUi(page, repEmp, TEST_ACCOUNTS.QM.password);
      const browserToken = await getSessionJwt(page);

      const meRes = await request.get(`${API_URL}/api/v1/auth/me`, {
        headers: { Authorization: `Bearer ${browserToken}` },
      });
      expect(meRes.ok()).toBeTruthy();
      const me = (await meRes.json()) as { employeeNumber: string; roles: string[]; assignedUnitCode?: string | null };
      expect(me.employeeNumber).toBe(repEmp);

      if (code === 'HEALTH_CENTER') {
        expect(me.roles).toContain('ROLE_HEALTH_CENTER_REP');
        // Step 2 & 3: V1 Health Center Representative Portal
        const hcPortal = page.getByTestId('hc-submissions-workspace');
        await expect(hcPortal).toBeVisible({ timeout: 15_000 });
        await expect(page.getByTestId('unit-submissions-code-badge')).toHaveText('HEALTH_CENTER');
        await expect(hcPortal).toContainText(entityMeta.nameAr);
        await expect(page.getByTestId('unit-submissions-error')).toHaveCount(0);
        await expect(page.getByTestId('unit-submissions-forbidden')).toHaveCount(0);
      } else {
        expect(me.roles).toContain('ROLE_UNIT_REPRESENTATIVE');

        // Step 2: Dedicated V2 Entity Workspace
        const ws = page.getByTestId(`dedicated-workspace-${code}`);
        await expect(ws).toBeVisible({ timeout: 15_000 });
        await expect(ws).toHaveAttribute('dir', 'rtl');
        await expect(ws).toContainText(code);
        await expect(ws).toContainText(entityMeta.nameAr);
        await expect(ws).not.toContainText('HEALTH_CENTER');

        // Step 4: Operational tabs
        await page.getByTestId('v2-subtab-overview').click();
        await expect(page.getByTestId('v2-overview-summary')).toBeVisible();

        await page.getByTestId('v2-subtab-audits').click();
        await expect(page.getByTestId('v2-operational-panel')).toContainText(code);

        await page.getByTestId('v2-subtab-checklist').click();
        await expect(page.getByTestId('dedicated-workspace-' + code)).toContainText(code);

        // Step 3: Entity-aware Submission Portal
        await page.getByTestId('v2-subtab-submissions').click();
        const subWs = page.getByTestId(`unit-submissions-workspace-${code}`);
        await expect(subWs).toBeVisible({ timeout: 15_000 });
        await expect(page.getByTestId('unit-submissions-code-badge')).toHaveText(code);
        await expect(subWs).toContainText(entityMeta.nameAr);
        await expect(subWs).not.toContainText('HEALTH_CENTER');
        await expect(page.getByTestId('unit-submissions-error')).toHaveCount(0);
        await expect(page.getByTestId('unit-submissions-forbidden')).toHaveCount(0);

        // Verify English LTR name
        await page.locator('button[title*="تبديل اللغة"], button[title*="Toggle Language"]').click();
        await expect(ws).toHaveAttribute('dir', 'ltr');
        await expect(ws).toContainText(entityMeta.nameEn);
        await page.locator('button[title*="تبديل اللغة"], button[title*="Toggle Language"]').click();
        await expect(ws).toHaveAttribute('dir', 'rtl');
      }

      // Step 5: Direct API isolation checks using the browser session token
      const ownGuide = await request.get(`${API_URL}/api/v1/checklist/entities/${code}/guide`, {
        headers: { Authorization: `Bearer ${browserToken}` },
      });
      expect(ownGuide.status(), `${code} own guide`).toBe(200);

      const ownSubs = await request.get(`${API_URL}/api/v1/submissions?unitId=${entityMeta.unitId}`, {
        headers: { Authorization: `Bearer ${browserToken}` },
      });
      expect(ownSubs.status(), `${code} own submissions`).toBe(200);

      const foreignProbe = code === 'FAC_IT' ? libForeignProbe : itForeignProbe;
      expect(
        (
          await request.get(`${API_URL}/api/v1/checklist/entities/${foreignProbe.code}/guide`, {
            headers: { Authorization: `Bearer ${browserToken}` },
          })
        ).status(),
        `${code} foreign guide`
      ).toBe(403);

      expect(
        (
          await request.get(`${API_URL}/api/v1/submissions?unitId=${foreignProbe.unitId}`, {
            headers: { Authorization: `Bearer ${browserToken}` },
          })
        ).status(),
        `${code} foreign submissions`
      ).toBe(403);

      expect(
        (
          await request.get(`${API_URL}/api/v1/submissions/${foreignProbe.requestId}`, {
            headers: { Authorization: `Bearer ${browserToken}` },
          })
        ).status(),
        `${code} foreign submission detail`
      ).toBe(403);

      expect(
        (
          await request.get(
            `${API_URL}/api/v1/submissions/${foreignProbe.requestId}/attachments/${foreignProbe.attachmentId}/download`,
            { headers: { Authorization: `Bearer ${browserToken}` } }
          )
        ).status(),
        `${code} foreign attachment download`
      ).toBe(403);

      expect(
        (
          await request.get(`${API_URL}/api/v1/dashboard/v2/overview`, {
            headers: { Authorization: `Bearer ${browserToken}` },
          })
        ).status(),
        `${code} QM overview`
      ).toBe(403);

      // Step 6: Clean logout & session reset
      await page.locator('button[title*="تسجيل الخروج"], button[title*="Sign Out"]').click();
      await expect(page.locator('#employeeNumber')).toBeVisible({ timeout: 10_000 });
      const remainingToken = await page.evaluate(() => sessionStorage.getItem('zu_iso_jwt_token'));
      expect(remainingToken).toBeNull();

      verifiedEntities.push(code);
    }

    expect(verifiedEntities).toHaveLength(23);
    telemetry.assertClean();
  });
});
