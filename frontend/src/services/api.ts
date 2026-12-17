import type { 
  HealthStatus, 
  DashboardMetrics, 
  DashboardSubmissionSummary, 
  OrganizationalUnit, 
  QualityOfficerItem, 
  AppointmentHistory, 
  CandidateUser, 
  AppointOfficerRequest,
  RemoveOfficerRequest,
  IsoStandard,
  AuditCycle,
  AuditItem,
  AuditDetail,
  CreateAuditRequest,
  TransitionAuditRequest,
  AuthTokenResponse,
  UserProfile,
  EvidenceDocumentDto,
  EvidenceVersionDto,
  EvidenceRequirementMappingDto,
  AuditEvidenceSummaryDto,
  CreateEvidenceDocumentRequest,
  CreateEvidenceRequirementMappingRequest,
  EvaluateEvidenceSufficiencyRequest,
  PolicyDto,
  SavePolicyRequest,
  AiServiceStatusDto,
  AiAuditDraftBundleDto,
  AiFindingDraftDto,
  TriggerAiAnalysisRequest,
  QmDraftDecisionRequest,
  OfficialAuditReportDto,
  AssignLeadAuditorRequest,
  IsoStandardCatalogDto,
  CatalogRatificationDto,
  RatifyStandardCatalogRequest,
  AuditScopeDto,
  UpsertAuditScopeRequest,
  AuthorizeScopeExemptionRequest,
  AuditScopeExemptionDto,
  RatifyAuditScopeRequest,
  AuditScopeSnapshotDto,
  AuditFindingItemDto,
  LogAuditFindingRequest,
  CapProjectionDto,
  CapEventItemDto,
  SubmitCapEventRequest,
  CapEventResultDto,
  SupersedeEvidenceVersionRequest,
  RevokeEvidenceVersionRequest,
  PolicyDetailDto,
  PolicyVersionDto,
  CreatePolicyVersionRequest,
  LinkPolicyRequirementsRequest,
  LinkPolicyAuditRequest,
  ArchivePolicyRequest,
  FinalizeOfficialReportRequest,
  ReportExportFormat,
  ReportExportLanguage,
  InstitutionalChecklistCatalogDto,
  AuditChecklistWorkspaceDto,
  AuditChecklistQuestionStateDto,
  UpdateChecklistQuestionAssessmentRequest,
  AuditChecklistRequiredEvidenceSlotDto,
  UpdateChecklistEvidenceObservationRequest,
  LinkChecklistEvidenceRequest,
  AuditChecklistLinkedFindingDto,
  CreateChecklistQuestionFindingRequest,
  LinkExistingFindingToChecklistQuestionRequest,
  AuditAuthorizationGateDto,
  AuditAuthorizationGateEventDto,
  UpdateAuditAuthorizationGateRequest,
  ReportRecommendationItemDto,
  CreateOfficialReportRecommendationRequest,
  SubmissionRequestEligibleAuditDto,
  SubmissionRequestSummaryDto,
  SubmissionRequestDetailDto,
  SubmissionAttachmentDto,
  CreateSubmissionRequestPayload,
  SaveSubmissionDraftPayload,
  SubmitSubmissionPackagePayload,
  PromoteSubmissionAttachmentPayload,
  HealthCenterRepCurrentDto,
  HealthCenterRepCandidateDto,
  HealthCenterRepHistoryItemDto,
  AssignHealthCenterRepPayload,
  RevokeHealthCenterRepPayload,
  ReplaceHealthCenterRepPayload,
  V2EntityProfileDescriptor,
  V2CatalogueImportDryRunReport,
  AuditChecklistBackfillDryRunReport
} from '../types/api';

const API_BASE = '/api/v1';

const TOKEN_STORAGE_KEY = 'zu_iso_jwt_token';
const USER_STORAGE_KEY = 'zu_iso_user_profile';

let currentToken: string | null = typeof window !== 'undefined' ? sessionStorage.getItem(TOKEN_STORAGE_KEY) : null;
let currentUser: UserProfile | null = typeof window !== 'undefined' 
  ? (() => {
      try {
        const item = sessionStorage.getItem(USER_STORAGE_KEY);
        return item ? JSON.parse(item) : null;
      } catch {
        return null;
      }
    })()
  : null;

export function getAuthToken(): string | null {
  return currentToken;
}

export function getCurrentUser(): UserProfile | null {
  return currentUser;
}

export function setSession(token: string | null, user: UserProfile | null): void {
  currentToken = token;
  currentUser = user;
  if (typeof window !== 'undefined') {
    if (token) {
      sessionStorage.setItem(TOKEN_STORAGE_KEY, token);
    } else {
      sessionStorage.removeItem(TOKEN_STORAGE_KEY);
    }

    if (user) {
      sessionStorage.setItem(USER_STORAGE_KEY, JSON.stringify(user));
    } else {
      sessionStorage.removeItem(USER_STORAGE_KEY);
    }
  }
}

export function logout(): void {
  setSession(null, null);
}

async function authFetch(url: string, options: RequestInit = {}): Promise<Response> {
  const headers = new Headers(options.headers || {});
  
  if (currentToken) {
    headers.set('Authorization', `Bearer ${currentToken}`);
  }

  const response = await fetch(url, {
    ...options,
    headers
  });

  if (response.status === 401) {
    // Session expired or unauthenticated
    logout();
  }

  return response;
}

export async function login(employeeNumber: string, password: string): Promise<AuthTokenResponse> {
  const res = await fetch(`${API_BASE}/auth/login`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json'
    },
    body: JSON.stringify({
      employeeNumber: employeeNumber.trim(),
      password
    })
  });

  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    const message = errData.message || (res.status === 401 ? 'الرقم الوظيفي أو كلمة المرور غير صحيحة' : `HTTP ${res.status}`);
    const err = new Error(message);
    (err as any).errorCode = errData.errorCode;
    throw err;
  }

  const data: AuthTokenResponse = await res.json();
  setSession(data.accessToken, data.user);
  return data;
}

