import React from 'react';
import { V2_ENTITY_EXPERIENCES } from '../entityExperiences';
import type { EntityWorkspaceProps } from '../registry/entityWorkspaceTypes';
import { EntityWorkspaceBody } from '../shared/EntityWorkspaceBody';

export const ComputerCenterWorkspace: React.FC<EntityWorkspaceProps> = (props) => {
  return (
    <EntityWorkspaceBody
      {...props}
      profile={V2_ENTITY_EXPERIENCES.COMPUTER_CENTER}
      highlights={[
        {
          labelAr: 'المعيار المرجعي للوحدة',
          labelEn: 'Unit Reference Profile',
          valueAr: 'البنية الرقمية وأمن المعلومات (12 مجالاً / 30 سؤالاً)',
          valueEn: 'IT Infrastructure & InfoSec (12D / 30Q)'
        },
        {
          labelAr: 'مرجع الدليل المعتمد',
          labelEn: 'Approved Book Page',
          valueAr: 'صفحة 4 — مركز الحاسوب',
          valueEn: 'Page 4 — Computer Center'
        }
      ]}
    />
  );
};
