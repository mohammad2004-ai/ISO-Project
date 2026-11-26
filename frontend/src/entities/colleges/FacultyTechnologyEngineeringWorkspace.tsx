import React from 'react';
import { COLLEGE_PROFILE_BY_CODE } from '../collegeProfiles';
import { V2_ENTITY_EXPERIENCES } from '../entityExperiences';
import type { EntityWorkspaceProps } from '../registry/entityWorkspaceTypes';
import { EntityWorkspaceBody } from '../shared/EntityWorkspaceBody';

export const FacultyTechnologyEngineeringWorkspace: React.FC<EntityWorkspaceProps> = (props) => {
  const collegeProfile = COLLEGE_PROFILE_BY_CODE.FAC_TECH_ENG;
  return (
    <EntityWorkspaceBody
      {...props}
      profile={V2_ENTITY_EXPERIENCES.COLLEGES}
      collegeProfile={collegeProfile}
      highlights={[
        {
          labelAr: 'المشاغل والمختبرات الهندسية',
          labelEn: 'Engineering Labs & Workshops',
          valueAr: 'الهندسة المدنية والكهربائية والمعمارية والسلامة',
          valueEn: 'Civil, Electrical, Architecture & Safety'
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