export async function loginDev(username: string, devSecret?: string): Promise<AuthTokenResponse> {
  const headers: HeadersInit = {
    'Content-Type': 'application/json'
  };
  if (devSecret) {
    headers['X-Dev-Secret'] = devSecret;
  }

  const res = await fetch(`${API_BASE}/auth/dev-login`, {
    method: 'POST',
    headers,
    body: JSON.stringify({
      username,
      devSecret
    })
  });

  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    throw new Error(errData.message || `Dev authentication failed with HTTP ${res.status}`);
  }

  const data: AuthTokenResponse = await res.json();
  setSession(data.accessToken, data.user);
  return data;
}

export async function fetchHealth(): Promise<HealthStatus> {
  const res = await fetch(`${API_BASE}/health`);
  if (!res.ok) {
    throw new Error(`Health check failed with HTTP ${res.status}`);
  }
  return res.json();
}

export interface DetailedHealthStatus {
  status: string;
  database: string;
  environment: string;
  aiEnabled: boolean;
  activeAcademicCycle?: string;
  scannerContractStatus?: string;
}

export async function fetchDetailedHealth(): Promise<DetailedHealthStatus> {
  const res = await authFetch(`${API_BASE}/health/details`);
  if (!res.ok) {
    throw new Error(`Detailed health check failed with HTTP ${res.status}`);
  }
  return res.json();
}

export async function fetchDashboardMetrics(): Promise<DashboardMetrics> {
  const res = await authFetch(`${API_BASE}/dashboard/metrics`);
  if (!res.ok) {
    throw new Error(`Failed to fetch dashboard metrics: HTTP ${res.status}`);
  }
  return res.json();
}

export async function fetchOrganizationalUnits(): Promise<OrganizationalUnit[]> {
  const res = await authFetch(`${API_BASE}/organization/units`);
  if (!res.ok) {
    throw new Error(`Failed to fetch organizational units: HTTP ${res.status}`);
  }
  return res.json();
}

export async function fetchQualityOfficers(): Promise<QualityOfficerItem[]> {
  const res = await authFetch(`${API_BASE}/quality-officers`);
  if (!res.ok) {
    throw new Error(`Failed to fetch quality officers: HTTP ${res.status}`);
  }
  return res.json();
}

export async function fetchAppointmentHistory(unitId: string): Promise<AppointmentHistory[]> {
  const res = await authFetch(`${API_BASE}/quality-officers/history/${unitId}`);
  if (!res.ok) {
    throw new Error(`Failed to fetch appointment history: HTTP ${res.status}`);
  }
  return res.json();
}

export async function fetchCandidateUsers(unitId: string): Promise<CandidateUser[]> {
  if (!unitId) {
    throw new Error('Failed to fetch candidate users: unitId is required');
  }
  const params = new URLSearchParams({ unitId });
  const res = await authFetch(`${API_BASE}/quality-officers/candidates?${params.toString()}`);
  if (!res.ok) {
    throw new Error(`Failed to fetch candidate users: HTTP ${res.status}`);
  }
  return res.json();
}

export async function appointQualityOfficer(request: AppointOfficerRequest): Promise<AppointmentHistory> {
  const res = await authFetch(`${API_BASE}/quality-officers/appoint`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json'
    },
    body: JSON.stringify(request)
  });

  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    throw new Error(errData.message || `Failed to appoint officer: HTTP ${res.status}`);
  }

  return res.json();
}

export async function removeQualityOfficer(unitId: string, reason: string): Promise<AppointmentHistory> {
  const payload: RemoveOfficerRequest = {
    organizationalUnitId: unitId,
    reason: reason.trim()
  };

  const res = await authFetch(`${API_BASE}/quality-officers/remove`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json'
    },
    body: JSON.stringify(payload)
  });

  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    const err = new Error(errData.message || `Failed to remove quality officer: HTTP ${res.status}`);
    (err as any).status = res.status;
    (err as any).errorCode = errData.errorCode;
    throw err;
  }

  return res.json();
}

export async function fetchStandards(): Promise<IsoStandard[]> {
  const res = await authFetch(`${API_BASE}/standards`);
  if (!res.ok) {
    throw new Error(`Failed to fetch ISO standards: HTTP ${res.status}`);
  }
  return res.json();
}

export async function fetchAudits(filter?: { status?: string; unitId?: string; standardId?: string }): Promise<AuditItem[]> {
  const params = new URLSearchParams();
  if (filter?.status) params.append('status', filter.status);
  if (filter?.unitId) params.append('unitId', filter.unitId);
  if (filter?.standardId) params.append('standardId', filter.standardId);

  const qs = params.toString();
  const url = qs ? `${API_BASE}/audits?${qs}` : `${API_BASE}/audits`;
  const res = await authFetch(url);
  if (!res.ok) {
    throw new Error(`Failed to fetch audits: HTTP ${res.status}`);
  }
  return res.json();
}

export async function fetchAuditById(id: string): Promise<AuditDetail> {
  const res = await authFetch(`${API_BASE}/audits/${id}`);
  if (!res.ok) {
    throw new Error(`Failed to fetch audit details: HTTP ${res.status}`);
  }
  return res.json();
}

export const fetchAuditDetail = fetchAuditById;

export async function createAudit(request: CreateAuditRequest): Promise<AuditItem> {
  const headers: Record<string, string> = {
    'Content-Type': 'application/json'
  };
  if (request.idempotencyKey) {
    headers['Idempotency-Key'] = request.idempotencyKey;
  }

  const res = await authFetch(`${API_BASE}/audits`, {
    method: 'POST',
    headers,
    body: JSON.stringify(request)
  });

  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    throw new Error(errData.message || `Failed to create audit: HTTP ${res.status}`);
  }

  return res.json();
}

export async function fetchAuditCycles(): Promise<AuditCycle[]> {
  const res = await authFetch(`${API_BASE}/audit-cycles`);
  if (!res.ok) {
    throw new Error(`Failed to fetch audit cycles: HTTP ${res.status}`);
  }
  return res.json();
}

