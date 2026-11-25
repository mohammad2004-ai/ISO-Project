export interface HealthStatus {
  status: string;
  database: string;
  serverTimeUtc: string;
  system: string;
  error?: string | null;
}

export interface AuditsByStatus {
  draft: number;
  ready: number;
  evidenceCollection: number;
  assessment: number;
  qualityReview: number;
  correctiveActions?: number;
  capPlanRequired: number;
  readyForClosure: number;
  closed: number;
}

export interface RecentAuditSummary {
  id: string;
  organizationalUnitCode: string;
  organizationalUnitNameAr: string;
  organizationalUnitNameEn: string;
  standardCode: string;
  currentStatus: string;
  startDate: string;
  endDate: string;
  leadAuditorNameAr?: string | null;
  evidenceCount: number;
  openFindingsCount: number;
  completionPercentage: number;
}

export interface UrgentActionItem {
  auditId: string;
  unitNameAr: string;
  actionType: string;
  descriptionAr: string;
  dueDate: string;
  severity: 'High' | 'Medium' | 'Low';
}

export interface DashboardMetrics {
  activeAudits: number;
  completedAudits: number;
  verifiedEvidence: number;
  openCars: number;
  urgentActions: number;
  institutionalComplianceRate: number;
  auditsByStatus: AuditsByStatus;
  recentAudits: RecentAuditSummary[];
  urgentActionItems: UrgentActionItem[];
  submissions?: DashboardSubmissionSummary | null;
}

export interface OrganizationalUnit {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string;
  unitType: string;
  parentUnitId?: string | null;
  activeQualityOfficerNameAr?: string | null;
}

export interface QualityOfficerItem {
  appointmentId: string;
  organizationalUnitId: string;
  organizationalUnitCode: string;
  organizationalUnitNameAr: string;
  organizationalUnitNameEn: string;
  unitType: string;
  officerUserId: string;
  officerEmployeeNumber?: string | null;
  officerFullNameAr: string;
  officerFullNameEn: string;
  officerEmail: string;
  effectiveFromUtc: string;
  appointmentStatus: string;
  reason: string;
}

export interface TaskHandoverItem {
  taskId: string;
  taskDescription: string;
  disposition: 'Reassign' | 'Archive' | 'Escalate';
  notes?: string;
}

export interface AppointmentHistory {
  id: string;
  organizationalUnitId: string;
  previousOfficerUserId?: string | null;
  previousOfficerEmployeeNumber?: string | null;
  previousOfficerNameAr?: string | null;
  newOfficerUserId?: string;
  newOfficerEmployeeNumber?: string | null;
  newOfficerNameAr: string;
  appointedByNameAr: string;
  appointmentStatus: string;
  effectiveFromUtc: string;
  effectiveToUtc?: string | null;
  reason: string;
  terminationReason?: string | null;
  taskHandoverSummary?: TaskHandoverItem[] | null;
}

export interface RemoveOfficerRequest {
  organizationalUnitId: string;
  reason: string;
}

export interface CandidateUser {
  id: string;
  username: string;
  employeeNumber?: string | null;
  fullNameAr: string;
  fullNameEn: string;
  email: string;
}

export interface AppointOfficerRequest {
  organizationalUnitId: string;
  newOfficerUserId: string;
  reason: string;
  taskHandovers?: TaskHandoverItem[];
}

export interface IsoStandard {
  id: string;
  code: string;
  titleAr: string;
  titleEn: string;
  versionYear: number;
  clausesCount: number;
  requirementsCount: number;
}

export interface AuditCycle {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string;
  startDate: string;
  endDate: string;
  isActive: boolean;
}

export interface AuditItem {
  id: string;
  auditCycleId?: string | null;
  auditCycleCode?: string | null;
  organizationalUnitId: string;
  organizationalUnitCode: string;
  organizationalUnitNameAr: string;
  organizationalUnitNameEn: string;
  unitType: string;
  isoStandardId: string;
  standardCode: string;
  standardTitleAr: string;
  currentStatus: string;
  startDate: string;
  endDate: string;
  leadAuditorUserId?: string | null;
  leadAuditorNameAr?: string | null;
  leadAuditorEmail?: string | null;
  closureSummary?: string | null;
  finalComplianceRating?: string | null;
  closedAtUtc?: string | null;
  createdAtUtc: string;
}

export interface AuditTransitionHistory {
  id: string;
  fromStatus: string;
  toStatus: string;
  triggeredByNameAr: string;
  transitionedAtUtc: string;
  reason: string;
  idempotencyKey: string;
}

export interface AuditDetail extends AuditItem {
  transitions: AuditTransitionHistory[];
  isScopeRatified?: boolean;
  scopeRatifiedAtUtc?: string | null;
  scopeSnapshotSha256?: string | null;
  isOfficialReportFinalized?: boolean;
  officialReportNumber?: string | null;
}

export interface AssignLeadAuditorRequest {
  leadAuditorUserId: string;
  reason?: string;
}

export interface CreateAuditRequest {
  auditCycleId?: string;
  organizationalUnitId: string;
  isoStandardId: string;
  startDate: string;
  endDate: string;
  leadAuditorUserId?: string;
  scopeDescription?: string;
  idempotencyKey?: string;
}

export interface TransitionAuditRequest {
  toStatus: string;
  reason?: string;
  idempotencyKey: string;
  closureSummary?: string;
  finalComplianceRating?: string;
}

export interface UserProfile {
  id: string;
  username: string;
  employeeNumber?: string | null;
  fullNameAr: string;
  fullNameEn: string;
  email: string;
  roles: string[];
  assignedUnitId?: string | null;
  assignedUnitCode?: string | null;
  assignedUnitNameAr?: string | null;
  assignedUnitNameEn?: string | null;
}

export interface AuthTokenResponse {
  accessToken: string;
  tokenType: string;
  expiresAtUtc: string;
  user: UserProfile;
}

export interface LoginRequest {
  employeeNumber: string;
  password: string;
}

export interface DevLoginRequest {
  username: string;
  devSecret?: string;
}

// ==========================================
// Evidence Management Subsystem Contracts (Stage 6.3.1.1)
// ==========================================

export interface EvidenceDocumentDto {
  id: string;
  organizationalUnitId: string;
  organizationalUnitCode: string;
  organizationalUnitNameAr: string;
  documentCode: string;
  title: string;
  category: string;
  isActive: boolean;
  createdAtUtc: string;
  latestVersionNumber: number;
  totalVersionsCount: number;
}

export interface EvidenceVersionDto {
  id: string;
  auditId?: string | null;
  evidenceDocumentId: string;
  documentCode: string;
  documentTitle: string;
  versionNumber: number;
  sha256Hash: string;
  fileSizeBytes: number;
  mimeType: string;
  originalFileName: string;
  uploadedByUserId: string;
  uploadedByNameAr: string;
  uploadedAtUtc: string;
  revisionReason: string;
  technicalValidationStatus: 'PendingValidation' | 'Validated' | 'FailedValidation' | string;
  fileSecurityScanStatus: 'PendingScan' | 'Passed' | 'Failed' | 'Quarantined' | string;
  lifecycleStatus: 'Active' | 'Superseded' | 'Revoked' | string;
  supersededByVersionId?: string | null;
  validationScannedAtUtc?: string | null;
  securityScannedAtUtc?: string | null;
  scanResultReceivedAtUtc?: string | null;
  scanEventIngestedAtUtc?: string | null;
  validationNotes?: string | null;
}

