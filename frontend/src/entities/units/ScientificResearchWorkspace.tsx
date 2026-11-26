import React from 'react';
import { V2_ENTITY_EXPERIENCES } from '../entityExperiences';
import type { EntityWorkspaceProps } from '../registry/entityWorkspaceTypes';
import { EntityWorkspaceBody } from '../shared/EntityWorkspaceBody';

export const ScientificResearchWorkspace: React.FC<EntityWorkspaceProps> = (props) => {
  return (
    <EntityWorkspaceBody
      {...props}
      profile={V2_ENTITY_EXPERIENCES.SCIENTIFIC_RESEARCH}
      highlights={[
        {
          labelAr: 'المعيار المرجعي للوحدة',
          labelEn: 'Unit Reference Profile',
          valueAr: 'أخلاقيات البحث والمنح والنشر (13 مجالاً / 31 سؤالاً)',
          valueEn: 'Research Ethics, Grants & Publishing (13D / 31Q)'
        },
        {
          labelAr: 'مرجع الدليل المعتمد',
          labelEn: 'Approved Book Page',
          valueAr: 'صفحة 6 — عمادة البحث العلمي',
          valueEn: 'Page 6 — Scientific Research'
        }
      ]}
    />
  );
};