export async function transitionAudit(auditId: string, request: TransitionAuditRequest): Promise<AuditDetail> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/transitions`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      'Idempotency-Key': request.idempotencyKey
    },
    body: JSON.stringify(request)
  });

  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    const err = new Error(errData.message || `Failed to transition audit: HTTP ${res.status}`);
    (err as any).status = res.status;
    (err as any).errorCode = errData.errorCode;
    throw err;
  }

  return res.json();
}

export async function fetchSubUnits(parentId: string): Promise<OrganizationalUnit[]> {
  const res = await authFetch(`${API_BASE}/organization/units/${parentId}/sub-units`);
  if (!res.ok) {
    throw new Error(`Failed to fetch sub-units: HTTP ${res.status}`);
  }
  return res.json();
}

// ==========================================
// Evidence Management API Services (Stage 6.3.1.2)
// ==========================================

export async function fetchAuditEvidenceSummary(auditId: string): Promise<AuditEvidenceSummaryDto> {
  const res = await authFetch(`${API_BASE}/evidence/audits/${auditId}`);
  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    const err = new Error(errData.message || `Failed to fetch audit evidence summary: HTTP ${res.status}`);
    (err as any).status = res.status;
    (err as any).errorCode = errData.errorCode;
    throw err;
  }
  return res.json();
}

export async function fetchEvidenceDocuments(unitId?: string): Promise<EvidenceDocumentDto[]> {
  const url = unitId 
    ? `${API_BASE}/evidence/documents?unitId=${encodeURIComponent(unitId)}` 
    : `${API_BASE}/evidence/documents`;
  const res = await authFetch(url);
  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    const err = new Error(errData.message || `Failed to fetch evidence documents: HTTP ${res.status}`);
    (err as any).status = res.status;
    (err as any).errorCode = errData.errorCode;
    throw err;
  }
  return res.json();
}

export async function fetchEvidenceDocumentById(id: string): Promise<EvidenceDocumentDto> {
  const res = await authFetch(`${API_BASE}/evidence/documents/${id}`);
  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    const err = new Error(errData.message || `Failed to fetch evidence document: HTTP ${res.status}`);
    (err as any).status = res.status;
    (err as any).errorCode = errData.errorCode;
    throw err;
  }
  return res.json();
}

export async function createEvidenceDocument(request: CreateEvidenceDocumentRequest): Promise<EvidenceDocumentDto> {
  const res = await authFetch(`${API_BASE}/evidence/documents`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json'
    },
    body: JSON.stringify(request)
  });

  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    const err = new Error(errData.message || `Failed to create evidence document: HTTP ${res.status}`);
    (err as any).status = res.status;
    (err as any).errorCode = errData.errorCode;
    throw err;
  }

  return res.json();
}

export async function uploadEvidenceVersion(formData: FormData): Promise<EvidenceVersionDto> {
  // authFetch handles Authorization header; browser automatically sets Content-Type to multipart/form-data with boundary
  const res = await authFetch(`${API_BASE}/evidence/upload`, {
    method: 'POST',
    body: formData
  });

  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    const err = new Error(errData.message || `Failed to upload evidence version: HTTP ${res.status}`);
    (err as any).status = res.status;
    (err as any).errorCode = errData.errorCode;
    throw err;
  }

  return res.json();
}

export async function downloadEvidenceVersion(versionId: string, preferredFilename?: string): Promise<void> {
  const res = await authFetch(`${API_BASE}/evidence/versions/${versionId}/download`);
  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    const err = new Error(errData.message || `Failed to download evidence file: HTTP ${res.status}`);
    (err as any).status = res.status;
    (err as any).errorCode = errData.errorCode;
    throw err;
  }

  const blob = await res.blob();
  const url = window.URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = preferredFilename || `evidence-${versionId}`;
  document.body.appendChild(a);
  a.click();
  document.body.removeChild(a);
  window.URL.revokeObjectURL(url);
}

export async function mapEvidenceRequirement(request: CreateEvidenceRequirementMappingRequest): Promise<EvidenceRequirementMappingDto> {
  const res = await authFetch(`${API_BASE}/evidence/mappings`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json'
    },
    body: JSON.stringify(request)
  });

  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    const err = new Error(errData.message || `Failed to map evidence requirement: HTTP ${res.status}`);
    (err as any).status = res.status;
    (err as any).errorCode = errData.errorCode;
    throw err;
  }

  return res.json();
}

export async function evaluateEvidenceSufficiency(
  mappingId: string,
  request: EvaluateEvidenceSufficiencyRequest
): Promise<EvidenceRequirementMappingDto> {
  const res = await authFetch(`${API_BASE}/evidence/mappings/${mappingId}/evaluation`, {
    method: 'PUT',
    headers: {
      'Content-Type': 'application/json'
    },
    body: JSON.stringify(request)
  });

  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    const err = new Error(errData.message || `Failed to evaluate evidence sufficiency: HTTP ${res.status}`);
    (err as any).status = res.status;
    (err as any).errorCode = errData.errorCode;
    throw err;
  }

  return res.json();
}


// ==========================================
// V1 Policies CRUD, AI Advisory & Report API
// ==========================================

export async function fetchPolicies(filters?: {
  unitCode?: string;
  status?: string;
  category?: string;
  search?: string;
}): Promise<PolicyDto[]> {
  const params = new URLSearchParams();
  if (filters?.unitCode) params.append('unitCode', filters.unitCode);
  if (filters?.status) params.append('status', filters.status);
  if (filters?.category) params.append('category', filters.category);
  if (filters?.search) params.append('search', filters.search);
  const qs = params.toString();
  const res = await authFetch(qs ? `${API_BASE}/policies?${qs}` : `${API_BASE}/policies`);
  if (!res.ok) {
    throw new Error(`Failed to fetch policies: HTTP ${res.status}`);
  }
  return res.json();
}

export async function createPolicy(request: SavePolicyRequest): Promise<PolicyDto> {
  const res = await authFetch(`${API_BASE}/policies`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    throw new Error(errData.message || `Failed to create policy: HTTP ${res.status}`);
  }
  return res.json();
}

export async function updatePolicy(id: string, request: SavePolicyRequest): Promise<PolicyDto> {
  const res = await authFetch(`${API_BASE}/policies/${id}`, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    throw new Error(errData.message || `Failed to update policy: HTTP ${res.status}`);
  }
  return res.json();
}

export async function deletePolicy(id: string): Promise<void> {
  const res = await authFetch(`${API_BASE}/policies/${id}`, {
    method: 'DELETE'
  });
  if (!res.ok) {
    throw new Error(`Failed to delete policy: HTTP ${res.status}`);
  }
}

export async function fetchAiStatus(auditId: string): Promise<AiServiceStatusDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/ai-status`);
  if (!res.ok) {
    throw new Error(`Failed to check AI service status: HTTP ${res.status}`);
  }
  return res.json();
}

