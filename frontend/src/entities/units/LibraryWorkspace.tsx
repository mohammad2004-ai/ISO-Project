import React from 'react';
import { V2_ENTITY_EXPERIENCES } from '../entityExperiences';
import type { EntityWorkspaceProps } from '../registry/entityWorkspaceTypes';
import { EntityWorkspaceBody } from '../shared/EntityWorkspaceBody';

export const LibraryWorkspace: React.FC<EntityWorkspaceProps> = (props) => {
  return (
    <EntityWorkspaceBody
      {...props}
      profile={V2_ENTITY_EXPERIENCES.LIBRARY}
      highlights={[
        {
          labelAr: 'المعيار المرجعي للوحدة',
          labelEn: 'Unit Reference Profile',
          valueAr: 'الفهرسة والمصادر الإلكترونية (13 مجالاً / 31 سؤالاً)',
          valueEn: 'Cataloging & E-Resources (13D / 31Q)'
        },
        {
          labelAr: 'مرجع الدليل المعتمد',
          labelEn: 'Approved Book Page',
          valueAr: 'صفحة 4 — المكتبة المركزية',
          valueEn: 'Page 4 — Central Library'
        }
      ]}
    />
  );
};