export interface EvidenceRequirementMappingDto {
  id: string;
  auditId: string;
  isoRequirementId: string;
  requirementCode: string;
  requirementDescriptionAr: string;
  evidenceVersionId: string;
  evidenceDocumentId: string;
  documentCode: string;
  documentTitle: string;
  versionNumber: number;
  originalFileName: string;
  fileSizeBytes: number;
  mimeType: string;
  sha256Hash: string;
  sufficiencyStatus: 'NotEvaluated' | 'Sufficient' | 'PartiallySufficient' | 'Insufficient' | string;
  mappingOperationalStatus: 'PendingScan' | 'Active' | 'SupersededByRevision' | 'RevokedByRemediation' | string;
  statusReason?: string | null;
  isActive: boolean;
  reviewedByUserId?: string | null;
  reviewedByNameAr?: string | null;
  reviewedAtUtc?: string | null;
  auditorComments?: string | null;
  createdAtUtc: string;
}

export interface AuditEvidenceSummaryDto {
  auditId: string;
  currentStatus: string;
  organizationalUnitId: string;
  organizationalUnitNameAr: string;
  totalEvidenceCount: number;
  totalFileSizeBytes: number;
  mappings: EvidenceRequirementMappingDto[];
}

export interface CreateEvidenceDocumentRequest {
  organizationalUnitId: string;
  documentCode: string;
  title: string;
  category: string;
}

export interface UploadEvidenceVersionRequest {
  auditId: string;
  evidenceDocumentId: string;
  isoRequirementId?: string;
  revisionReason: string;
}

export interface CreateEvidenceRequirementMappingRequest {
  auditId: string;
  isoRequirementId: string;
  evidenceVersionId: string;
}

export interface EvaluateEvidenceSufficiencyRequest {
  sufficiencyStatus: 'Sufficient' | 'PartiallySufficient' | 'Insufficient';
  auditorComments?: string;
}

export interface SupersedeEvidenceVersionRequest {
  oldVersionId: string;
  newVersionId: string;
  reason: string;
}

export interface RevokeEvidenceVersionRequest {
  versionId: string;
  reason: string;
}

// ==========================================
// Corrective Action Plan (CAP) Contracts
// ==========================================

export type CapState =
  | 'NotAssigned'
  | 'Assigned'
  | 'PlanSubmitted'
  | 'PlanRejected'
  | 'PlanApproved'
  | 'EvidenceSubmitted'
  | 'EvidenceRejected'
  | 'Closed';

export type CapEventType =
  | 'ActionAssigned'
  | 'ActionPlanSubmitted'
  | 'ActionPlanRejected'
  | 'ActionPlanApproved'
  | 'VerificationEvidenceSubmitted'
  | 'VerificationEvidenceRejected'
  | 'ActionVerifiedAndClosed';

export interface SubmitCapEventRequest {
  findingId: string;
  auditId: string;
  eventType: CapEventType | string;
  idempotencyKey: string;
  assignedToUserId?: string | null;
  actionPlanDetails?: string | null;
  evidenceVersionId?: string | null;
  reviewNotes?: string | null;
}

export interface CapEventResultDto {
  eventId: string;
  findingId: string;
  auditId: string;
  sequenceNumber: number;
  eventType: string;
  previousState: string;
  currentState: string;
  actorUserId: string;
  assignedToUserId?: string | null;
  occurredAtUtc: string;
  isIdempotentReplay: boolean;
}

export interface CapProjectionDto {
  findingId: string;
  auditId: string;
  currentActionState: CapState | string;
  assignedToUserId?: string | null;
  latestSequenceNumber: number;
  lastEventId?: string | null;
  updatedAtUtc: string;
}

export interface CapEventItemDto {
  eventId: string;
  findingId: string;
  auditId: string;
  sequenceNumber: number;
  eventType: CapEventType | string;
  actorUserId: string;
  actorNameAr: string;
  assignedToUserId?: string | null;
  assignedToNameAr?: string | null;
  occurredAtUtc: string;
  actionPlanDetails?: string | null;
  evidenceVersionId?: string | null;
  reviewNotes?: string | null;
  idempotencyKey: string;
}

// ==========================================
// ISO Catalog, Scope & Findings Contracts
// ==========================================

export interface CatalogRatificationDto {
  id: string;
  ratificationStatus: string;
  ratificationDecreeRef: string;
  catalogSha256Fingerprint: string;
  matchesCurrentCatalog: boolean;
  ratifiedByUserId: string;
  ratifiedByNameAr: string;
  ratifiedAtUtc: string;
}

export interface IsoRequirementCatalogDto {
  requirementId: string;
  clauseId: string;
  clauseNumber: string;
  requirementCode: string;
  descriptionAr: string;
  descriptionEn: string;
  isMandatory: boolean;
  defaultEvidenceGuidance?: string | null;
}

export interface IsoClauseCatalogDto {
  clauseId: string;
  clauseNumber: string;
  titleAr: string;
  titleEn: string;
  parentClauseId?: string | null;
  requirements: IsoRequirementCatalogDto[];
}

export interface IsoStandardCatalogDto {
  standardId: string;
  code: string;
  titleAr: string;
  titleEn: string;
  versionYear: number;
  catalogSha256Fingerprint: string;
  clausesCount: number;
  requirementsCount: number;
  ratification?: CatalogRatificationDto | null;
  clauses: IsoClauseCatalogDto[];
}

export interface RatifyStandardCatalogRequest {
  ratificationDecreeRef: string;
}

export interface AuditScopeClassificationItemDto {
  classificationId?: string | null;
  isoRequirementId: string;
  clauseNumber: string;
  clauseTitleAr: string;
  requirementCode: string;
  descriptionAr: string;
  descriptionEn: string;
  isMandatory: boolean;
  applicabilityStatus: 'Applicable' | 'NotApplicable' | 'NotClassified' | string;
  nonApplicabilityJustification?: string | null;
  classifiedByUserId?: string | null;
  classifiedByNameAr?: string | null;
  classifiedAtUtc?: string | null;
}

export interface AuditScopeExemptionDto {
  id: string;
  auditId: string;
  decreeReference: string;
  justification: string;
  authorizedByUserId: string;
  authorizedByNameAr: string;
  authorizedAtUtc: string;
}

export interface AuditScopeSnapshotDto {
  id: string;
  auditId: string;
  catalogSha256Fingerprint: string;
  scopeSnapshotSha256: string;
  totalRequirementsCount: number;
  applicableCount: number;
  notApplicableCount: number;
  ratificationNotes?: string | null;
  ratifiedByUserId: string;
  ratifiedByNameAr: string;
  ratifiedAtUtc: string;
  snapshotPayloadJson: string;
}

export interface AuditScopeDto {
  auditId: string;
  isoStandardId: string;
  standardCode: string;
  currentStatus: string;
  isScopeLocked: boolean;
  isScopeRatified: boolean;
  isComplete: boolean;
  totalRequirementsCount: number;
  classifiedCount: number;
  applicableCount: number;
  notApplicableCount: number;
  unclassifiedCount: number;
  missingRequirementCodes: string[];
  catalogRatification?: CatalogRatificationDto | null;
  exemption?: AuditScopeExemptionDto | null;
  snapshot?: AuditScopeSnapshotDto | null;
  classifications: AuditScopeClassificationItemDto[];
}