export async function fetchAiDrafts(auditId: string): Promise<AiAuditDraftBundleDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/ai-drafts`);
  if (!res.ok) {
    throw new Error(`Failed to load AI advisory drafts: HTTP ${res.status}`);
  }
  return res.json();
}

export async function runAiAuditAnalysis(
  auditId: string,
  request: TriggerAiAnalysisRequest = {}
): Promise<AiAuditDraftBundleDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/ai-analyze`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    throw new Error(errData.message || `AI analysis failed: HTTP ${res.status}`);
  }
  return res.json();
}

export async function recordQmDraftDecision(
  auditId: string,
  draftId: string,
  request: QmDraftDecisionRequest
): Promise<AiFindingDraftDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/ai-drafts/${encodeURIComponent(draftId)}/decision`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    throw new Error(errData.message || `Failed to save Quality Manager decision: HTTP ${res.status}`);
  }
  return res.json();
}

export async function fetchOfficialAuditReport(auditId: string): Promise<OfficialAuditReportDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/report`);
  if (!res.ok) {
    const errData = await res.json().catch(() => ({}));
    throw new Error(errData.message || `Failed to load official audit report: HTTP ${res.status}`);
  }
  return res.json();
}

async function throwApiError(res: Response, fallbackMessage: string): Promise<never> {
  const errData = await res.json().catch(() => ({}));
  const err = new Error(errData.message || `${fallbackMessage}: HTTP ${res.status}`);
  (err as any).status = res.status;
  (err as any).errorCode = errData.errorCode;
  throw err;
}

function triggerBlobDownload(blob: Blob, fallbackFileName: string, contentDisposition?: string | null): void {
  let fileName = fallbackFileName;
  if (contentDisposition) {
    const utfMatch = contentDisposition.match(/filename\*=UTF-8''([^;]+)/i);
    const asciiMatch = contentDisposition.match(/filename="?([^";]+)"?/i);
    if (utfMatch?.[1]) {
      fileName = decodeURIComponent(utfMatch[1]);
    } else if (asciiMatch?.[1]) {
      fileName = asciiMatch[1];
    }
  }

  const url = window.URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  document.body.appendChild(a);
  a.click();
  document.body.removeChild(a);
  window.URL.revokeObjectURL(url);
}

// ==========================================
// Standards Catalog & Audit Scope / Findings
// ==========================================

export async function fetchStandardCatalog(standardId: string): Promise<IsoStandardCatalogDto> {
  const res = await authFetch(`${API_BASE}/standards/${standardId}/catalog`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch standard catalog');
  return res.json();
}

export async function ratifyStandardCatalog(
  standardId: string,
  request: RatifyStandardCatalogRequest
): Promise<CatalogRatificationDto> {
  const res = await authFetch(`${API_BASE}/standards/${standardId}/ratify`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to ratify standard catalog');
  return res.json();
}

export async function assignLeadAuditor(auditId: string, request: AssignLeadAuditorRequest): Promise<AuditDetail> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/lead-auditor`, {
    method: 'PATCH',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to assign lead auditor');
  return res.json();
}

export async function fetchAuditScope(auditId: string): Promise<AuditScopeDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/scope`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch audit scope');
  return res.json();
}

export async function upsertAuditScopeClassifications(
  auditId: string,
  request: UpsertAuditScopeRequest
): Promise<AuditScopeDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/scope/classifications`, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to save audit scope classifications');
  return res.json();
}

export async function authorizeScopeExemption(
  auditId: string,
  request: AuthorizeScopeExemptionRequest
): Promise<AuditScopeExemptionDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/scope/exemption`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to authorize scope exemption');
  return res.json();
}

export async function ratifyAuditScope(
  auditId: string,
  request: RatifyAuditScopeRequest = {}
): Promise<AuditScopeSnapshotDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/scope/ratify`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to ratify audit scope');
  return res.json();
}

export async function fetchAuditFindings(auditId: string): Promise<AuditFindingItemDto[]> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/findings`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch audit findings');
  return res.json();
}

