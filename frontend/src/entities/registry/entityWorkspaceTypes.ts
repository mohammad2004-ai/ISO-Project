import type React from 'react';
import type {
  AuditItem,
  InstitutionalChecklistCatalogDto,
  OrganizationalUnit,
  PolicyDto,
  SubmissionRequestSummaryDto,
  UserProfile,
  V2CrossEntityEvidenceOverviewDto,
  V2CrossEntityFindingDto,
  V2CrossEntityReportItemDto,
  V2EntityProfileDescriptor
} from '../../types/api';
import type { CollegeProfileMetadata } from '../collegeProfiles';
import type { EntityExperienceConfig, V2EntityCode } from '../entityExperiences';

export type EntityWorkspaceSubTab =
  | 'overview'
  | 'audits'
  | 'checklist'
  | 'submissions'
  | 'findings'
  | 'policies'
  | 'reports';

export interface EntityWorkspaceCallbacks {
  onScheduleForUnit?: (unitId: string) => void;
  onPromoteAudit?: (audit: AuditItem) => void;
  onStartEvidenceCollection?: (audit: AuditItem) => void;
  onOpenScope?: (audit: AuditItem) => void;
  onOpenChecklist?: (audit: AuditItem) => void;
  onOpenEvidenceWorkspace?: (audit: AuditItem) => void;
  onOpenFindings?: (audit: AuditItem) => void;
  onV1Transition?: (audit: AuditItem) => void;
  onOpenAiReview?: (audit: AuditItem) => void;
  onOpenReport?: (audit: AuditItem) => void;
}

export interface EntityWorkspaceProps extends EntityWorkspaceCallbacks {
  unit: OrganizationalUnit;
  lang: 'ar' | 'en';
  isQualityManager: boolean;
  isRepresentative?: boolean;
  currentUser?: UserProfile | null;
  audits?: AuditItem[];
  profileDescriptor?: V2EntityProfileDescriptor | null;
  subTab?: EntityWorkspaceSubTab;
  onSubTabChange?: (tab: EntityWorkspaceSubTab) => void;
  onReturnToCommandCenter?: () => void;
}

export interface EntityWorkspaceDefinition {
  unitCode: string;
  experienceCode: V2EntityCode;
  category: 'College' | 'AdminService';
  routeSlug: string;
  titleAr: string;
  titleEn: string;
  profile: EntityExperienceConfig;
  collegeProfile?: CollegeProfileMetadata;
  component: React.ComponentType<EntityWorkspaceProps>;
}

export type WorkspaceResolutionResult =
  | {
      status: 'resolved';
      definition: EntityWorkspaceDefinition;
      unit: OrganizationalUnit;
    }
  | {
      status: 'unmapped';
      unitCode: string;
      unit?: OrganizationalUnit;
      reason: 'UNKNOWN_UNIT_CODE' | 'STRUCTURAL_ONLY_UNIT' | 'MISSING_UNIT_RECORD';
    };

export type DomainLoadStatus = 'idle' | 'loading' | 'success' | 'forbidden' | 'error' | 'unsupported';

export interface DomainLoadState<T> {
  status: DomainLoadStatus;
  data: T;
  errorMessage?: string | null;
}

export interface EntityWorkspaceDataState {
  catalog: InstitutionalChecklistCatalogDto | null;
  catalogLoading: boolean;
  catalogError: string | null;
  catalogState: DomainLoadState<InstitutionalChecklistCatalogDto | null>;
  unitAudits: AuditItem[];
  unitPolicies: PolicyDto[];
  policiesState: DomainLoadState<PolicyDto[]>;
  policiesUnavailableForRole: boolean;
  unitSubmissions: SubmissionRequestSummaryDto[];
  submissionsState: DomainLoadState<SubmissionRequestSummaryDto[]>;
  unitFindings: V2CrossEntityFindingDto[];
  findingsState: DomainLoadState<V2CrossEntityFindingDto[]>;
  unitEvidence: V2CrossEntityEvidenceOverviewDto | null;
  evidenceState: DomainLoadState<V2CrossEntityEvidenceOverviewDto | null>;
  unitReports: V2CrossEntityReportItemDto[];
  reportsState: DomainLoadState<V2CrossEntityReportItemDto[]>;
  opsDataLoading: boolean;
  opsDataError: string | null;
  refresh: () => void;
}
