import React from 'react';
import { FileText } from 'lucide-react';
import type { OrganizationalUnit, PolicyDto } from '../../types/api';
import type { DomainLoadState } from '../registry/entityWorkspaceTypes';
import { DomainStatusBanner } from './DomainStatusBanner';

interface EntityPolicyComponentsProps {
  unit: OrganizationalUnit;
  unitPolicies: PolicyDto[];
  policiesState: DomainLoadState<PolicyDto[]>;
  policiesUnavailableForRole: boolean;
  isRtl: boolean;
  onRetry?: () => void;
}

export const EntityPolicyComponents: React.FC<EntityPolicyComponentsProps> = ({
  unit,
  unitPolicies,
  policiesState,
  policiesUnavailableForRole,
  isRtl,
  onRetry
}) => {
  if (policiesUnavailableForRole || policiesState.status === 'unsupported') {
    return (
      <DomainStatusBanner
        status="unsupported"
        isRtl={isRtl}
        unsupportedTextAr={`سجل السياسات المؤسسي للوحدة (${unit.code}) متاح لإدارة الجودة والجهات الرقابية المخولة. يتركز دور ممثل الجهة على تنفيذ التسليمات والأدلة المطلوبة.`}
        unsupportedTextEn={`The unit policy registry (${unit.code}) is governed by Quality Management. Representative accounts operate strictly within their submission and guide scope.`}
      />
    );
  }

  return (
    <div data-testid="v2-policies-panel" className="bg-white rounded-xl border border-slate-200 p-4 sm:p-5 space-y-3">
      <div className="flex items-center justify-between gap-2">
        <h3 className="text-sm font-bold text-slate-900 flex items-center gap-2">
          <FileText className="w-4 h-4 text-zu-primary" />
          <span>{isRtl ? `السياسات والإجراءات — ${unit.nameAr}` : `Policies & Procedures — ${unit.nameEn || unit.nameAr}`}</span>
        </h3>
        <span className="text-xs font-mono text-slate-500">
          {policiesState.status === 'success' ? unitPolicies.length : '—'}
        </span>
      </div>

      {policiesState.status !== 'success' ? (
        <DomainStatusBanner status={policiesState.status} isRtl={isRtl} onRetry={onRetry} />
      ) : unitPolicies.length === 0 ? (
        <DomainStatusBanner status="success" isRtl={isRtl} />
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