export async function logAuditFinding(
  auditId: string,
  request: LogAuditFindingRequest
): Promise<AuditFindingItemDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/findings`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to log audit finding');
  return res.json();
}

// ==========================================
// Evidence Versions & Lifecycle
// ==========================================

export async function fetchAuditEvidenceVersions(auditId: string): Promise<EvidenceVersionDto[]> {
  const res = await authFetch(`${API_BASE}/evidence/audits/${auditId}/versions`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch audit evidence versions');
  return res.json();
}

export async function fetchDocumentEvidenceVersions(documentId: string): Promise<EvidenceVersionDto[]> {
  const res = await authFetch(`${API_BASE}/evidence/documents/${documentId}/versions`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch document evidence versions');
  return res.json();
}

export async function supersedeEvidenceVersion(
  request: SupersedeEvidenceVersionRequest
): Promise<EvidenceVersionDto> {
  const res = await authFetch(`${API_BASE}/evidence/versions/supersede`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to supersede evidence version');
  return res.json();
}

export async function revokeEvidenceVersion(
  request: RevokeEvidenceVersionRequest
): Promise<EvidenceVersionDto> {
  const res = await authFetch(`${API_BASE}/evidence/versions/revoke`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to revoke evidence version');
  return res.json();
}

// ==========================================
// Corrective Action Plan (CAP)
// ==========================================

export async function fetchCapProjection(findingId: string, auditId: string): Promise<CapProjectionDto | null> {
  const res = await authFetch(`${API_BASE}/cap/findings/${findingId}/projection?auditId=${encodeURIComponent(auditId)}`);
  if (res.status === 404) return null;
  if (!res.ok) await throwApiError(res, 'Failed to fetch CAP projection');
  return res.json();
}

export async function rebuildCapProjection(findingId: string, auditId: string): Promise<CapProjectionDto> {
  const res = await authFetch(`${API_BASE}/cap/findings/${findingId}/rebuild-projection?auditId=${encodeURIComponent(auditId)}`, {
    method: 'POST'
  });
  if (!res.ok) await throwApiError(res, 'Failed to rebuild CAP projection');
  return res.json();
}

export async function fetchCapEvents(findingId: string, auditId: string): Promise<CapEventItemDto[]> {
  const res = await authFetch(`${API_BASE}/cap/findings/${findingId}/events?auditId=${encodeURIComponent(auditId)}`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch CAP events');
  return res.json();
}

export async function submitCapEvent(request: SubmitCapEventRequest): Promise<CapEventResultDto> {
  const res = await authFetch(`${API_BASE}/cap/events`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to submit CAP event');
  return res.json();
}

// ==========================================
// Versioned Quality Policy Registry
// ==========================================

export async function fetchPolicyById(policyId: string): Promise<PolicyDetailDto> {
  const res = await authFetch(`${API_BASE}/policies/${policyId}`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch policy details');
  return res.json();
}

export async function fetchPolicyVersions(policyId: string): Promise<PolicyVersionDto[]> {
  const res = await authFetch(`${API_BASE}/policies/${policyId}/versions`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch policy versions');
  return res.json();
}

export async function createPolicyVersion(
  policyId: string,
  request: CreatePolicyVersionRequest
): Promise<PolicyVersionDto> {
  const res = await authFetch(`${API_BASE}/policies/${policyId}/versions`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to create policy version');
  return res.json();
}

export async function uploadPolicyDocument(
  policyId: string,
  file: File,
  targetVersionId?: string,
  changeNotes?: string
): Promise<PolicyVersionDto> {
  const formData = new FormData();
  formData.append('file', file);
  if (targetVersionId) formData.append('targetVersionId', targetVersionId);
  if (changeNotes) formData.append('changeNotes', changeNotes);

  const res = await authFetch(`${API_BASE}/policies/${policyId}/upload`, {
    method: 'POST',
    body: formData
  });
  if (!res.ok) await throwApiError(res, 'Failed to upload policy attachment');
  return res.json();
}

export async function downloadPolicyVersionDocument(
  policyId: string,
  versionId: string,
  preferredFileName?: string
): Promise<void> {
  const res = await authFetch(`${API_BASE}/policies/${policyId}/versions/${versionId}/download`);
  if (!res.ok) await throwApiError(res, 'Failed to download policy document');
  const blob = await res.blob();
  triggerBlobDownload(blob, preferredFileName || `policy-${versionId}`, res.headers.get('Content-Disposition'));
}

export async function linkPolicyRequirements(
  policyId: string,
  request: LinkPolicyRequirementsRequest
): Promise<PolicyDetailDto> {
  const res = await authFetch(`${API_BASE}/policies/${policyId}/links/requirements`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to link policy to requirements');
  return res.json();
}

export async function linkPolicyAudit(
  policyId: string,
  request: LinkPolicyAuditRequest
): Promise<PolicyDetailDto> {
  const res = await authFetch(`${API_BASE}/policies/${policyId}/links/audits`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to link policy to audit');
  return res.json();
}

export async function archivePolicy(
  policyId: string,
  request: ArchivePolicyRequest
): Promise<PolicyDetailDto> {
  const res = await authFetch(`${API_BASE}/policies/${policyId}/archive`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to archive policy');
  return res.json();
}

// ==========================================
// Official Audit Reports Preview, Finalize & Export
// ==========================================

export async function previewOfficialAuditReportWithOverrides(
  auditId: string,
  request: FinalizeOfficialReportRequest
): Promise<OfficialAuditReportDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/report/preview`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to preview official audit report');
  return res.json();
}

export async function finalizeOfficialAuditReport(
  auditId: string,
  request: FinalizeOfficialReportRequest
): Promise<OfficialAuditReportDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/report/finalize`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to finalize official audit report');
  return res.json();
}

export async function exportOfficialAuditReport(
  auditId: string,
  format: ReportExportFormat,
  lang: ReportExportLanguage
): Promise<void> {
  const res = await authFetch(
    `${API_BASE}/audits/${auditId}/report/export?format=${encodeURIComponent(format)}&lang=${encodeURIComponent(lang)}`
  );
  if (!res.ok) await throwApiError(res, 'Failed to export official audit report');
  const blob = await res.blob();
  triggerBlobDownload(
    blob,
    `zu-iso-report-${auditId.slice(0, 8)}-${lang}.${format}`,
    res.headers.get('Content-Disposition')
  );
}

// ==========================================
// DEV-07: Official University Institutional Checklist
// ==========================================

export async function fetchOfficialChecklistCatalog(
  unitCode: string = 'HEALTH_CENTER'
): Promise<InstitutionalChecklistCatalogDto> {
  const res = await authFetch(`${API_BASE}/checklist/catalog?unitCode=${encodeURIComponent(unitCode)}`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch official university checklist catalog');
  return res.json();
}

export async function fetchHealthCenterRequirementsGuide(): Promise<InstitutionalChecklistCatalogDto> {
  const res = await authFetch(`${API_BASE}/checklist/health-center-guide`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch Health Center requirements & evidence guide');
  return res.json();
}

export async function fetchAuditChecklistWorkspace(auditId: string): Promise<AuditChecklistWorkspaceDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/checklist`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch audit checklist workspace');
  return res.json();
}