export interface ScopeClassificationEntryRequest {
  isoRequirementId: string;
  applicabilityStatus: 'Applicable' | 'NotApplicable';
  nonApplicabilityJustification?: string;
}

export interface UpsertAuditScopeRequest {
  classifications: ScopeClassificationEntryRequest[];
}

export interface AuthorizeScopeExemptionRequest {
  decreeReference: string;
  justification: string;
}

export interface RatifyAuditScopeRequest {
  ratificationNotes?: string;
}

export type AuditFindingType =
  | 'MajorNonConformance'
  | 'MinorNonConformance'
  | 'NonConformance'
  | 'Observation'
  | 'OpportunityForImprovement';

export interface LogAuditFindingRequest {
  isoRequirementId?: string | null;
  checklistQuestionId?: string | null;
  findingType: AuditFindingType | string;
  description: string;
  responseDueDate?: string | null;
  correctiveActionResponse?: string | null;
}

export interface AuditFindingItemDto {
  id: string;
  auditId: string;
  isoRequirementId?: string | null;
  checklistQuestionId?: string | null;
  checklistQuestionCode?: string | null;
  requirementCode: string;
  clauseNumber: string;
  findingType: string;
  description: string;
  status: string;
  loggedByUserId: string;
  loggedByNameAr: string;
  loggedAtUtc: string;
  responseDueDate: string;
  correctiveActionResponse?: string | null;
}

// ==========================================
// V1 Policies, AI Advisory & Official Report
// ==========================================

export type PolicyCategory =
  | 'QualityPolicy'
  | 'Procedure'
  | 'HealthCenterProtocol'
  | 'Guideline'
  | 'Form';

export type PolicyStatus = 'Draft' | 'Active' | 'UnderReview' | 'Archived';

