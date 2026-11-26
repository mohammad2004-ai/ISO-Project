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
import type { DomainLoadState, EntityWorkspaceDataState } from '../registry/entityWorkspaceTypes';

function classifyError(err: unknown): { status: 'forbidden' | 'error'; message: string } {
  const httpStatus = (err as { status?: number })?.status;
  if (httpStatus === 401 || httpStatus === 403) {
    return {
      status: 'forbidden',
      message: 'Access denied for this entity resource.'
    };
  }
  return {
    status: 'error',
    message: 'Unable to load data from the server. Please retry.'
  };
}

export function useEntityWorkspaceData(
  unit: OrganizationalUnit,
  audits: AuditItem[],
  isQualityManager: boolean,
  isRepresentative: boolean
): EntityWorkspaceDataState {
  const [catalogState, setCatalogState] = useState<DomainLoadState<InstitutionalChecklistCatalogDto | null>>({
    status: 'loading',
    data: null,
    errorMessage: null
  });
  const [policiesState, setPoliciesState] = useState<DomainLoadState<PolicyDto[]>>({
    status: 'loading',
    data: [],
    errorMessage: null
  });
  const [submissionsState, setSubmissionsState] = useState<DomainLoadState<SubmissionRequestSummaryDto[]>>({
    status: 'loading',
    data: [],
    errorMessage: null
  });
  const [findingsState, setFindingsState] = useState<DomainLoadState<V2CrossEntityFindingDto[]>>({
    status: 'loading',
    data: [],
    errorMessage: null
  });
  const [evidenceState, setEvidenceState] = useState<DomainLoadState<V2CrossEntityEvidenceOverviewDto | null>>({
    status: 'loading',
    data: null,
    errorMessage: null
  });
  const [reportsState, setReportsState] = useState<DomainLoadState<V2CrossEntityReportItemDto[]>>({
    status: 'loading',
    data: [],
    errorMessage: null
  });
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
    setCatalogState({ status: 'loading', data: null, errorMessage: null });

    fetchEntityRequirementsGuide(unit.code)
      .then((data) => {
        if (active) {
          setCatalogState({ status: 'success', data, errorMessage: null });
        }
      })
      .catch((err: unknown) => {
        if (active) {
          const classified = classifyError(err);
          setCatalogState({ status: classified.status, data: null, errorMessage: classified.message });
        }
      });

    return () => {
      active = false;
    };
  }, [unit.code, reloadNonce]);

  useEffect(() => {
    let active = true;
    setSubmissionsState({ status: 'loading', data: [], errorMessage: null });

    listSubmissions({ unitId: unit.id })
      .then((subs) => {
        if (active) {
          setSubmissionsState({
            status: 'success',
            data: subs.filter((s) => s.organizationalUnitId === unit.id),
            errorMessage: null
          });
        }
      })
      .catch((err: unknown) => {
        if (active) {
          const classified = classifyError(err);
          setSubmissionsState({ status: classified.status, data: [], errorMessage: classified.message });
        }
      });

    if (!isQualityManager) {
      const restrictedStatus = isRepresentative ? 'unsupported' : 'forbidden';
      setPoliciesState({ status: restrictedStatus, data: [], errorMessage: null });
      setFindingsState({ status: restrictedStatus, data: [], errorMessage: null });
      setEvidenceState({ status: restrictedStatus, data: null, errorMessage: null });
      setReportsState({ status: restrictedStatus, data: [], errorMessage: null });
      return () => {
        active = false;
      };
    }

    setPoliciesState({ status: 'loading', data: [], errorMessage: null });
    setFindingsState({ status: 'loading', data: [], errorMessage: null });
    setEvidenceState({ status: 'loading', data: null, errorMessage: null });
    setReportsState({ status: 'loading', data: [], errorMessage: null });

    fetchPolicies({ unitCode: unit.code })
      .then((pols) => {
        if (active) setPoliciesState({ status: 'success', data: pols, errorMessage: null });
      })
      .catch((err: unknown) => {
        if (active) {
          const classified = classifyError(err);
          setPoliciesState({ status: classified.status, data: [], errorMessage: classified.message });
        }
      });

    fetchV2Findings({ unitId: unit.id })
      .then((finds) => {
        if (active) setFindingsState({ status: 'success', data: finds, errorMessage: null });
      })
      .catch((err: unknown) => {
        if (active) {
          const classified = classifyError(err);
          setFindingsState({ status: classified.status, data: [], errorMessage: classified.message });
        }
      });

    fetchV2EvidenceOverview({ unitId: unit.id })
      .then((ev) => {
        if (active) setEvidenceState({ status: 'success', data: ev, errorMessage: null });
      })
      .catch((err: unknown) => {
        if (active) {
          const classified = classifyError(err);
          setEvidenceState({ status: classified.status, data: null, errorMessage: classified.message });
        }
      });

    fetchV2Reports({ unitId: unit.id })
      .then((reps) => {
        if (active) setReportsState({ status: 'success', data: reps, errorMessage: null });
      })
      .catch((err: unknown) => {
        if (active) {
          const classified = classifyError(err);
          setReportsState({ status: classified.status, data: [], errorMessage: classified.message });
        }
      });

    return () => {
      active = false;
    };
  }, [unit.id, unit.code, isQualityManager, isRepresentative, reloadNonce]);

  const opsDataLoading =
    submissionsState.status === 'loading' ||
    (isQualityManager &&
      (policiesState.status === 'loading' ||
        findingsState.status === 'loading' ||
        evidenceState.status === 'loading' ||
        reportsState.status === 'loading'));

  const opsDataError =
    submissionsState.errorMessage ||
    policiesState.errorMessage ||
    findingsState.errorMessage ||
    evidenceState.errorMessage ||
    reportsState.errorMessage ||
    null;

  return {
    catalog: catalogState.data,
    catalogLoading: catalogState.status === 'loading',
    catalogError: catalogState.errorMessage ?? null,
    catalogState,
    unitAudits,
    unitPolicies: policiesState.data,
    policiesState,
    policiesUnavailableForRole: !isQualityManager && isRepresentative,
    unitSubmissions: submissionsState.data,
    submissionsState,
    unitFindings: findingsState.data,
    findingsState,
    unitEvidence: evidenceState.data,
    evidenceState,
    unitReports: reportsState.data,
    reportsState,
    opsDataLoading,
    opsDataError,
    refresh
  };
}