export async function updateChecklistQuestionAssessment(
  auditId: string,
  questionId: string,
  request: UpdateChecklistQuestionAssessmentRequest
): Promise<AuditChecklistQuestionStateDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/checklist/questions/${questionId}/assessment`, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to save checklist question assessment');
  return res.json();
}

export async function updateChecklistEvidenceObservation(
  auditId: string,
  requiredEvidenceItemId: string,
  request: UpdateChecklistEvidenceObservationRequest
): Promise<AuditChecklistRequiredEvidenceSlotDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/checklist/evidence-items/${requiredEvidenceItemId}/observation`, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to save evidence slot observation');
  return res.json();
}

export async function linkChecklistEvidenceVersion(
  auditId: string,
  requiredEvidenceItemId: string,
  request: LinkChecklistEvidenceRequest
): Promise<AuditChecklistRequiredEvidenceSlotDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/checklist/evidence-items/${requiredEvidenceItemId}/link-evidence`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to link evidence version to checklist item');
  return res.json();
}

export async function unlinkChecklistEvidenceVersion(auditId: string, linkId: string): Promise<void> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/checklist/evidence-links/${linkId}`, {
    method: 'DELETE'
  });
  if (!res.ok) await throwApiError(res, 'Failed to unlink evidence version from checklist item');
}

export async function createChecklistQuestionFinding(
  auditId: string,
  questionId: string,
  request: CreateChecklistQuestionFindingRequest
): Promise<AuditChecklistLinkedFindingDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/checklist/questions/${questionId}/findings`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to log finding from checklist question');
  return res.json();
}

export async function linkExistingFindingToChecklistQuestion(
  auditId: string,
  questionId: string,
  request: LinkExistingFindingToChecklistQuestionRequest
): Promise<AuditChecklistLinkedFindingDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/checklist/questions/${questionId}/link-finding`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to link existing finding to checklist question');
  return res.json();
}

export async function updateAuditAuthorizationGate(
  auditId: string,
  request: UpdateAuditAuthorizationGateRequest
): Promise<AuditAuthorizationGateDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/checklist/authorization`, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to update audit authorization gate');
  return res.json();
}

export async function fetchAuditAuthorizationGateHistory(
  auditId: string
): Promise<AuditAuthorizationGateEventDto[]> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/checklist/authorization/history`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch authorization gate history');
  return res.json();
}

export async function fetchOfficialReportRecommendations(auditId: string): Promise<ReportRecommendationItemDto[]> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/report/recommendations`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch official report recommendations');
  return res.json();
}

export async function addOfficialReportRecommendation(
  auditId: string,
  request: CreateOfficialReportRecommendationRequest
): Promise<ReportRecommendationItemDto> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/report/recommendations`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(request)
  });
  if (!res.ok) await throwApiError(res, 'Failed to add official report recommendation');
  return res.json();
}

export async function deleteOfficialReportRecommendation(auditId: string, recommendationId: string): Promise<void> {
  const res = await authFetch(`${API_BASE}/audits/${auditId}/report/recommendations/${recommendationId}`, {
    method: 'DELETE'
  });
  if (!res.ok) await throwApiError(res, 'Failed to delete official report recommendation');
}

// --- Phase 2B: Health Center Submission & Quality Manager Review Workflow ---

export async function fetchSubmissionSummary(unitId?: string): Promise<DashboardSubmissionSummary> {
  const qs = unitId ? `?unitId=${encodeURIComponent(unitId)}` : '';
  const res = await authFetch(`${API_BASE}/submissions/summary${qs}`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch unit submissions summary');
  return res.json();
}

export async function getEligibleSubmissionAudits(): Promise<SubmissionRequestEligibleAuditDto[]> {
  const res = await authFetch(`${API_BASE}/submissions/eligible-audits`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch eligible unit audits');
  return res.json();
}

export async function listSubmissions(params?: { auditId?: string; status?: string; unitId?: string }): Promise<SubmissionRequestSummaryDto[]> {
  const qs = new URLSearchParams();
  if (params?.auditId) qs.set('auditId', params.auditId);
  if (params?.status) qs.set('status', params.status);
  if (params?.unitId) qs.set('unitId', params.unitId);
  const query = qs.toString();
  const res = await authFetch(`${API_BASE}/submissions${query ? `?${query}` : ''}`);
  if (!res.ok) await throwApiError(res, 'Failed to load submissions');
  return res.json();
}

export async function getSubmissionDetail(requestId: string): Promise<SubmissionRequestDetailDto> {
  const res = await authFetch(`${API_BASE}/submissions/${requestId}`);
  if (!res.ok) await throwApiError(res, 'Failed to load submission detail');
  return res.json();
}

export async function createSubmissionRequest(payload: CreateSubmissionRequestPayload): Promise<SubmissionRequestDetailDto> {
  const res = await authFetch(`${API_BASE}/submissions`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload)
  });
  if (!res.ok) await throwApiError(res, 'Failed to create submission request');
  return res.json();
}

export async function saveSubmissionDraft(
  requestId: string,
  payload: SaveSubmissionDraftPayload
): Promise<SubmissionRequestDetailDto> {
  const res = await authFetch(`${API_BASE}/submissions/${requestId}/draft`, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload)
  });
  if (!res.ok) await throwApiError(res, 'Failed to save submission draft');
  return res.json();
}