export interface PolicyDto {
  id: string;
  policyCode: string;
  titleAr: string;
  titleEn: string;
  category: PolicyCategory | string;
  unitCode: string;
  isoClauseReference?: string | null;
  version: string;
  versionNumber?: number;
  currentVersionId?: string | null;
  status: PolicyStatus | string;
  effectiveDate?: string | null;
  reviewDueDate?: string | null;
  ownerNameAr: string;
  ownerNameEn?: string;
  summaryAr: string;
  summaryEn?: string;
  documentReference?: string | null;
  originalFileName?: string | null;
  mimeType?: string | null;
  fileSizeBytes?: number | null;
  sha256Hash?: string | null;
  versionsCount?: number;
  linkedRequirementsCount?: number;
  linkedAuditsCount?: number;
  archivedAtUtc?: string | null;
  archiveReason?: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface PolicyVersionDto {
  id: string;
  qualityPolicyId: string;
  versionNumber: number;
  versionLabel: string;
  titleAr: string;
  titleEn: string;
  summaryAr: string;
  summaryEn: string;
  isoClauseReference?: string | null;
  lifecycleStatus: string;
  supersededByVersionId?: string | null;
  supersededAtUtc?: string | null;
  effectiveDate?: string | null;
  reviewDueDate?: string | null;
  documentReference?: string | null;
  originalFileName?: string | null;
  mimeType?: string | null;
  fileSizeBytes?: number | null;
  sha256Hash?: string | null;
  changeNotes?: string | null;
  createdByUserId: string;
  createdByNameAr: string;
  createdAtUtc: string;
}

export interface PolicyRequirementLinkDto {
  linkId: string;
  isoRequirementId: string;
  clauseNumber: string;
  requirementCode: string;
  descriptionAr: string;
  notes?: string | null;
  isActive: boolean;
  linkedAtUtc: string;
}

export interface PolicyAuditLinkDto {
  linkId: string;
  auditId: string;
  pinnedVersionId?: string | null;
  pinnedVersionLabel?: string | null;
  auditStatus: string;
  notes?: string | null;
  isActive: boolean;
  linkedAtUtc: string;
}

export interface PolicyDetailDto extends PolicyDto {
  versions: PolicyVersionDto[];
  linkedRequirements: PolicyRequirementLinkDto[];
  linkedAudits: PolicyAuditLinkDto[];
}

export interface SavePolicyRequest {
  policyCode: string;
  titleAr: string;
  titleEn?: string;
  category: PolicyCategory | string;
  unitCode: string;
  isoClauseReference?: string | null;
  version: string;
  status: PolicyStatus | string;
  effectiveDate?: string | null;
  reviewDueDate?: string | null;
  ownerNameAr?: string;
  ownerNameEn?: string;
  summaryAr?: string;
  summaryEn?: string;
  documentReference?: string | null;
  changeNotes?: string | null;
}

export interface CreatePolicyVersionRequest {
  versionLabel: string;
  titleAr: string;
  titleEn?: string;
  summaryAr?: string;
  summaryEn?: string;
  isoClauseReference?: string | null;
  lifecycleStatus: 'Draft' | 'Active' | 'UnderReview' | string;
  effectiveDate?: string | null;
  reviewDueDate?: string | null;
  documentReference?: string | null;
  changeNotes?: string | null;
}

export interface LinkPolicyRequirementsRequest {
  isoRequirementIds: string[];
  notes?: string;
}

export interface LinkPolicyAuditRequest {
  auditId: string;
  notes?: string;
}

export interface ArchivePolicyRequest {
  reason: string;
}

export interface AiServiceStatusDto {
  enabled: boolean;
  isOnline: boolean;
  processHealthy?: boolean;
  serviceReady?: boolean;
  dbReady?: boolean;
  inferenceReady?: boolean;
  operationalState?: 'READY' | 'DEGRADED_NO_INFERENCE' | 'SERVICE_UNAVAILABLE' | 'CIRCUIT_OPEN' | 'CONFIGURATION_ERROR' | 'DISABLED' | string;
  airGapped: boolean;
  serviceBaseUrl: string;
  configuredModel?: string | null;
  ollamaConnected: boolean;
  ollamaModelReady: boolean;
  availableModels: string[];
  configurationWarnings?: string[];
  circuitBreakerState?: string;
  consecutiveFailures?: number;
  circuitOpenedUntilUtc?: string | null;
  correlationId?: string | null;
  errorMessage?: string | null;
}

export interface AiMatchedLocatorDto {
  documentId: string;
  originalFilename: string;
  fileHashSha256?: string | null;
  pageNumber?: number | null;
  paragraphIndex?: number | null;
  tableIndex?: number | null;
  rowIndex?: number | null;
  cellIndex?: number | null;
  verbatimText: string;
}

export interface AiEpistemicBreakdownDto {
  verifiedFacts: string[];
  unsupportedClaims: string[];
  uncertainties: string[];
  agentErrors: string[];
}

export interface AiAgentTraceDto {
  id: string;
  sequenceNumber: number;
  traceId: string;
  criterionId: string;
  agentRole: string;
  agentStatus: string;
  modelName?: string | null;
  executionTimeMs: number;
  inputSummary: string;
  outputSummary: string;
  criticVerdict?: string | null;
  criticNotes?: string | null;
  createdAtUtc: string;
}

export interface AiEvaluatedEvidenceVersionDto {
  evidenceVersionId: string;
  evidenceDocumentId: string;
  versionNumber: number;
  documentCode: string;
  originalFileName: string;
  sha256Hash: string;
  transmissionMode: string;
  extractionNote?: string | null;
}

export interface AiDraftReviewDecisionDto {
  decisionId: string;
  sequenceNumber: number;
  decisionAction: string;
  previousReviewState: string;
  newReviewState: string;
  aiOriginalCategory: string;
  qmSelectedCategory?: string | null;
  editedSummaryAr?: string | null;
  decisionReason?: string | null;
  promotedFindingId?: string | null;
  correlationId: string;
  decidedByUserId: string;
  decidedByNameAr: string;
  decidedAtUtc: string;
}

export interface AiFindingDraftDto {
  draftId: string;
  runId?: string;
  auditId: string;
  sessionId: string;
  criterionId: string;
  isoRequirementId?: string | null;
  itemCode: string;
  clauseReference: string;
  criteriaText: string;
  aiConclusionCategory: string;
  summaryAr: string;
  rationaleAr?: string | null;
  candidateSimilarityScore?: number | null;
  adequacyStatus?: string | null;
  criticVerdict?: string | null;
  criticNotes?: string | null;
  matchedLocators: AiMatchedLocatorDto[];
  absenceRationale?: string | null;
  epistemicBreakdown?: AiEpistemicBreakdownDto | null;
  modelNames: string[];
  degradedMode: boolean;
  advisoryOnly: boolean;
  generatedAtUtc: string;
  reviewState?: string;
  qmDecisionStatus: 'PendingReview' | 'Accepted' | 'EditedAndAccepted' | 'Overridden' | 'Rejected' | string;
  qmFinalCategory?: string | null;
  qmEditedSummaryAr?: string | null;
  qmOverrideReason?: string | null;
  qmReviewedByUserId?: string | null;
  qmReviewedByNameAr?: string | null;
  qmReviewedAtUtc?: string | null;
  promotedFindingId?: string | null;
  promotedAtUtc?: string | null;
  decisionHistory?: AiDraftReviewDecisionDto[];
}

export interface AiAuditDraftBundleDto {
  auditId: string;
  runId?: string | null;
  runNumber?: number | null;
  lastRunSessionId?: string | null;
  correlationId?: string | null;
  lastRunAtUtc?: string | null;
  executionStatus?: string | null;
  degradedMode: boolean;
  usedLlmInference?: boolean;
  configuredModel?: string | null;
  usedModelNames: string[];
  summaryByCategory: Record<string, number>;
  evaluatedEvidenceCount: number;
  advisoryOnly: boolean;
  advisoryNotice?: string | null;
  scopeSnapshotSha256?: string | null;
  agentErrorsCount?: number;
  agentErrors?: string[];
  extractionWarnings?: string[];
  epistemicSummary?: AiEpistemicBreakdownDto | null;
  evaluatedEvidenceVersions?: AiEvaluatedEvidenceVersionDto[];
  agentTraces?: AiAgentTraceDto[];
  errorCode?: string | null;
  errorMessage?: string | null;
  drafts: AiFindingDraftDto[];
}

export interface TriggerAiAnalysisRequest {
  requirementIds?: string[];
  supplementalEvidenceText?: string;
  modelOverride?: string;
}

export interface QmDraftDecisionRequest {
  decision: 'Accept' | 'EditAndAccept' | 'Override' | 'Reject';
  qmFinalCategory?: string;
  editedSummaryAr?: string;
  overrideReason?: string;
  recordFormalFinding?: boolean;
}

export interface OfficialFindingReportItemDto {
  findingId: string;
  requirementCode: string;
  clauseNumber: string;
  findingType: string;
  severity: string;
  status: string;
  description: string;
  evidenceCitation?: string;
  createdAtUtc: string;
}

export interface ReportSectionDescriptor {
  sectionNumber: number;
  key: string;
  titleAr: string;
  titleEn: string;
}

export interface ReportSection1GeneralInfoDto {
  auditedEntityAr: string;
  auditedEntityEn: string;
  auditedEntityCode: string;
  auditTypeCode: string;
  auditTypeAr: string;
  auditTypeEn: string;
  auditStartDate: string;
  auditEndDate: string;
  auditorNameAr: string;
  auditorNameEn: string;
  referenceStandardAr: string;
  referenceStandardEn: string;
  manualReferenceNoteAr: string;
  manualReferenceNoteEn: string;
  reportNumber: string;
  auditCycleCode: string;
  currentAuditStatus: string;
}

export interface ReportScopeRequirementItemDto {
  clauseNumber: string;
  requirementCode: string;
  descriptionAr: string;
  descriptionEn: string;
  applicabilityStatus: string;
  nonApplicabilityJustification?: string | null;
  evidenceStateAr: string;
  evidenceStateEn: string;
}

export interface ReportLinkedPolicyCitationDto {
  policyCode: string;
  version: string;
  titleAr: string;
  titleEn: string;
  status: string;
  isoClauseReference?: string | null;
  sha256Hash?: string | null;
  documentReference?: string | null;
}

export interface ReportSection2AuditScopeDto {
  scopeNarrativeAr: string;
  scopeNarrativeEn: string;
  isScopeRatified: boolean;
  scopeRatifiedAtUtc?: string | null;
  catalogSha256Fingerprint?: string | null;
  scopeSnapshotSha256?: string | null;
  totalRequirementsCount: number;
  classifiedRequirementsCount: number;
  applicableRequirementsCount: number;
  notApplicableRequirementsCount: number;
  unclassifiedRequirementsCount: number;
  exemptionDecreeReference?: string | null;
  exemptionJustification?: string | null;
  requirements: ReportScopeRequirementItemDto[];
  linkedPolicies: ReportLinkedPolicyCitationDto[];
}

export interface ReportSection3MethodologyDto {
  standardMethodologyAr: string;
  standardMethodologyEn: string;
  executionTraceSummaryAr: string;
  executionTraceSummaryEn: string;
  evidenceDocumentsCount: number;
  activePassedVersionsCount: number;
  pendingScanVersionsCount: number;
  failedOrQuarantinedVersionsCount: number;
  workflowHistory: AuditTransitionHistory[];
}

export interface ReportStrengthItemDto {
  index: number;
  clauseNumber: string;
  requirementCode: string;
  descriptionAr: string;
  descriptionEn: string;
  evidenceCitation: string;
}

export interface ReportNonConformityItemDto {
  index: number;
  findingId: string;
  clauseNumber: string;
  requirementCode: string;
  description: string;
  reference: string;
  evidenceCitation: string;
  severity: string;
  status: string;
  loggedByNameAr: string;
  loggedAtUtc: string;
}

export interface ReportOpportunityItemDto {
  index: number;
  areaAr: string;
  areaEn: string;
  observation: string;
  impactAr: string;
  impactEn: string;
  sourceCitation: string;
}

export interface ReportRecommendationItemDto {
  index: number;
  recommendationId?: string | null;
  checklistQuestionCode?: string | null;
  recommendationAr: string;
  recommendationEn: string;
  actionTypeAr: string;
  actionTypeEn: string;
  responsibleAr: string;
  responsibleEn: string;
  timeline: string;
  provenance: string;
}

export interface ReportSection8OverallAssessmentDto {
  complianceLevelAr: string;
  complianceLevelEn: string;
  institutionalRatingAr?: string;
  institutionalRatingEn?: string;
  workflowClosureStatusAr?: string;
  workflowClosureStatusEn?: string;
  compliancePercentage?: number | null;
  compliancePercentageDisplayAr: string;
  compliancePercentageDisplayEn: string;
  riskLevelAr: string;
  riskLevelEn: string;
  thresholdPolicyNoteAr: string;
  thresholdPolicyNoteEn: string;
  hasIncompleteData: boolean;
  dataCompletenessNoteAr: string;
  dataCompletenessNoteEn: string;
}

export interface ReportSection9ConclusionDto {
  conclusionAr: string;
  conclusionEn: string;
  missingDataNoticeAr: string;
  missingDataNoticeEn: string;
}

export interface ReportSignatureRowDto {
  roleAr: string;
  roleEn: string;
  nameAr: string;
  nameEn: string;
  signOffStatusAr: string;
  signOffStatusEn: string;
  signedAtUtc?: string | null;
}

export interface ReportSection10ApprovalsDto {
  signatures: ReportSignatureRowDto[];
  finalizedByNameAr?: string | null;
  finalizedByNameEn?: string | null;
  finalizedAtUtc?: string | null;
  contentSha256?: string | null;
  advisoryBoundaryNoticeAr: string;
  advisoryBoundaryNoticeEn: string;
}

export interface FinalizeOfficialReportRequest {
  auditType?: 'Periodic' | 'FollowUp' | 'Special' | string;
  complianceLevel?: 'Compliant' | 'VeryGood' | 'PartiallyCompliant' | 'NonCompliant' | string;
  institutionalRating?: 'ممتاز' | 'جيد جداً' | 'جيد' | 'مقبول' | 'ضعيف' | string;
  riskLevel?: 'Low' | 'Medium' | 'High' | string;
  conclusionSummaryAr?: string;
  conclusionSummaryEn?: string;
  entityRepresentativeName?: string;
  auditorNameOverride?: string;
}

export type ReportExportFormat = 'pdf' | 'docx';
export type ReportExportLanguage = 'ar' | 'en' | 'bilingual';

export interface OfficialAuditReportDto {
  reportNumber: string;
  reportStatus?: 'DraftPreview' | 'Finalized' | string;
  generatedAtUtc: string;
  generatedByNameAr: string;
  generatedByNameEn?: string;
  audit: AuditDetail;
  totalCatalogRequirements: number;
  classifiedRequirementsCount: number;
  applicableRequirementsCount: number;
  notApplicableRequirementsCount: number;
  totalEvidenceDocuments: number;
  activePassedEvidenceVersions: number;
  pendingScanEvidenceVersions: number;
  failedOrQuarantinedVersions: number;
  sufficientMappingsCount: number;
  applicablePolicies: PolicyDto[];
  officialFindings: OfficialFindingReportItemDto[];
  reviewedAiDrafts: AiFindingDraftDto[];
  evidenceCoveragePercentage: number;
  overallStatementAr: string;
  overallStatementEn?: string;
  sectionsCatalog?: ReportSectionDescriptor[];
  section1GeneralInfo?: ReportSection1GeneralInfoDto;
  section2AuditScope?: ReportSection2AuditScopeDto;
  section3Methodology?: ReportSection3MethodologyDto;
  section4Strengths?: ReportStrengthItemDto[];
  section5NonConformities?: ReportNonConformityItemDto[];
  section6OpportunitiesForImprovement?: ReportOpportunityItemDto[];
  section7Recommendations?: ReportRecommendationItemDto[];
  section8OverallAssessment?: ReportSection8OverallAssessmentDto;
  section9Conclusion?: ReportSection9ConclusionDto;
  section10Approvals?: ReportSection10ApprovalsDto;
  checklistAppendix?: ReportChecklistAppendixDto | null;
}

// ==========================================
// DEV-07: Official University Institutional Checklist
// ==========================================

export type ChecklistAssessmentStatus = 'NotAssessed' | 'مطابق' | 'غير مطابق';
export type ChecklistEvidenceSlotCondition =
  | 'NotSubmitted'
  | 'Submitted'
  | 'Missing'
  | 'Outdated'
  | 'DraftUnsigned'
  | 'Verified';
export type AuditAuthorizationGateStatus =
  | 'PendingCurrentAuthorization'
  | 'AuthorizedByReference'
  | 'DiagnosticPreAuditOnly';

export interface InstitutionalRequiredEvidenceCatalogDto {
  id: string;
  domainId: string;
  domainCode: string;
  evidenceCode: string;
  sequenceInDomain: number;
  evidenceNameAr: string;
  evidenceNameEn: string;
  isoClauseHint?: string | null;
}

export interface InstitutionalQuestionCatalogDto {
  id: string;
  domainId: string;
  domainCode: string;
  questionCode: string;
  sequenceInDomain: number;
  sequenceGlobal: number;
  questionTextAr: string;
  questionTextEn: string;
  isoClauseHint?: string | null;
  isMandatory: boolean;
  requiredEvidenceCodes: string[];
}

export interface InstitutionalDomainCatalogDto {
  id: string;
  domainCode: string;
  domainScope: 'Shared' | 'UnitSpecific' | string;
  applicableUnitCode?: string | null;
  sequenceOrder: number;
  titleAr: string;
  titleEn: string;
  officialSourceSection: string;
  questions: InstitutionalQuestionCatalogDto[];
  requiredEvidenceItems: InstitutionalRequiredEvidenceCatalogDto[];
}

export interface InstitutionalHistoricalRecordDto {
  id: string;
  recordCode: string;
  unitCode: string;
  documentTitleAr: string;
  documentTitleEn: string;
  recordDate: string;
  formCode?: string | null;
  classification: string;
  signoffGapSummaryAr: string;
  signoffGapSummaryEn: string;
  handwrittenNotesSummaryAr?: string | null;
  linkedDomainCodes: string;
  evidenceWeight: string;
  sourceArchivePath: string;
}

export interface InstitutionalChecklistCatalogDto {
  checklistId: string;
  checklistCode: string;
  version: string;
  titleAr: string;
  titleEn: string;
  sourceDocumentName: string;
  sourceFormCode: string;
  sourceSha256?: string | null;
  status: string;
  totalDomains: number;
  sharedDomainsCount: number;
  unitSpecificDomainsCount: number;
  totalQuestions: number;
  totalRequiredEvidenceItems: number;
  domains: InstitutionalDomainCatalogDto[];
  historicalBaseline: InstitutionalHistoricalRecordDto[];
}

export type AuthorizationProvenanceStatus =
  | 'Unverified'
  | 'ReferenceEnteredPendingEvidence'
  | 'SupportingDocumentRecordedPendingAttestation'
  | 'DiagnosticPreAuditOnly'
  | 'QmAttestedWithSupportingDocument'
  | 'ExternallyVerified';

export interface AuditAuthorizationGateDto {
  auditId: string;
  authorizationStatus: AuditAuthorizationGateStatus | string;
  programmeReferenceCode?: string | null;
  cycleLabel?: string | null;
  notes?: string | null;
  historicalReferenceCode: string;
  authorizedByUserId?: string | null;
  authorizedByNameAr?: string | null;
  authorizedAtUtc?: string | null;
  issuingAuthority?: string | null;
  documentTitle?: string | null;
  issueDate?: string | null;
  applicableUnitCode?: string | null;
  sourceDocumentId?: string | null;
  sourceDocumentSha256?: string | null;
  provenanceStatus?: AuthorizationProvenanceStatus | string;
  attestedByUserId?: string | null;
  attestedByNameAr?: string | null;
  attestedAtUtc?: string | null;
  attestationStatement?: string | null;
  revisionNumber?: number;
  activeAcademicCycle?: string;
  externalVerificationSupported?: boolean;
  verificationDisclosureAr?: string;
  verificationDisclosureEn?: string;
  updatedAtUtc: string;
}

export interface UpdateAuditAuthorizationGateRequest {
  authorizationStatus: AuditAuthorizationGateStatus | string;
  programmeReferenceCode?: string | null;
  cycleLabel?: string | null;
  notes?: string | null;
  issuingAuthority?: string | null;
  documentTitle?: string | null;
  issueDate?: string | null;
  applicableUnitCode?: string | null;
  sourceDocumentId?: string | null;
  sourceDocumentSha256?: string | null;
  qmAttestationConfirmed?: boolean;
  attestationStatement?: string | null;
  changeReason?: string | null;
}

export interface AuditAuthorizationGateEventDto {
  id: string;
  revisionNumber: number;
  previousAuthorizationStatus?: string | null;
  newAuthorizationStatus: string;
  previousProvenanceStatus?: string | null;
  newProvenanceStatus: string;
  programmeReferenceCode?: string | null;
  cycleLabel?: string | null;
  applicableUnitCode?: string | null;
  issuingAuthority?: string | null;
  documentTitle?: string | null;
  issueDate?: string | null;
  sourceDocumentId?: string | null;
  sourceDocumentSha256?: string | null;
  attestationStatement?: string | null;
  changeReason?: string | null;
  actorUserId: string;
  actorNameAr?: string | null;
  recordedAtUtc: string;
}

export interface AuditChecklistEvidenceLinkItemDto {
  linkId: string;
  evidenceDocumentId: string;
  documentCode: string;
  documentTitle: string;
  evidenceVersionId: string;
  versionNumber: number;
  fileName: string;
  lifecycleStatus: string;
  fileSecurityScanStatus: string;
  technicalValidationStatus: string;
  observationNote?: string | null;
  isActive: boolean;
  linkedAtUtc: string;
  linkedByNameAr: string;
}

export interface AuditChecklistRequiredEvidenceSlotDto {
  requiredEvidenceItemId: string;
  domainId: string;
  domainCode: string;
  evidenceCode: string;
  sequenceInDomain: number;
  evidenceNameAr: string;
  evidenceNameEn: string;
  isoClauseHint?: string | null;
  slotCondition: ChecklistEvidenceSlotCondition | string;
  observationNote?: string | null;
  observationUpdatedAtUtc?: string | null;
  linkedEvidence: AuditChecklistEvidenceLinkItemDto[];
}

export interface AuditChecklistLinkedFindingDto {
  findingId: string;
  findingType: string;
  description: string;
  findingStatus: string;
  capActionState?: string | null;
  loggedAtUtc: string;
}

export interface AuditChecklistQuestionStateDto {
  questionId: string;
  domainId: string;
  domainCode: string;
  domainScope: 'Shared' | 'UnitSpecific' | string;
  questionCode: string;
  sequenceInDomain: number;
  sequenceGlobal: number;
  questionTextAr: string;
  questionTextEn: string;
  isoClauseHint?: string | null;
  assessmentStatus: ChecklistAssessmentStatus | string;
  auditorObservation?: string | null;
  assessedByUserId?: string | null;
  assessedByNameAr?: string | null;
  assessedAtUtc?: string | null;
  humanVerificationStatus: string;
  requiredEvidenceCodes: string[];
  linkedFindings: AuditChecklistLinkedFindingDto[];
}

export interface AuditChecklistDomainDto {
  domainId: string;
  domainCode: string;
  domainScope: 'Shared' | 'UnitSpecific' | string;
  applicableUnitCode?: string | null;
  sequenceOrder: number;
  titleAr: string;
  titleEn: string;
  officialSourceSection: string;
  totalQuestions: number;
  assessedQuestions: number;
  compliantQuestions: number;
  nonCompliantQuestions: number;
  questions: AuditChecklistQuestionStateDto[];
  requiredEvidenceSlots: AuditChecklistRequiredEvidenceSlotDto[];
}

export interface AuditChecklistWorkspaceDto {
  auditId: string;
  unitCode: string;
  unitNameAr: string;
  unitNameEn: string;
  auditStatus: string;
  checklistId: string;
  checklistCode: string;
  checklistVersion: string;
  checklistTitleAr: string;
  checklistTitleEn: string;
  sourceFormCode: string;
  totalDomains: number;
  sharedDomainsCount: number;
  unitSpecificDomainsCount: number;
  totalQuestions: number;
  assessedCount: number;
  compliantCount: number;
  nonCompliantCount: number;
  notAssessedCount: number;
  assessmentCompletionPercentage: number;
  assessedComplianceRatePercentage?: number | null;
  totalRequiredEvidenceItems: number;
  coveredRequiredEvidenceItems: number;
  authorizationGate: AuditAuthorizationGateDto;
  domains: AuditChecklistDomainDto[];
  historicalBaseline: InstitutionalHistoricalRecordDto[];
}

export interface UpdateChecklistQuestionAssessmentRequest {
  assessmentStatus: ChecklistAssessmentStatus | string;
  auditorObservation?: string | null;
}

export interface UpdateChecklistEvidenceObservationRequest {
  slotCondition: ChecklistEvidenceSlotCondition | string;
  observationNote?: string | null;
}

export interface LinkChecklistEvidenceRequest {
  evidenceVersionId: string;
  observationNote?: string | null;
}

export interface CreateChecklistQuestionFindingRequest {
  findingType: AuditFindingType | string;
  description: string;
  optionalIsoRequirementId?: string | null;
  responseDueDate?: string | null;
  correctiveActionResponse?: string | null;
}

export interface LinkExistingFindingToChecklistQuestionRequest {
  findingId: string;
  notes?: string | null;
}

export interface CreateOfficialReportRecommendationRequest {
  recommendationAr: string;
  recommendationEn?: string | null;
  checklistQuestionId?: string | null;
  actionTypeAr?: string | null;
  actionTypeEn?: string | null;
  responsibleAr?: string | null;
  responsibleEn?: string | null;
  timeline?: string | null;
}

export interface ReportChecklistAppendixItemDto {
  sequenceGlobal: number;
  domainCode: string;
  domainScope: string;
  domainTitleAr: string;
  domainTitleEn: string;
  questionCode: string;
  questionTextAr: string;
  questionTextEn: string;
  assessmentStatus: ChecklistAssessmentStatus | string;
  auditorObservation?: string | null;
  evidenceSummary: string;
  findingsSummary: string;
}

export interface ReportChecklistAppendixDto {
  checklistId: string;
  checklistCode: string;
  checklistVersion: string;
  titleAr: string;
  titleEn: string;
  totalDomains: number;
  sharedDomainsCount: number;
  unitSpecificDomainsCount: number;
  totalQuestions: number;
  assessedCount: number;
  compliantCount: number;
  nonCompliantCount: number;
  notAssessedCount: number;
  totalRequiredEvidenceItems: number;
  coveredRequiredEvidenceItems: number;
  authorizationGateStatus: string;
  authorizationProgrammeRef?: string | null;
  historicalReferenceCode: string;
  authorizationCycleLabel?: string | null;
  authorizationUnitCode?: string | null;
  authorizationProvenanceStatus?: string | null;
  authorizationIssuingAuthority?: string | null;
  authorizationDocumentTitle?: string | null;
  authorizationIssueDate?: string | null;
  authorizationSourceDocumentId?: string | null;
  authorizationSourceDocumentSha256?: string | null;
  authorizationAttestedAtUtc?: string | null;
  verificationDisclosureAr?: string;
  verificationDisclosureEn?: string;
  completenessNoticeAr: string;
  completenessNoticeEn: string;
  items: ReportChecklistAppendixItemDto[];
}

export type SubmissionRequestStatus =
  | 'Requested'
  | 'DraftInProgress'
  | 'Submitted'
  | 'UnderReview'
  | 'ReturnedForCorrection'
  | 'Resubmitted'
  | 'AcceptedForAuditReview';

export type SubmissionSecurityScanStatus =
  | 'PendingScan'
  | 'Passed'
  | 'Failed'
  | 'Quarantined';

export interface DashboardSubmissionSummary {
  totalRequests: number;
  pendingUnitAction: number;
  incomingSubmittedForReview: number;
  underReview: number;
  returnedForCorrection: number;
  acceptedForAuditReview: number;
}

export interface SubmissionRequestEligibleAuditDto {
  auditId: string;
  currentStatus: string;
  unitCode: string;
  unitNameAr: string;
  unitNameEn: string;
  isoStandardCode: string;
  auditCycleCode?: string | null;
  startDate: string;
  endDate: string;
}

export interface SubmissionAttachmentDto {
  id: string;
  submissionRequestId: string;
  submissionRevisionId: string;
  originalFileName: string;
  sanitizedFileName: string;
  mimeType: string;
  fileSizeBytes: number;
  sha256Hash: string;
  description?: string | null;
  uploadedByUserId: string;
  uploadedByNameAr: string;
  uploadedByNameEn: string;
  uploadedAtUtc: string;
  isRemoved: boolean;
  fileSecurityScanStatus: SubmissionSecurityScanStatus | string;
  scannerIdentity?: string | null;
  scannerName?: string | null;
  securityScannedAtUtc?: string | null;
  securityScanNotes?: string | null;
  promotedEvidenceDocumentId?: string | null;
  promotedEvidenceVersionId?: string | null;
  promotedByUserId?: string | null;
  promotedAtUtc?: string | null;
}

export interface SubmissionRevisionDto {
  id: string;
  submissionRequestId: string;
  revisionNumber: number;
  parentRevisionId?: string | null;
  status: string;
  executiveSummary: string;
  activitiesCompleted: string;
  challengesAndRisks: string;
  correctiveActionsSummary: string;
  additionalNotes: string;
  structuredResponses: Record<string, string>;
  packageSha256?: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  submittedByUserId?: string | null;
  submittedByNameAr?: string | null;
  submittedByNameEn?: string | null;
  submittedAtUtc?: string | null;
  reviewStartedByUserId?: string | null;
  reviewStartedAtUtc?: string | null;
  reviewedByUserId?: string | null;
  reviewedByNameAr?: string | null;
  reviewedByNameEn?: string | null;
  reviewedAtUtc?: string | null;
  reviewDecision?: string | null;
  reviewComment?: string | null;
  attachments: SubmissionAttachmentDto[];
}

export interface SubmissionEventDto {
  id: string;
  submissionRequestId: string;
  submissionRevisionId?: string | null;
  attachmentId?: string | null;
  eventType: string;
  fromStatus?: string | null;
  toStatus?: string | null;
  revisionNumber?: number | null;
  actorUserId?: string | null;
  actorNameAr?: string | null;
  actorNameEn?: string | null;
  actorRole: string;
  commentText?: string | null;
  packageSha256?: string | null;
  createdAtUtc: string;
}

export interface SubmissionRequestSummaryDto {
  id: string;
  auditId: string;
  auditStatus: string;
  auditCycleCode?: string | null;
  isoStandardCode?: string | null;
  organizationalUnitId: string;
  unitCode: string;
  unitNameAr: string;
  unitNameEn: string;
  title: string;
  description: string;
  requiredReportFields: string[];
  requiredEvidenceDescriptions: string[];
  status: SubmissionRequestStatus | string;
  dueDate?: string | null;
  createdByUserId: string;
  createdByNameAr: string;
  createdByNameEn: string;
  createdAtUtc: string;
  updatedAtUtc: string;
  latestRevisionId?: string | null;
  latestRevisionNumber: number;
  lastSubmittedAtUtc?: string | null;
  latestReviewComment?: string | null;
  acceptedAtUtc?: string | null;
  activeAttachmentsCount: number;
  versionToken: number;
}

export interface SubmissionRequestDetailDto {
  request: SubmissionRequestSummaryDto;
  revisions: SubmissionRevisionDto[];
  events: SubmissionEventDto[];
}

export interface CreateSubmissionRequestPayload {
  auditId: string;
  title: string;
  description: string;
  requiredReportFields?: string[];
  requiredEvidenceDescriptions?: string[];
  dueDate?: string | null;
  idempotencyKey?: string;
}

export interface SaveSubmissionDraftPayload {
  executiveSummary?: string;
  activitiesCompleted?: string;
  challengesAndRisks?: string;
  correctiveActionsSummary?: string;
  additionalNotes?: string;
  structuredResponses?: Record<string, string>;
  expectedVersionToken?: number;
}

export interface SubmitSubmissionPackagePayload extends SaveSubmissionDraftPayload {
  idempotencyKey?: string;
}

export interface PromoteSubmissionAttachmentPayload {
  documentCode?: string;
  documentTitle?: string;
  category?: string;
  revisionReason?: string;
}

// Phase 2B Addendum: Health Center Representative Lifecycle Management
export interface HealthCenterRepCurrentDto {
  hasActiveRep: boolean;
  assignmentStatus: 'Active' | 'Unassigned' | string;
  organizationalUnitId: string;
  unitCode: string;
  unitNameAr: string;
  unitNameEn: string;
  assignmentId?: string | null;
  userId?: string | null;
  username?: string | null;
  employeeNumber?: string | null;
  fullNameAr?: string | null;
  fullNameEn?: string | null;
  email?: string | null;
  assignedByUserId?: string | null;
  assignedByNameAr?: string | null;
  effectiveFromUtc?: string | null;
  reason?: string | null;
}

export interface HealthCenterRepCandidateDto {
  id: string;
  username: string;
  employeeNumber?: string | null;
  fullNameAr: string;
  fullNameEn: string;
  email: string;
  isCurrentHealthCenterRep: boolean;
  hasQualityOfficerRole: boolean;
  hasQualityManagerRole: boolean;
}

export interface HealthCenterRepHistoryItemDto {
  id: string;
  organizationalUnitId: string;
  unitCode: string;
  userId: string;
  username: string;
  employeeNumber?: string | null;
  fullNameAr: string;
  fullNameEn: string;
  email: string;
  previousRepUserId?: string | null;
  previousRepNameAr?: string | null;
  previousRepNameEn?: string | null;
  assignedByUserId: string;
  assignedByNameAr: string;
  revokedByUserId?: string | null;
  revokedByNameAr?: string | null;
  assignmentStatus: 'Active' | 'Revoked' | 'Replaced' | string;
  reason: string;
  terminationReason?: string | null;
  effectiveFromUtc: string;
  effectiveToUtc?: string | null;
}

export interface AssignHealthCenterRepPayload {
  userId: string;
  reason: string;
}

export interface RevokeHealthCenterRepPayload {
  reason: string;
}

export interface ReplaceHealthCenterRepPayload {
  newUserId: string;
  reason: string;
}

export interface V2EntityProfileDescriptor {
  unitCode: string;
  nameAr: string;
  nameEn: string;
  categoryAr: string;
  categoryEn: string;
  workflowFocusAr: string;
  workflowFocusEn: string;
  sharedDomainsCount: number;
  unitSpecificDomainsCount: number;
  expectedTotalDomains: number;
  expectedTotalQuestions: number;
  expectedTotalEvidenceItems: number;
  uxActivationStatus: string;
  sourcePagePdf: number;
}

export interface V2CatalogueImportDryRunReport {
  sourceJsonPath: string;
  sourceJsonSha256: string;
  sourceCatalogueId: string;
  sourcePdfFileName: string;
  sourcePdfSha256: string;
  targetChecklistCode: string;
  targetVersion: string;
  sourceValidationPassed: boolean;
  validationErrors: string[];
  commonDomainsCount: number;
  commonQuestionsCount: number;
  commonEvidenceItemsCount: number;
  entitySpecificDomainsCount: number;
  entitySpecificQuestionsCount: number;
  entitySpecificEvidenceItemsCount: number;
  uniqueDomainsCount: number;
  uniqueQuestionsCount: number;
  uniqueEvidenceItemsCount: number;
  questionsWithMissingEnTranslation: number;
  evidenceItemsWithMissingEnTranslation: number;
  activationGatePassed: boolean;
  activationGateBlockingReasons: string[];
  v2AlreadyActiveAndExactMatch: boolean;
  dryRunFingerprint: string;
}

export interface AuditChecklistBackfillDryRunReport {
  totalAudits: number;
  alreadyBound: number;
  resolvableFromArtifacts: number;
  resolvableBySoleV1Rule: number;
  conflictingReferences: number;
  missingChild: number;
  manualReviewRequired: number;
  noCatalogueApplicable: number;
  dryRunFingerprint: string;
}

// ==========================================
// V2-05-A: Quality Manager Command Center
// ==========================================

export interface V2EntityOperationalSummaryDto {
  unitId: string;
  code: string;
  nameAr: string;
  nameEn: string;
  unitType: string;
  experienceCode: string;
  category: 'College' | 'AdminService' | string;
  isActive: boolean;
  operationalStatus: string;
  activeAuditCount: number;
  draftAuditCount: number;
  completedAuditCount: number;
  totalAuditCount: number;
  pendingSubmissionCount: number;
  incomingSubmissionCount: number;
  openFindingsCount: number;
  overdueFindingsCount: number;
  outstandingCapCount: number;
  verifiedEvidenceCount: number;
  missingEvidenceCount: number;
  policiesCount: number;
  lastActivityAtUtc?: string | null;
  lastActivitySummaryAr?: string | null;
  lastActivitySummaryEn?: string | null;
}

export interface V2RecentActivityDto {
  activityType: string;
  entityUnitId: string;
  entityCode: string;
  entityNameAr: string;
  entityNameEn: string;
  referenceId: string;
  titleAr: string;
  titleEn: string;
  status: string;
  timestampUtc: string;
}

export interface V2InstitutionalOverviewDto {
  totalSupportedEntities: number;
  totalColleges: number;
  totalAdminAndServiceEntities: number;
  activeAudits: number;
  draftAudits: number;
  auditsAwaitingAction: number;
  auditsInProgress: number;
  completedAudits: number;
  institutionalComplianceRate: number;
  pendingSubmissions: number;
  incomingSubmissions: number;
  pendingReviews: number;
  verifiedEvidence: number;
  missingEvidence: number;
  openFindings: number;
  correctiveActionsInProgress: number;
  overdueCorrectiveActions: number;
  policiesCount: number;
  auditsByStatus: AuditsByStatus;
  submissions: DashboardSubmissionSummary;
  entities: V2EntityOperationalSummaryDto[];
  recentlyCompletedActivities: V2RecentActivityDto[];
}

export interface V2GlobalSearchItemDto {
  itemType: 'Entity' | 'Audit' | 'Evidence' | 'Submission' | 'Finding' | 'Report' | string;
  id: string;
  auditId?: string | null;
  unitId: string;
  unitCode: string;
  unitNameAr: string;
  unitNameEn: string;
  titleAr: string;
  titleEn: string;
  subtitle?: string | null;
  status: string;
  timestampUtc?: string | null;
}

export interface V2GlobalSearchResponseDto {
  query: string;
  totalCount: number;
  items: V2GlobalSearchItemDto[];
}

export interface V2CrossEntityFindingDto {
  findingId: string;
  auditId: string;
  unitId: string;
  unitCode: string;
  unitNameAr: string;
  unitNameEn: string;
  standardCode: string;
  auditStatus: string;
  clauseReference?: string | null;
  severity: string;
  descriptionAr: string;
  descriptionEn?: string | null;
  status: string;
  responseDueDate?: string | null;
  isOverdue: boolean;
  capStatus: string;
  capActionsCount: number;
}

export interface V2MissingEvidenceAuditItemDto {
  auditId: string;
  unitId: string;
  unitCode: string;
  unitNameAr: string;
  unitNameEn: string;
  standardCode: string;
  auditStatus: string;
  totalChecklistQuestions: number;
  verifiedMappedQuestions: number;
  missingQuestionsCount: number;
}

export interface V2CrossEntityEvidenceOverviewDto {
  totalDocuments: number;
  totalVerifiedVersions: number;
  totalMissingQuestions: number;
  documents: EvidenceDocumentDto[];
  missingEvidenceAudits: V2MissingEvidenceAuditItemDto[];
}

export interface V2CrossEntityReportItemDto {
  auditId: string;
  unitId: string;
  unitCode: string;
  unitNameAr: string;
  unitNameEn: string;
  standardCode: string;
  auditCycleNameAr: string;
  auditStatus: string;
  finalComplianceRating?: string | null;
  isFinalized: boolean;
  finalizedAtUtc?: string | null;
  startDate: string;
  endDate: string;
  openFindingsCount: number;
  evidenceCount: number;
}

// ==========================================
// V2-05-B: University-Wide Representative Lifecycle
// ==========================================

export interface UnitRepresentativeUnitSummaryDto {
  unitId: string;
  code: string;
  nameAr: string;
  nameEn: string;
  unitType: string;
  isActive: boolean;
  activeAssignmentId?: string | null;
  activeUserId?: string | null;
  activeUserNameAr?: string | null;
  activeUserEmployeeNumber?: string | null;
}

export interface UnitRepresentativeCandidateDto {
  id: string;
  username: string;
  employeeNumber?: string | null;
  fullNameAr: string;
  fullNameEn: string;
  email: string;
  isActive: boolean;
  isQualityManager: boolean;
}

export interface UnitRepresentativeAssignmentDto {
  id: string;
  userId: string;
  username: string;
  employeeNumber?: string | null;
  fullNameAr: string;
  fullNameEn: string;
  roleName: string;
  organizationalUnitId: string;
  unitCode: string;
  unitNameAr: string;
  unitNameEn: string;
  isActive: boolean;
  assignedAtUtc: string;
  assignedByUserId?: string | null;
  revokedAtUtc?: string | null;
}

export interface UnitRepresentativeOverviewDto {
  activeAssignments: UnitRepresentativeAssignmentDto[];
  operationalUnits: UnitRepresentativeUnitSummaryDto[];
  candidates: UnitRepresentativeCandidateDto[];
}



