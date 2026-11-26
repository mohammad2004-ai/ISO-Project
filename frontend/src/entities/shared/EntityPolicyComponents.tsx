import React from 'react';
import { FileText, Lock } from 'lucide-react';
import type { OrganizationalUnit, PolicyDto } from '../../types/api';

interface EntityPolicyComponentsProps {
  unit: OrganizationalUnit;
  unitPolicies: PolicyDto[];
  policiesUnavailableForRole: boolean;
  isRtl: boolean;
}

export const EntityPolicyComponents: React.FC<EntityPolicyComponentsProps> = ({
  unit,
  unitPolicies,
  policiesUnavailableForRole,
  isRtl
}) => {
  if (policiesUnavailableForRole) {
    return (
      <div className="bg-white rounded-xl border border-slate-200 p-6 text-xs text-slate-700 flex items-start gap-2.5">
        <Lock className="w-4 h-4 text-slate-500 shrink-0 mt-0.5" />
        <div>
          {isRtl
            ? `سجل السياسات المؤسسي للوحدة (${unit.code}) متاح لإدارة الجودة والجهات الرقابية المخولة. يتركز دور ممثل الجهة على تنفيذ التسليمات والأدلة المطلوبة.`
            : `The unit policy registry (${unit.code}) is governed by Quality Management. Representative accounts operate strictly within their submission and guide scope.`}
        </div>
      </div>
    );
  }

  return (
    <div data-testid="v2-policies-panel" className="bg-white rounded-xl border border-slate-200 p-4 sm:p-5 space-y-3">
      <div className="flex items-center justify-between gap-2">
        <h3 className="text-sm font-bold text-slate-900 flex items-center gap-2">
          <FileText className="w-4 h-4 text-zu-primary" />
          <span>{isRtl ? `السياسات والإجراءات — ${unit.nameAr}` : `Policies & Procedures — ${unit.nameEn || unit.nameAr}`}</span>
        </h3>
        <span className="text-xs font-mono text-slate-500">{unitPolicies.length}</span>
      </div>

      {unitPolicies.length === 0 ? (
        <div className="p-6 rounded-xl bg-slate-50 border border-dashed border-slate-300 text-center text-xs text-slate-500">
          {isRtl ? 'لا توجد سياسات مسجلة لهذه الجهة حالياً.' : 'No policies are currently registered for this entity.'}
        </div>
      ) : (
        <div className="divide-y divide-slate-100">
          {unitPolicies.map((p) => (
            <div key={p.id} className="py-3 flex flex-wrap items-center justify-between gap-2 text-xs">
              <div>
                <div className="font-bold text-slate-900">
                  <span className="font-mono text-zu-primary me-2">{p.policyCode}</span>
                  <span>{isRtl ? p.titleAr : p.titleEn || p.titleAr}</span>
                </div>
                <div className="text-slate-500 mt-0.5">
                  {p.category} · v{p.version} · {p.unitCode}
                </div>
              </div>
              <span className="px-2.5 py-0.5 rounded-full bg-slate-100 border border-slate-200 font-semibold text-slate-700">
                {p.status}
              </span>
            </div>
          ))}
        </div>
      )}
    </div>
  );
};
