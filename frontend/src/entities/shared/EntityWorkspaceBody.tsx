import React, { useState } from 'react';
import type { CollegeProfileMetadata } from '../collegeProfiles';
import type { EntityExperienceConfig } from '../entityExperiences';
import type { EntityWorkspaceProps, EntityWorkspaceSubTab } from '../registry/entityWorkspaceTypes';
import { EntityAuditComponents } from './EntityAuditComponents';
import { EntityChecklistComponents } from './EntityChecklistComponents';
import { EntityEvidenceComponents } from './EntityEvidenceComponents';
import { EntityFindingsComponents } from './EntityFindingsComponents';
import { EntityOverviewComponents } from './EntityOverviewComponents';
import { EntityPolicyComponents } from './EntityPolicyComponents';
import { EntityReportComponents } from './EntityReportComponents';
import { EntityWorkspaceShell } from './EntityWorkspaceShell';
import { useEntityWorkspaceData } from './useEntityWorkspaceData';

interface EntityWorkspaceBodyProps extends EntityWorkspaceProps {
  profile: EntityExperienceConfig;
  collegeProfile?: CollegeProfileMetadata;
  highlights?: Array<{ labelAr: string; labelEn: string; valueAr: string; valueEn: string }>;
}

export const EntityWorkspaceBody: React.FC<EntityWorkspaceBodyProps> = ({
  unit,
  lang,
  isQualityManager,
  isRepresentative = false,
  currentUser,
  audits = [],
  profileDescriptor,
  subTab: controlledSubTab,
  onSubTabChange,
  profile,
  collegeProfile,
  highlights = [],
  onScheduleForUnit,
  onPromoteAudit,
  onStartEvidenceCollection,
  onOpenScope,
  onOpenChecklist,
  onOpenEvidenceWorkspace,
  onOpenFindings,
  onV1Transition,
  onOpenAiReview,
  onOpenReport
}) => {
  const isRtl = lang === 'ar';
  const [internalSubTab, setInternalSubTab] = useState<EntityWorkspaceSubTab>(
    isRepresentative && !isQualityManager ? 'submissions' : 'overview'
  );
  const activeSubTab = controlledSubTab ?? internalSubTab;
  const setSubTab = onSubTabChange ?? setInternalSubTab;

  const data = useEntityWorkspaceData(unit, audits, isQualityManager, isRepresentative);

  return (
    <EntityWorkspaceShell
      unit={unit}
      profile={profile}
      collegeProfile={collegeProfile}
      profileDescriptor={profileDescriptor}
      isRtl={isRtl}
      isQualityManager={isQualityManager}
      isRepresentative={isRepresentative}
      subTab={activeSubTab}
      onSubTabChange={setSubTab}
      onRefresh={data.refresh}
      onScheduleForUnit={onScheduleForUnit}
    >
      {activeSubTab === 'overview' && (
        <EntityOverviewComponents
          unit={unit}
          profile={profile}
          collegeProfile={collegeProfile}
          data={data}
          isRtl={isRtl}
          onNavigateSubTab={setSubTab}
          entitySpecificHighlights={highlights}
        />
      )}

      {activeSubTab === 'audits' && (
        <EntityAuditComponents
          unit={unit}
          unitAudits={data.unitAudits}
          isRtl={isRtl}
          isQualityManager={isQualityManager}
          onScheduleForUnit={onScheduleForUnit}
          onPromoteAudit={onPromoteAudit}
          onStartEvidenceCollection={onStartEvidenceCollection}
          onOpenScope={onOpenScope}
          onOpenChecklist={onOpenChecklist}
          onOpenEvidenceWorkspace={onOpenEvidenceWorkspace}
          onOpenFindings={onOpenFindings}
          onV1Transition={onV1Transition}
          onOpenAiReview={onOpenAiReview}
          onOpenReport={onOpenReport}
        />
      )}

      {activeSubTab === 'checklist' && (
        <EntityChecklistComponents
          unit={unit}
          catalog={data.catalog}
          loading={data.catalogLoading}
          error={data.catalogError}
          isRtl={isRtl}
        />
      )}

      {activeSubTab === 'submissions' && (
        <EntityEvidenceComponents
          unit={unit}
          unitSubmissions={data.unitSubmissions}
          submissionsState={data.submissionsState}
          unitEvidence={data.unitEvidence}
          evidenceState={data.evidenceState}
          unitAudits={data.unitAudits}
          isRtl={isRtl}
          isQualityManager={isQualityManager}
          isRepresentative={isRepresentative}
          currentUser={currentUser}
          onRetry={data.refresh}
          onOpenEvidenceWorkspace={onOpenEvidenceWorkspace}
        />
      )}

      {activeSubTab === 'findings' && (
        <EntityFindingsComponents
          unit={unit}
          unitFindings={data.unitFindings}
          findingsState={data.findingsState}
          isRtl={isRtl}
          isQualityManager={isQualityManager}
          onRetry={data.refresh}
        />
      )}

      {activeSubTab === 'policies' && (
        <EntityPolicyComponents
          unit={unit}
          unitPolicies={data.unitPolicies}
          policiesState={data.policiesState}
          policiesUnavailableForRole={data.policiesUnavailableForRole}
          isRtl={isRtl}
          onRetry={data.refresh}
        />
      )}

      {activeSubTab === 'reports' && (
        <EntityReportComponents
          unit={unit}
          unitReports={data.unitReports}
          reportsState={data.reportsState}
          unitAudits={data.unitAudits}
          isRtl={isRtl}
          isQualityManager={isQualityManager}
          onRetry={data.refresh}
          onOpenReport={onOpenReport}
        />
      )}
    </EntityWorkspaceShell>
  );
};
