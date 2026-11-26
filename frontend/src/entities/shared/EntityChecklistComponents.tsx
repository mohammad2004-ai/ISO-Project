import React, { useMemo, useState } from 'react';
import { AlertCircle, BookOpen, Search } from 'lucide-react';
import type { InstitutionalChecklistCatalogDto, OrganizationalUnit } from '../../types/api';

interface EntityChecklistComponentsProps {
  unit: OrganizationalUnit;
  catalog: InstitutionalChecklistCatalogDto | null;
  loading: boolean;
  error: string | null;
  isRtl: boolean;
}

export const EntityChecklistComponents: React.FC<EntityChecklistComponentsProps> = ({
  unit,
  catalog,
  loading,
  error,
  isRtl
}) => {
  const [searchTerm, setSearchTerm] = useState<string>('');
  const [scopeFilter, setScopeFilter] = useState<'all' | 'Shared' | 'UnitSpecific'>('all');

  const filteredDomains = useMemo(() => {
    if (!catalog) return [];
    const q = searchTerm.trim().toLowerCase();
    return catalog.domains
      .filter((d) => scopeFilter === 'all' || d.domainScope === scopeFilter)
      .map((d) => {
        if (!q) return d;
        const domainMatches =
          d.domainCode.toLowerCase().includes(q) ||
          d.titleAr.toLowerCase().includes(q) ||
          (d.titleEn || '').toLowerCase().includes(q);
        if (domainMatches) return d;
        const matchingQuestions = d.questions.filter(
          (qu) =>
            qu.questionCode.toLowerCase().includes(q) ||
            qu.questionTextAr.toLowerCase().includes(q) ||
            (qu.questionTextEn || '').toLowerCase().includes(q)
        );
        return matchingQuestions.length > 0 ? { ...d, questions: matchingQuestions } : null;
      })
      .filter((d): d is NonNullable<typeof d> => d !== null);
  }, [catalog, searchTerm, scopeFilter]);

  if (loading) {
    return (
      <div className="bg-white rounded-xl border border-slate-200 p-8 text-center text-xs text-slate-500">
        {isRtl ? 'جاري تحميل قائمة التحقق المعتمدة للجهة...' : 'Loading entity-scoped checklist catalogue...'}
      </div>
    );
  }

  if (error || !catalog) {
    return (
      <div className="bg-white rounded-xl border border-rose-200 p-6 text-xs text-rose-800 flex items-center gap-2">
        <AlertCircle className="w-4 h-4 shrink-0" />
        <span>
          {error ||
            (isRtl
              ? `تعذر تحميل دليل المتطلبات المعتمد للوحدة ${unit.code}.`
              : `No approved checklist guide available for ${unit.code}.`)}
        </span>
      </div>
    );
  }

  return (
    <div data-testid="hc-requirements-guide" className="bg-white rounded-xl border border-slate-200 p-4 sm:p-5 space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h3 className="text-sm font-bold text-slate-900 flex items-center gap-2">
            <BookOpen className="w-4 h-4 text-zu-primary" />
            <span>{isRtl ? catalog.titleAr : catalog.titleEn || catalog.titleAr}</span>
          </h3>
          <p className="text-xs text-slate-500 mt-0.5">
            {isRtl
              ? `الجهة: ${unit.nameAr} (${unit.code}) · المجالات: `
              : `Entity: ${unit.nameEn || unit.nameAr} (${unit.code}) · Domains: `}
            <strong data-testid="hc-guide-total-domains">{catalog.domains.length}</strong>
            {isRtl ? ` · الإصدار: ${catalog.version}` : ` · Version: ${catalog.version}`}
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2 text-xs">
          <div className="relative">
            <Search className="w-3.5 h-3.5 text-slate-400 absolute top-2.5 start-2.5" />
            <input
              type="text"
              value={searchTerm}
              onChange={(e) => setSearchTerm(e.target.value)}
              placeholder={isRtl ? 'بحث في الأسئلة والمجالات...' : 'Search domains & questions...'}
              className="ps-8 pe-3 py-1.5 rounded-lg border border-slate-200 text-xs focus:outline-zu-primary"
            />
          </div>
          <select
            value={scopeFilter}
            onChange={(e) => setScopeFilter(e.target.value as 'all' | 'Shared' | 'UnitSpecific')}
            className="px-2.5 py-1.5 rounded-lg border border-slate-200 bg-white text-xs font-semibold"
          >
            <option value="all">{isRtl ? 'كل المجالات' : 'All Domains'}</option>
            <option value="Shared">{isRtl ? 'المجالات المشتركة' : 'Shared Domains'}</option>
            <option value="UnitSpecific">{isRtl ? 'مجالات الجهة الخاصة' : 'Unit-Specific Domains'}</option>
          </select>
        </div>
      </div>

      <div className="space-y-3">
        {filteredDomains.map((domain) => (
          <div key={domain.id} className="rounded-xl border border-slate-200 overflow-hidden">
            <div className="px-4 py-2.5 bg-slate-50 border-b border-slate-200 flex flex-wrap items-center justify-between gap-2 text-xs">
              <div className="font-bold text-slate-900">
                <span className="font-mono text-zu-primary me-2">{domain.domainCode}</span>
                <span>{isRtl ? domain.titleAr : domain.titleEn || domain.titleAr}</span>
              </div>
              <div className="flex items-center gap-2">
                <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-white border border-slate-200 text-slate-700">
                  {domain.domainScope === 'Shared'
                    ? isRtl
                      ? 'مشترك'
                      : 'Shared'
                    : isRtl
                      ? 'خاص بالجهة'
                      : 'Unit-Specific'}
                </span>
                <span className="text-[11px] text-slate-500">
                  {domain.questions.length} {isRtl ? 'أسئلة' : 'Q'} · {domain.requiredEvidenceItems.length}{' '}
                  {isRtl ? 'أدلة' : 'E'}
                </span>
              </div>
            </div>

            <div className="divide-y divide-slate-100">
              {domain.questions.map((q) => (
                <div key={q.id} className="p-3.5 text-xs space-y-1.5">
                  <div className="flex items-start justify-between gap-2">
                    <div className="font-semibold text-slate-900">
                      <span className="font-mono text-[11px] text-indigo-700 me-2">{q.questionCode}</span>
                      <span>{isRtl ? q.questionTextAr : q.questionTextEn || q.questionTextAr}</span>
                    </div>
                    {!isRtl && !q.questionTextEn && (
                      <span className="shrink-0 px-2 py-0.5 rounded bg-amber-50 border border-amber-200 text-[10px] text-amber-800">
                        AR Source Only
                      </span>
                    )}
                  </div>
                  {q.requiredEvidenceCodes.length > 0 && (
                    <div className="flex flex-wrap gap-1.5 pt-0.5">
                      {q.requiredEvidenceCodes.map((evCode) => {
                        const ev = domain.requiredEvidenceItems.find((e) => e.evidenceCode === evCode);
                        return (
                          <span
                            key={evCode}
                            className="px-2 py-0.5 rounded bg-slate-100 text-slate-700 text-[11px]"
                          >
                            <strong className="font-mono me-1">{evCode}</strong>
                            {ev ? (isRtl ? ev.evidenceNameAr : ev.evidenceNameEn || ev.evidenceNameAr) : ''}
                          </span>
                        );
                      })}
                    </div>
                  )}
                </div>
              ))}
            </div>
          </div>
        ))}
      </div>
    </div>
  );
};
