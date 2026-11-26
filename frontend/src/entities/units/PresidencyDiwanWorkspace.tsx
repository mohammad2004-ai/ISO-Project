import React from 'react';
import { V2_ENTITY_EXPERIENCES } from '../entityExperiences';
import type { EntityWorkspaceProps } from '../registry/entityWorkspaceTypes';
import { EntityWorkspaceBody } from '../shared/EntityWorkspaceBody';

export const PresidencyDiwanWorkspace: React.FC<EntityWorkspaceProps> = (props) => {
  return (
    <EntityWorkspaceBody
      {...props}
      profile={V2_ENTITY_EXPERIENCES.PRESIDENCY_DIWAN}
      highlights={[
        {
          labelAr: 'المعيار المرجعي للوحدة',
          labelEn: 'Unit Reference Profile',
          valueAr: 'المراسلات التنفيذية وقرارات المجالس (13 مجالاً / 31 سؤالاً)',
          valueEn: 'Executive Correspondence & Councils (13D / 31Q)'
        },
        {
          labelAr: 'مرجع الدليل المعتمد',
          labelEn: 'Approved Book Page',
          valueAr: 'صفحة 6 — ديوان رئاسة الجامعة',
          valueEn: 'Page 6 — Presidency Diwan'
        }
      ]}
    />
  );
};
