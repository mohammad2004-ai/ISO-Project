import React from 'react';
import { COLLEGE_PROFILE_BY_CODE } from '../collegeProfiles';
import { V2_ENTITY_EXPERIENCES } from '../entityExperiences';
import type { EntityWorkspaceProps } from '../registry/entityWorkspaceTypes';
import { EntityWorkspaceBody } from '../shared/EntityWorkspaceBody';

export const FacultyEconomicsAdminWorkspace: React.FC<EntityWorkspaceProps> = (props) => {
  const collegeProfile = COLLEGE_PROFILE_BY_CODE.FAC_ECON_ADMIN;
  return (
    <EntityWorkspaceBody
      {...props}
      profile={V2_ENTITY_EXPERIENCES.COLLEGES}
      collegeProfile={collegeProfile}
      highlights={[
        {
          labelAr: 'مسار الاعتماد الأكاديمي',
          labelEn: 'Academic Governance Focus',
          valueAr: 'البرامج الإدارية والمالية والمحاسبية',
          valueEn: 'Business, Finance & Accounting'
        },
        {
          labelAr: 'الدليل المؤسسي المعتمد',
          labelEn: 'Applicable Catalogue',
          valueAr: 'نموذج الكليات (13 مجالاً / 32 سؤالاً)',
          valueEn: 'Colleges Profile (13D / 32Q)'
        }
      ]}
    />
  );
};