export async function uploadSubmissionAttachment(
  requestId: string,
  file: File,
  description?: string
): Promise<SubmissionAttachmentDto> {
  const formData = new FormData();
  formData.append('file', file);
  if (description && description.trim()) {
    formData.append('description', description.trim());
  }
  const res = await authFetch(`${API_BASE}/submissions/${requestId}/attachments`, {
    method: 'POST',
    body: formData
  });
  if (!res.ok) await throwApiError(res, 'Failed to upload submission attachment');
  return res.json();
}

export async function removeSubmissionAttachment(
  requestId: string,
  attachmentId: string
): Promise<SubmissionRequestDetailDto> {
  const res = await authFetch(`${API_BASE}/submissions/${requestId}/attachments/${attachmentId}`, {
    method: 'DELETE'
  });
  if (!res.ok) await throwApiError(res, 'Failed to remove submission attachment');
  return res.json();
}

export async function submitSubmissionPackage(
  requestId: string,
  payload: SubmitSubmissionPackagePayload
): Promise<SubmissionRequestDetailDto> {
  const res = await authFetch(`${API_BASE}/submissions/${requestId}/submit`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload)
  });
  if (!res.ok) await throwApiError(res, 'Failed to submit package');
  return res.json();
}

export async function startSubmissionReview(
  requestId: string,
  expectedVersionToken?: number
): Promise<SubmissionRequestDetailDto> {
  const res = await authFetch(`${API_BASE}/submissions/${requestId}/start-review`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ expectedVersionToken })
  });
  if (!res.ok) await throwApiError(res, 'Failed to start submission review');
  return res.json();
}

export async function returnSubmissionForCorrection(
  requestId: string,
  payload: { reviewComment: string; expectedVersionToken?: number; idempotencyKey?: string }
): Promise<SubmissionRequestDetailDto> {
  const res = await authFetch(`${API_BASE}/submissions/${requestId}/return`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload)
  });
  if (!res.ok) await throwApiError(res, 'Failed to return submission for correction');
  return res.json();
}

export async function acceptSubmissionForAuditReview(
  requestId: string,
  payload?: { reviewComment?: string; expectedVersionToken?: number; idempotencyKey?: string }
): Promise<SubmissionRequestDetailDto> {
  const res = await authFetch(`${API_BASE}/submissions/${requestId}/accept`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload ?? {})
  });
  if (!res.ok) await throwApiError(res, 'Failed to accept submission');
  return res.json();
}

export async function promoteSubmissionAttachmentToEvidence(
  requestId: string,
  attachmentId: string,
  payload?: PromoteSubmissionAttachmentPayload
): Promise<EvidenceVersionDto> {
  const res = await authFetch(`${API_BASE}/submissions/${requestId}/attachments/${attachmentId}/promote-evidence`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload ?? {})
  });
  if (!res.ok) await throwApiError(res, 'Failed to promote submission attachment to official evidence');
  return res.json();
}

export async function downloadSubmissionAttachmentBlob(
  requestId: string,
  attachmentId: string
): Promise<{ blob: Blob; fileName: string }> {
  const res = await authFetch(`${API_BASE}/submissions/${requestId}/attachments/${attachmentId}/download`);
  if (!res.ok) await throwApiError(res, 'Failed to download submission attachment');
  const blob = await res.blob();
  const disposition = res.headers.get('content-disposition') ?? '';
  const match = disposition.match(/filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i);
  const encodedName = match?.[1] ?? match?.[2] ?? 'attachment.bin';
  let fileName = encodedName;
  try {
    fileName = decodeURIComponent(encodedName);
  } catch {
    fileName = encodedName;
  }
  return { blob, fileName };
}

// Phase 2B Addendum: Health Center Representative Management API
export async function fetchHealthCenterRepCurrent(): Promise<HealthCenterRepCurrentDto> {
  const res = await authFetch(`${API_BASE}/health-center-rep`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch current Health Center representative');
  return res.json();
}

export async function fetchHealthCenterRepCandidates(): Promise<HealthCenterRepCandidateDto[]> {
  const res = await authFetch(`${API_BASE}/health-center-rep/candidates`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch eligible Health Center representative candidates');
  return res.json();
}

export async function fetchHealthCenterRepHistory(): Promise<HealthCenterRepHistoryItemDto[]> {
  const res = await authFetch(`${API_BASE}/health-center-rep/history`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch Health Center representative assignment history');
  return res.json();
}

export async function assignHealthCenterRep(
  payload: AssignHealthCenterRepPayload
): Promise<HealthCenterRepHistoryItemDto> {
  const res = await authFetch(`${API_BASE}/health-center-rep/assign`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload)
  });
  if (!res.ok) await throwApiError(res, 'Failed to assign Health Center representative');
  return res.json();
}

export async function revokeHealthCenterRep(
  payload: RevokeHealthCenterRepPayload
): Promise<HealthCenterRepHistoryItemDto> {
  const res = await authFetch(`${API_BASE}/health-center-rep/revoke`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload)
  });
  if (!res.ok) await throwApiError(res, 'Failed to revoke Health Center representative');
  return res.json();
}

export async function replaceHealthCenterRep(
  payload: ReplaceHealthCenterRepPayload
): Promise<HealthCenterRepHistoryItemDto> {
  const res = await authFetch(`${API_BASE}/health-center-rep/replace`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload)
  });
  if (!res.ok) await throwApiError(res, 'Failed to replace Health Center representative');
  return res.json();
}

