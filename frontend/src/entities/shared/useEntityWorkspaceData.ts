import { useCallback, useEffect, useMemo, useState } from 'react';
import {
  fetchEntityRequirementsGuide,
  fetchPolicies,
  fetchV2EvidenceOverview,
  fetchV2Findings,
  fetchV2Reports,
  listSubmissions
} from '../../services/api';
import type {
  AuditItem,
  InstitutionalChecklistCatalogDto,
  OrganizationalUnit,
  PolicyDto,
  SubmissionRequestSummaryDto,
  V2CrossEntityEvidenceOverviewDto,
  V2CrossEntityFindingDto,
  V2CrossEntityReportItemDto
} from '../../types/api';
import type { EntityWorkspaceDataState } from '../registry/entityWorkspaceTypes';

export function useEntityWorkspaceData(
  unit: OrganizationalUnit,
  audits: AuditItem[],
  isQualityManager: boolean,
  isRepresentative: boolean
): EntityWorkspaceDataState {
  const [catalog, setCatalog] = useState<InstitutionalChecklistCatalogDto | null>(null);
  const [catalogLoading, setCatalogLoading] = useState<boolean>(true);
  const [catalogError, setCatalogError] = useState<string | null>(null);

  const [unitPolicies, setUnitPolicies] = useState<PolicyDto[]>([]);
  const [policiesUnavailableForRole, setPoliciesUnavailableForRole] = useState<boolean>(false);
  const [unitSubmissions, setUnitSubmissions] = useState<SubmissionRequestSummaryDto[]>([]);
  const [unitFindings, setUnitFindings] = useState<V2CrossEntityFindingDto[]>([]);
  const [unitEvidence, setUnitEvidence] = useState<V2CrossEntityEvidenceOverviewDto | null>(null);
  const [unitReports, setUnitReports] = useState<V2CrossEntityReportItemDto[]>([]);
  const [opsDataLoading, setOpsDataLoading] = useState<boolean>(true);
  const [opsDataError, setOpsDataError] = useState<string | null>(null);
  const [reloadNonce, setReloadNonce] = useState<number>(0);

  const unitAudits = useMemo(
    () => audits.filter((a) => a.organizationalUnitId === unit.id || a.organizationalUnitCode === unit.code),
    [audits, unit.id, unit.code]
  );

  const refresh = useCallback(() => {
    setReloadNonce((n) => n + 1);
  }, []);

  useEffect(() => {
    let active = true;
    setCatalogLoading(true);
    setCatalogError(null);

    fetchEntityRequirementsGuide(unit.code)
      .then((data) => {
        if (active) setCatalog(data);
      })
      .catch((err: unknown) => {
        if (active) {
          setCatalog(null);
          setCatalogError(err instanceof Error ? err.message : 'Failed to load entity requirements guide');
        }
      })
      .finally(() => {
        if (active) setCatalogLoading(false);
      });

    return () => {
      active = false;
    };
  }, [unit.code, reloadNonce]);

  useEffect(() => {
    let active = true;
    setOpsDataLoading(true);
    setOpsDataError(null);
    setPoliciesUnavailableForRole(!isQualityManager && isRepresentative);

    const loadOps = async () => {
      try {
        const subsPromise = listSubmissions({}).catch(() => [] as SubmissionRequestSummaryDto[]);
        if (isQualityManager) {
          const [pols, subs, finds, ev, reps] = await Promise.all([
            fetchPolicies({ unitCode: unit.code }).catch(() => [] as PolicyDto[]),
            subsPromise,
            fetchV2Findings({ unitId: unit.id }).catch(() => [] as V2CrossEntityFindingDto[]),
            fetchV2EvidenceOverview({ unitId: unit.id }).catch(() => null),
            fetchV2Reports({ unitId: unit.id }).catch(() => [] as V2CrossEntityReportItemDto[])
          ]);
          if (!active) return;
          setUnitPolicies(pols);
          setUnitSubmissions(subs.filter((s) => s.organizationalUnitId === unit.id));
          setUnitFindings(finds);
          setUnitEvidence(ev);
          setUnitReports(reps);
        } else {
          const subs = await subsPromise;
          if (!active) return;
          setUnitPolicies([]);
          setUnitSubmissions(subs.filter((s) => s.organizationalUnitId === unit.id));
          setUnitFindings([]);
          setUnitEvidence(null);
          setUnitReports([]);
        }
      } catch (err: unknown) {
        if (active) {
          setOpsDataError(err instanceof Error ? err.message : 'Failed to load unit operational records');
        }
      } finally {
        if (active) setOpsDataLoading(false);
      }
    };

    loadOps();
    return () => {
      active = false;
    };
  }, [unit.id, unit.code, isQualityManager, isRepresentative, reloadNonce]);

  return {
    catalog,
    catalogLoading,
    catalogError,
    unitAudits,
    unitPolicies,
    policiesUnavailableForRole,
    unitSubmissions,
    unitFindings,
    unitEvidence,
    unitReports,
    opsDataLoading,
    opsDataError,
    refresh
  };
}
