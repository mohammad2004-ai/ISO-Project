import React from 'react';
import type { OrganizationalUnit, UserProfile } from '../../types/api';
import { UnitSubmissionsWorkspace } from './UnitSubmissionsWorkspace';

interface HealthCenterSubmissionsWorkspaceProps {
  currentUser: UserProfile;
  isRtl: boolean;
}

/**
 * V1 Health Center compatibility adapter over UnitSubmissionsWorkspace.
 * Preserves the exact V1 Health Center portal title, test ID, and scope.
 */
export const HealthCenterSubmissionsWorkspace: React.FC<HealthCenterSubmissionsWorkspaceProps> = ({
  currentUser,
  isRtl
}) => {
  const healthCenterUnit: OrganizationalUnit = {
    id: currentUser.assignedUnitId || 'HEALTH_CENTER',
    code: currentUser.assignedUnitCode || 'HEALTH_CENTER',
    nameAr: currentUser.assignedUnitNameAr || 'المركز الصحي الجامعي',
    nameEn: currentUser.assignedUnitNameEn || 'University Health Center',
    unitType: 'ServiceUnit',
    parentUnitId: null
  };

  return (
    <UnitSubmissionsWorkspace
      unit={healthCenterUnit}
      currentUser={currentUser}
      isRtl={isRtl}
      compatibilityTestId="hc-submissions-workspace"
      portalTitleOverrideAr="بوابة المكلّف برفع تقارير المركز الصحي"
      portalTitleOverrideEn="Health Center Submission Officer Portal"
    />
  );
};