export async function fetchV2EntityProfiles(): Promise<V2EntityProfileDescriptor[]> {
  const res = await authFetch(`${API_BASE}/checklist/entity-profiles`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch V2 entity profiles');
  return res.json();
}

export async function fetchEntityRequirementsGuide(
  unitCode: string
): Promise<InstitutionalChecklistCatalogDto> {
  const res = await authFetch(`${API_BASE}/checklist/entities/${encodeURIComponent(unitCode)}/guide`);
  if (!res.ok) await throwApiError(res, `Failed to fetch requirements guide for ${unitCode}`);
  return res.json();
}

export async function runV2CatalogueImportDryRun(): Promise<V2CatalogueImportDryRunReport> {
  const res = await authFetch(`${API_BASE}/checklist/v2-import/dry-run`, {
    method: 'POST'
  });
  if (!res.ok) await throwApiError(res, 'Failed to execute V2 catalogue import dry-run');
  return res.json();
}

export async function runLegacyBackfillDryRun(): Promise<AuditChecklistBackfillDryRunReport> {
  const res = await authFetch(`${API_BASE}/checklist/backfill/dry-run`, {
    method: 'POST'
  });
  if (!res.ok) await throwApiError(res, 'Failed to execute legacy audit backfill dry-run');
  return res.json();
}

// ==========================================
// V2-05-A: Quality Manager Command Center APIs
// ==========================================

export async function fetchV2InstitutionalOverview(params?: {
  unitId?: string;
  category?: string;
  search?: string;
}): Promise<import('../types/api').V2InstitutionalOverviewDto> {
  const qs = new URLSearchParams();
  if (params?.unitId) qs.set('unitId', params.unitId);
  if (params?.category) qs.set('category', params.category);
  if (params?.search) qs.set('search', params.search);
  const queryStr = qs.toString() ? `?${qs.toString()}` : '';
  const res = await authFetch(`${API_BASE}/dashboard/v2/overview${queryStr}`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch V2 institutional overview');
  return res.json();
}

export async function searchV2Institutional(params: {
  q?: string;
  unitId?: string;
  type?: string;
}): Promise<import('../types/api').V2GlobalSearchResponseDto> {
  const qs = new URLSearchParams();
  if (params.q) qs.set('q', params.q);
  if (params.unitId) qs.set('unitId', params.unitId);
  if (params.type) qs.set('type', params.type);
  const queryStr = qs.toString() ? `?${qs.toString()}` : '';
  const res = await authFetch(`${API_BASE}/dashboard/v2/search${queryStr}`);
  if (!res.ok) await throwApiError(res, 'Failed to search institutional records');
  return res.json();
}

export async function fetchV2Findings(params?: {
  unitId?: string;
  status?: string;
  severity?: string;
  overdueOnly?: boolean;
}): Promise<import('../types/api').V2CrossEntityFindingDto[]> {
  const qs = new URLSearchParams();
  if (params?.unitId) qs.set('unitId', params.unitId);
  if (params?.status) qs.set('status', params.status);
  if (params?.severity) qs.set('severity', params.severity);
  if (params?.overdueOnly) qs.set('overdueOnly', 'true');
  const queryStr = qs.toString() ? `?${qs.toString()}` : '';
  const res = await authFetch(`${API_BASE}/dashboard/v2/findings${queryStr}`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch cross-entity findings');
  return res.json();
}

export async function fetchV2EvidenceOverview(params?: {
  unitId?: string;
  auditId?: string;
  search?: string;
}): Promise<import('../types/api').V2CrossEntityEvidenceOverviewDto> {
  const qs = new URLSearchParams();
  if (params?.unitId) qs.set('unitId', params.unitId);
  if (params?.auditId) qs.set('auditId', params.auditId);
  if (params?.search) qs.set('search', params.search);
  const queryStr = qs.toString() ? `?${qs.toString()}` : '';
  const res = await authFetch(`${API_BASE}/dashboard/v2/evidence${queryStr}`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch cross-entity evidence overview');
  return res.json();
}

export async function fetchV2Reports(params?: {
  unitId?: string;
  fromUtc?: string;
  toUtc?: string;
}): Promise<import('../types/api').V2CrossEntityReportItemDto[]> {
  const qs = new URLSearchParams();
  if (params?.unitId) qs.set('unitId', params.unitId);
  if (params?.fromUtc) qs.set('fromUtc', params.fromUtc);
  if (params?.toUtc) qs.set('toUtc', params.toUtc);
  const queryStr = qs.toString() ? `?${qs.toString()}` : '';
  const res = await authFetch(`${API_BASE}/dashboard/v2/reports${queryStr}`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch cross-entity reports');
  return res.json();
}

// ==========================================
// V2-05-B: University-Wide Representative Lifecycle APIs
// ==========================================

export async function fetchUnitRepresentativesOverview(unitId?: string): Promise<import('../types/api').UnitRepresentativeOverviewDto> {
  const queryStr = unitId ? `?unitId=${encodeURIComponent(unitId)}` : '';
  const res = await authFetch(`${API_BASE}/unit-representatives${queryStr}`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch unit representatives overview');
  return res.json();
}

export async function fetchUnitRepresentativesHistory(unitId?: string): Promise<import('../types/api').UnitRepresentativeAssignmentDto[]> {
  const queryStr = unitId ? `?unitId=${encodeURIComponent(unitId)}` : '';
  const res = await authFetch(`${API_BASE}/unit-representatives/history${queryStr}`);
  if (!res.ok) await throwApiError(res, 'Failed to fetch unit representative history');
  return res.json();
}

export async function assignUnitRepresentative(payload: { userId: string; organizationalUnitId: string }): Promise<import('../types/api').UnitRepresentativeAssignmentDto> {
  const res = await authFetch(`${API_BASE}/unit-representatives/assign`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload)
  });
  if (!res.ok) await throwApiError(res, 'Failed to assign unit representative');
  return res.json();
}

export async function replaceUnitRepresentative(payload: { userId: string; organizationalUnitId: string }): Promise<import('../types/api').UnitRepresentativeAssignmentDto> {
  const res = await authFetch(`${API_BASE}/unit-representatives/replace`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload)
  });
  if (!res.ok) await throwApiError(res, 'Failed to replace unit representative');
  return res.json();
}

export async function revokeUnitRepresentative(assignmentId: string): Promise<import('../types/api').UnitRepresentativeAssignmentDto> {
  const res = await authFetch(`${API_BASE}/unit-representatives/revoke`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ assignmentId })
  });
  if (!res.ok) await throwApiError(res, 'Failed to revoke unit representative');
  return res.json();
}


