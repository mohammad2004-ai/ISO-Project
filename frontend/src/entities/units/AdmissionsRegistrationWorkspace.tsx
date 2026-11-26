import React from 'react';
import { V2_ENTITY_EXPERIENCES } from '../entityExperiences';
import type { EntityWorkspaceProps } from '../registry/entityWorkspaceTypes';
import { EntityWorkspaceBody } from '../shared/EntityWorkspaceBody';

export const AdmissionsRegistrationWorkspace: React.FC<EntityWorkspaceProps> = (props) => {
  return (
    <EntityWorkspaceBody
      {...props}
      profile={V2_ENTITY_EXPERIENCES.ADMISSIONS_REGISTRATION}
      highlights={[
        {
          labelAr: 'المعيار المرجعي للوحدة',
          labelEn: 'Unit Reference Profile',
          valueAr: 'سياسات القبول والسجل الأكاديمي (13 مجالاً / 30 سؤالاً)',
          valueEn: 'Admissions & Academic Records (13D / 30Q)'
        },
        {
          labelAr: 'مرجع الدليل المعتمد',
          labelEn: 'Approved Book Page',
          valueAr: 'صفحة 5 — عمادة القبول والتسجيل',
          valueEn: 'Page 5 — Admissions & Registration'
        }
      ]}
    />
  );
};
