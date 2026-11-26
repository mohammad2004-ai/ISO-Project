import React from 'react';
import { AlertTriangle } from 'lucide-react';

interface UnmappedEntityWorkspaceProps {
  unitCode: string;
  reason: 'UNKNOWN_UNIT_CODE' | 'STRUCTURAL_ONLY_UNIT' | 'MISSING_UNIT_RECORD';
  isRtl: boolean;
}

export const UnmappedEntityWorkspace: React.FC<UnmappedEntityWorkspaceProps> = ({
  unitCode,
  reason,
  isRtl
}) => {
  return (
    <div
      data-testid="unmapped-entity-workspace"
      className="bg-white rounded-xl border border-amber-300 p-6 space-y-2 text-xs text-amber-950"
    >
      <div className="flex items-center gap-2 font-bold text-sm">
        <AlertTriangle className="w-4 h-4 text-amber-700 shrink-0" />
        <span>
          {isRtl
            ? `بيئة العمل غير مهيأة أو غير مدعومة (${unitCode})`
            : `Entity Workspace Not Configured or Unsupported (${unitCode})`}
        </span>
      </div>
      <p className="text-amber-900 leading-relaxed">
        {reason === 'STRUCTURAL_ONLY_UNIT'
          ? isRtl
            ? 'هذه الوحدة هيكلية إدارية فقط ولا تمتلك بيئة تدقيق تشغيلية مستقلة.'
            : 'This organizational unit is structural only and does not operate as an entity workspace.'
          : isRtl
            ? 'لم يتم العثور على تعريف بيئة عمل صريح لهذه الجهة. لا يقوم النظام بتحويل الجهات غير المعرفة تلقائياً إلى المركز الصحي.'
            : 'No explicit workspace definition is registered for this entity. Unknown entities are never silently routed to the Health Center workspace.'}
      </p>
    </div>
  );
};
