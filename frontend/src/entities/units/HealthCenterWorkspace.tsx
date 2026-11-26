import React from 'react';
import { V2_ENTITY_EXPERIENCES } from '../entityExperiences';
import type { EntityWorkspaceProps } from '../registry/entityWorkspaceTypes';
import { EntityWorkspaceBody } from '../shared/EntityWorkspaceBody';

export const HealthCenterWorkspace: React.FC<EntityWorkspaceProps> = (props) => {
  return (
    <EntityWorkspaceBody
      {...props}
      profile={V2_ENTITY_EXPERIENCES.HEALTH_CENTER}
      highlights={[
        {
          labelAr: 'المعيار المرجعي للوحدة',
          labelEn: 'Unit Reference Profile',
          valueAr: 'العيادات ومكافحة العدوى (13 مجالاً / 31 سؤالاً)',
          valueEn: 'Clinical Safety & Infection Control (13D / 31Q)'
        },
        {
          labelAr: 'مرجع الدليل المعتمد',
          labelEn: 'Approved Book Page',
          valueAr: 'صفحة 5 — المركز الصحي الجامعي',
          valueEn: 'Page 5 — University Health Center'
        }
      ]}
    />
  );
};
