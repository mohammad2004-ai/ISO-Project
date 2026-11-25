import React, { useCallback, useEffect, useMemo, useState } from 'react';
import {
  AlertCircle,
  ArrowUpRight,
  BookOpen,
  Building2,
  ChevronDown,
  ChevronUp,
  ClipboardList,
  FileText,
  FolderOpen,
  Info,
  Layers,
  RefreshCw,
  Search,
  X,
} from 'lucide-react';
import type {
  InstitutionalChecklistCatalogDto,
  InstitutionalDomainCatalogDto,
  InstitutionalQuestionCatalogDto,
  InstitutionalRequiredEvidenceCatalogDto,
} from '../../types/api';
import { fetchEntityRequirementsGuide, fetchHealthCenterRequirementsGuide } from '../../services/api';

interface HealthCenterRequirementsGuideProps {
  isRtl: boolean;
  onNavigateToSubmissions?: () => void;
  unitCode?: string;
  unitNameAr?: string | null;
  unitNameEn?: string | null;
}

type ScopeFilter = 'all' | 'Shared' | 'UnitSpecific';

interface FilteredDomainView {
  domain: InstitutionalDomainCatalogDto;
  questions: InstitutionalQuestionCatalogDto[];
  evidenceByCode: Map<string, InstitutionalRequiredEvidenceCatalogDto>;
  unlinkedEvidence: InstitutionalRequiredEvidenceCatalogDto[];
}

function matchesQuery(query: string, ...values: Array<string | null | undefined>): boolean {
  if (!query) return true;
  return values.some((val) => (val ?? '').toLowerCase().includes(query));
}

export const HealthCenterRequirementsGuide: React.FC<HealthCenterRequirementsGuideProps> = ({
  isRtl,
  onNavigateToSubmissions,
  unitCode,
  unitNameAr,
  unitNameEn,
}) => {
  const [catalog, setCatalog] = useState<InstitutionalChecklistCatalogDto | null>(null);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);
  const [searchQuery, setSearchQuery] = useState<string>('');
  const [scopeFilter, setScopeFilter] = useState<ScopeFilter>('all');
  const [expandedDomainIds, setExpandedDomainIds] = useState<Set<string>>(new Set());

  const loadGuide = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const data = unitCode && unitCode !== 'HEALTH_CENTER'
        ? await fetchEntityRequirementsGuide(unitCode)
        : await fetchHealthCenterRequirementsGuide();
      setCatalog(data);
      setExpandedDomainIds((prev) => {
        if (prev.size > 0) return prev;
        return data.domains.length > 0 ? new Set([data.domains[0].id]) : new Set();
      });
    } catch (err: unknown) {
      const displayUnit = isRtl
        ? (unitNameAr || unitCode || 'المركز الصحي')
        : (unitNameEn || unitCode || 'Health Center');
      const msg =
        err instanceof Error && err.message
          ? err.message
          : isRtl
            ? `تعذر تحميل دليل المتطلبات والأدلة للوحدة (${displayUnit}).`
            : `Failed to load Requirements & Evidence Guide for ${displayUnit}.`;
      setError(msg);
    } finally {
      setLoading(false);
    }
  }, [isRtl, unitCode, unitNameAr, unitNameEn]);

  useEffect(() => {
    loadGuide();
  }, [loadGuide]);

  const normalizedQuery = searchQuery.trim().toLowerCase();

  const summary = useMemo(() => {
    const domains = catalog?.domains ?? [];
    return {
      totalDomains: domains.length,
      sharedDomains: domains.filter((d) => d.domainScope === 'Shared').length,
      unitSpecificDomains: domains.filter((d) => d.domainScope === 'UnitSpecific').length,
      totalQuestions: domains.reduce((acc, d) => acc + d.questions.length, 0),
      totalEvidence: domains.reduce((acc, d) => acc + d.requiredEvidenceItems.length, 0),
    };
  }, [catalog]);

  const filteredDomains = useMemo<FilteredDomainView[]>(() => {
    const domains = catalog?.domains ?? [];
    const results: FilteredDomainView[] = [];

    for (const domain of domains) {
      if (scopeFilter !== 'all' && domain.domainScope !== scopeFilter) {
        continue;
      }

      const evidenceByCode = new Map<string, InstitutionalRequiredEvidenceCatalogDto>();
      for (const item of domain.requiredEvidenceItems) {
        evidenceByCode.set(item.evidenceCode, item);
      }

      const linkedCodes = new Set<string>();
      for (const q of domain.questions) {
        for (const code of q.requiredEvidenceCodes) {
          linkedCodes.add(code);
        }
      }

      const allUnlinkedEvidence = domain.requiredEvidenceItems.filter(
        (ev) => !linkedCodes.has(ev.evidenceCode)
      );

      if (!normalizedQuery) {
        results.push({
          domain,
          questions: domain.questions,
          evidenceByCode,
          unlinkedEvidence: allUnlinkedEvidence,
        });
        continue;
      }

      const domainDirectlyMatches = matchesQuery(
        normalizedQuery,
        domain.domainCode,
        domain.titleAr,
        domain.titleEn,
        domain.officialSourceSection
      );

      if (domainDirectlyMatches) {
        results.push({
          domain,
          questions: domain.questions,
          evidenceByCode,
          unlinkedEvidence: allUnlinkedEvidence,
        });
        continue;
      }

      const matchingQuestions = domain.questions.filter((q) => {
        if (
          matchesQuery(
            normalizedQuery,
            q.questionCode,
            q.questionTextAr,
            q.questionTextEn,
            q.isoClauseHint
          )
        ) {
          return true;
        }
        return q.requiredEvidenceCodes.some((code) => {
          const ev = evidenceByCode.get(code);
          return matchesQuery(
            normalizedQuery,
            code,
            ev?.evidenceNameAr,
            ev?.evidenceNameEn,
            ev?.isoClauseHint
          );
        });
      });

      const matchingUnlinkedEvidence = allUnlinkedEvidence.filter((ev) =>
        matchesQuery(
          normalizedQuery,
          ev.evidenceCode,
          ev.evidenceNameAr,
          ev.evidenceNameEn,
          ev.isoClauseHint
        )
      );

      if (matchingQuestions.length > 0 || matchingUnlinkedEvidence.length > 0) {
        results.push({
          domain,
          questions: matchingQuestions,
          evidenceByCode,
          unlinkedEvidence: matchingUnlinkedEvidence,
        });
      }
    }

    return results;
  }, [catalog, scopeFilter, normalizedQuery]);

  const toggleDomain = (domainId: string) => {
    setExpandedDomainIds((prev) => {
      const next = new Set(prev);
      if (next.has(domainId)) {
        next.delete(domainId);
      } else {
        next.add(domainId);
      }
      return next;
    });
  };

  const expandAll = () => {
    setExpandedDomainIds(new Set(filteredDomains.map((item) => item.domain.id)));
  };

  const collapseAll = () => {
    setExpandedDomainIds(new Set());
  };

  const isDomainExpanded = (domainId: string) => {
    if (normalizedQuery.length > 0) {
      return true;
    }
    return expandedDomainIds.has(domainId);
  };

  return (
    <div className="space-y-6" data-testid="hc-requirements-guide">
      {/* Header & Reference Notice */}
      <div className="rounded-xl border border-sky-200 bg-gradient-to-l from-sky-50 via-white to-white p-5 flex flex-wrap items-start justify-between gap-4">
        <div className="flex items-start gap-3">
          <div className="w-10 h-10 rounded-xl bg-sky-700 text-white flex items-center justify-center shrink-0">
            <BookOpen className="w-5 h-5" />
          </div>
          <div className="space-y-1">
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="text-base font-bold text-zu-text">
                {isRtl ? 'دليل المتطلبات والأدلة' : 'Requirements & Evidence Guide'}
              </h2>
              <span className="px-2 py-0.5 rounded-md bg-sky-100 text-sky-900 text-[11px] font-bold">
                {unitCode || 'HEALTH_CENTER'}
              </span>
              <span className="px-2 py-0.5 rounded-md bg-slate-100 text-slate-700 text-[11px] font-semibold">
                {isRtl ? 'مرجع إرشادي للقراءة فقط' : 'Read-Only Reference'}
              </span>
            </div>
            <p className="text-xs text-zu-text-muted leading-relaxed max-w-3xl">
              {isRtl
                ? 'مرجع هيكلي يوضح المجالات المؤسسية المنطبقة على المركز الصحي، والأسئلة والمتطلبات المرتبطة بكل مجال، والأدلة الوثائقية المطلوبة لإثبات الامتثال.'
                : 'Structured reference guide showing the institutional domains applicable to the Health Center, the questions within each domain, and the required documentary evidence items.'}
            </p>
            {catalog && (
              <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-[11px] text-zu-text-muted pt-1">
                <span className="font-mono bg-slate-100 px-1.5 py-0.5 rounded text-slate-700">
                  {catalog.checklistCode} · v{catalog.version}
                </span>
                {catalog.sourceFormCode && (
                  <span>
                    {isRtl ? 'النموذج المرجعي:' : 'Source Form:'}{' '}
                    <strong className="text-zu-text font-mono">{catalog.sourceFormCode}</strong>
                  </span>
                )}
                <span>{isRtl ? catalog.titleAr : catalog.titleEn}</span>
              </div>
            )}
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          {onNavigateToSubmissions && (
            <button
              type="button"
              data-testid="hc-guide-go-to-submissions"
              onClick={onNavigateToSubmissions}
              className="inline-flex items-center gap-1.5 px-3 py-2 rounded-lg bg-sky-700 hover:bg-sky-800 text-white text-xs font-semibold transition-colors"
            >
              <FolderOpen className="w-3.5 h-3.5" />
              <span>
                {isRtl ? 'الانتقال إلى طلبات التسليم لرفع الملفات' : 'Go to Submissions to Upload Files'}
              </span>
              <ArrowUpRight className="w-3.5 h-3.5" />
            </button>
          )}
          <button
            type="button"
            onClick={loadGuide}
            disabled={loading}
            className="inline-flex items-center gap-1.5 px-3 py-2 rounded-lg border border-zu-border bg-white hover:bg-slate-50 text-xs font-semibold text-zu-text disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            <span>{isRtl ? 'تحديث' : 'Refresh'}</span>
          </button>
        </div>
      </div>

      {/* Reference-Only Guidance Banner */}
      <div className="rounded-xl border border-blue-100 bg-blue-50/60 px-4 py-3 flex items-start gap-2.5 text-xs text-blue-900">
        <Info className="w-4 h-4 text-blue-700 shrink-0 mt-0.5" />
        <p className="leading-relaxed">
          {isRtl
            ? 'هذه الصفحة مخصصة للتصفح وفهم المتطلبات والأدلة المطلوبة فقط. لرفع الملفات أو إرسال التقارير الرسمية، استخدم بوابة «طلبات التسليم» ضمن الطلب المسند إليك من مدير الجودة.'
            : 'This page is a read-only reference for understanding applicable requirements and evidence. To upload files or submit official packages, use the Submissions portal under a request assigned by the Quality Manager.'}
        </p>
      </div>

      {/* Dynamic Summary Metrics */}
      {!loading && !error && catalog && catalog.domains.length > 0 && (
        <div className="grid grid-cols-2 lg:grid-cols-4 gap-3 text-xs">
          <div className="p-4 rounded-xl border border-zu-border bg-white">
            <div className="flex items-center justify-between text-zu-text-muted mb-1">
              <span>{isRtl ? 'المجالات المنطبقة' : 'Applicable Domains'}</span>
              <Layers className="w-4 h-4 text-sky-700" />
            </div>
            <div className="text-2xl font-bold text-zu-text" data-testid="hc-guide-total-domains">
              {summary.totalDomains}
            </div>
            <div className="text-[11px] text-zu-text-muted mt-0.5">
              {isRtl
                ? `${summary.sharedDomains} مشترك · ${summary.unitSpecificDomains} خاص بالمركز الصحي`
                : `${summary.sharedDomains} Shared · ${summary.unitSpecificDomains} Health Center`}
            </div>
          </div>

          <div className="p-4 rounded-xl border border-zu-border bg-white">
            <div className="flex items-center justify-between text-zu-text-muted mb-1">
              <span>{isRtl ? 'الأسئلة والمتطلبات' : 'Applicable Questions'}</span>
              <ClipboardList className="w-4 h-4 text-indigo-700" />
            </div>
            <div className="text-2xl font-bold text-zu-text" data-testid="hc-guide-total-questions">
              {summary.totalQuestions}
            </div>
          </div>

          <div className="p-4 rounded-xl border border-zu-border bg-white">
            <div className="flex items-center justify-between text-zu-text-muted mb-1">
              <span>{isRtl ? 'الأدلة المطلوبة' : 'Required Evidence Items'}</span>
              <FileText className="w-4 h-4 text-emerald-700" />
            </div>
            <div className="text-2xl font-bold text-zu-text" data-testid="hc-guide-total-evidence">
              {summary.totalEvidence}
            </div>
          </div>

          <div className="p-4 rounded-xl border border-zu-border bg-white">
            <div className="flex items-center justify-between text-zu-text-muted mb-1">
              <span>{isRtl ? 'الوحدة المستهدفة' : 'Applicable Unit'}</span>
              <Building2 className="w-4 h-4 text-sky-700" />
            </div>
            <div className="text-sm font-bold text-sky-900 mt-1">
              {isRtl ? (unitNameAr || 'المركز الصحي') : (unitNameEn || 'Health Center')}
            </div>
            <div className="text-[11px] font-mono text-zu-text-muted">{unitCode || 'HEALTH_CENTER'}</div>
          </div>
        </div>
      )}

      {/* Search, Scope Filter & Expand/Collapse Controls */}
      {!loading && !error && catalog && catalog.domains.length > 0 && (
        <div className="bg-white rounded-xl border border-zu-border p-4 flex flex-col lg:flex-row lg:items-center gap-3 justify-between">
          <div className="relative flex-1 min-w-0">
            <Search className="w-4 h-4 text-slate-400 absolute top-1/2 -translate-y-1/2 start-3 pointer-events-none" />
            <input
              type="text"
              data-testid="hc-guide-search-input"
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
              placeholder={
                isRtl
                  ? 'ابحث باسم أو رمز المجال، نص السؤال، أو اسم/رمز الدليل المطلوب...'
                  : 'Search by domain name/code, question text/code, or evidence name/code...'
              }
              className="w-full ps-9 pe-8 py-2 rounded-lg border border-zu-border text-xs text-zu-text placeholder:text-slate-400 focus:outline-none focus:ring-2 focus:ring-sky-500/30 focus:border-sky-600"
            />
            {searchQuery && (
              <button
                type="button"
                aria-label={isRtl ? 'مسح البحث' : 'Clear search'}
                onClick={() => setSearchQuery('')}
                className="absolute top-1/2 -translate-y-1/2 end-2.5 text-slate-400 hover:text-slate-600 p-0.5"
              >
                <X className="w-3.5 h-3.5" />
              </button>
            )}
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <div className="inline-flex rounded-lg border border-zu-border bg-slate-50 p-0.5 text-[11px]">
              {(['all', 'Shared', 'UnitSpecific'] as ScopeFilter[]).map((mode) => (
                <button
                  key={mode}
                  type="button"
                  data-testid={`hc-guide-scope-${mode}`}
                  onClick={() => setScopeFilter(mode)}
                  className={`px-2.5 py-1 rounded-md font-semibold transition-colors ${
                    scopeFilter === mode
                      ? 'bg-white text-sky-800 shadow-xs'
                      : 'text-zu-text-muted hover:text-zu-text'
                  }`}
                >
                  {mode === 'all'
                    ? isRtl
                      ? 'الكل'
                      : 'All'
                    : mode === 'Shared'
                      ? isRtl
                        ? 'مشترك'
                        : 'Shared'
                      : isRtl
                        ? 'خاص بالمركز الصحي'
                        : 'Health Center Only'}
                </button>
              ))}
            </div>

            <div className="flex items-center gap-1.5">
              <button
                type="button"
                data-testid="hc-guide-expand-all"
                onClick={expandAll}
                className="px-2.5 py-1.5 rounded-lg border border-zu-border bg-white hover:bg-slate-50 text-[11px] font-semibold text-zu-text"
              >
                {isRtl ? 'توسيع الكل' : 'Expand All'}
              </button>
              <button
                type="button"
                data-testid="hc-guide-collapse-all"
                onClick={collapseAll}
                className="px-2.5 py-1.5 rounded-lg border border-zu-border bg-white hover:bg-slate-50 text-[11px] font-semibold text-zu-text"
              >
                {isRtl ? 'طيّ الكل' : 'Collapse All'}
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Loading State */}
      {loading && (
        <div
          data-testid="hc-guide-loading"
          className="bg-white rounded-xl border border-zu-border p-12 text-center space-y-2"
        >
          <RefreshCw className="w-6 h-6 text-sky-700 animate-spin mx-auto" />
          <p className="text-xs font-semibold text-zu-text">
            {isRtl ? 'جاري تحميل دليل المتطلبات والأدلة...' : 'Loading Requirements & Evidence Guide...'}
          </p>
        </div>
      )}

      {/* Error State */}
      {!loading && error && (
        <div
          data-testid="hc-guide-error"
          className="p-5 rounded-xl bg-red-50 border border-red-200 text-red-800 text-xs flex flex-wrap items-center justify-between gap-3"
        >
          <div className="flex items-center gap-2.5">
            <AlertCircle className="w-5 h-5 text-red-600 shrink-0" />
            <div>
              <div className="font-bold">
                {isRtl ? 'تعذر تحميل دليل المتطلبات والأدلة' : 'Unable to load Requirements & Evidence Guide'}
              </div>
              <div className="text-red-700 mt-0.5">{error}</div>
            </div>
          </div>
          <button
            type="button"
            data-testid="hc-guide-retry"
            onClick={loadGuide}
            className="px-3 py-1.5 rounded-lg bg-white border border-red-200 text-red-800 font-semibold hover:bg-red-100/50"
          >
            {isRtl ? 'إعادة المحاولة' : 'Retry'}
          </button>
        </div>
      )}

      {/* Empty Catalog State */}
      {!loading && !error && (!catalog || catalog.domains.length === 0) && (
        <div
          data-testid="hc-guide-empty"
          className="bg-white rounded-xl border border-zu-border p-12 text-center space-y-2"
        >
          <BookOpen className="w-8 h-8 text-slate-300 mx-auto" />
          <div className="text-sm font-bold text-zu-text">
            {isRtl
              ? 'لا توجد متطلبات أو مجالات منطبقة متاحة حالياً للمركز الصحي'
              : 'No applicable requirements are currently available for the Health Center'}
          </div>
          <p className="text-xs text-zu-text-muted">
            {isRtl
              ? 'سيظهر دليل المجالات والأسئلة والأدلة هنا فور توفر القائمة المؤسسية المعتمدة.'
              : 'Applicable institutional domains, questions, and evidence items will appear here once configured.'}
          </p>
        </div>
      )}

      {/* Empty Search Results State */}
      {!loading && !error && catalog && catalog.domains.length > 0 && filteredDomains.length === 0 && (
        <div
          data-testid="hc-guide-no-matches"
          className="bg-white rounded-xl border border-zu-border p-10 text-center space-y-3"
        >
          <Search className="w-7 h-7 text-slate-300 mx-auto" />
          <div className="text-xs font-bold text-zu-text">
            {isRtl
              ? 'لا توجد نتائج مطابقة لعبارة البحث أو التصفية الحالية'
              : 'No domains, questions, or evidence items match your search'}
          </div>
          <button
            type="button"
            onClick={() => {
              setSearchQuery('');
              setScopeFilter('all');
            }}
            className="px-3 py-1.5 rounded-lg border border-zu-border bg-white hover:bg-slate-50 text-xs font-semibold text-sky-800"
          >
            {isRtl ? 'إعادة ضبط البحث والتصفية' : 'Reset Search & Filters'}
          </button>
        </div>
      )}

      {/* Level 1: Institutional Domains Accordion */}
      {!loading && !error && filteredDomains.length > 0 && (
        <div className="space-y-4">
          {filteredDomains.map(({ domain, questions, evidenceByCode, unlinkedEvidence }) => {
            const expanded = isDomainExpanded(domain.id);
            const isUnitSpecific = domain.domainScope === 'UnitSpecific';

            return (
              <section
                key={domain.id}
                data-testid={`hc-guide-domain-card-${domain.domainCode}`}
                className="bg-white rounded-xl border border-zu-border overflow-hidden shadow-2xs"
              >
                {/* Level 1 Header */}
                <button
                  type="button"
                  data-testid={`hc-guide-domain-toggle-${domain.domainCode}`}
                  aria-expanded={expanded}
                  onClick={() => toggleDomain(domain.id)}
                  className="w-full p-4 sm:p-5 text-start flex items-start justify-between gap-4 hover:bg-slate-50/70 transition-colors"
                >
                  <div className="space-y-1.5 min-w-0">
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="px-2 py-0.5 rounded-md bg-sky-100 text-sky-900 font-mono text-xs font-bold">
                        {domain.domainCode}
                      </span>
                      <span
                        className={`px-2 py-0.5 rounded-md text-[11px] font-semibold ${
                          isUnitSpecific
                            ? 'bg-emerald-100 text-emerald-900'
                            : 'bg-slate-100 text-slate-700'
                        }`}
                      >
                        {isUnitSpecific
                          ? isRtl
                            ? 'خاص بالمركز الصحي'
                            : 'Health Center Specific'
                          : isRtl
                            ? 'مشترك لجميع الوحدات'
                            : 'Shared Across Units'}
                      </span>
                      <span className="text-[11px] text-zu-text-muted">
                        {questions.length} {isRtl ? 'سؤال' : 'questions'} ·{' '}
                        {domain.requiredEvidenceItems.length} {isRtl ? 'دليل مطلوب' : 'evidence items'}
                      </span>
                    </div>

                    <h3 className="text-sm sm:text-base font-bold text-zu-text">
                      {isRtl ? domain.titleAr : domain.titleEn}
                    </h3>
                    <div className="text-xs text-zu-text-muted">
                      {isRtl ? domain.titleEn : domain.titleAr}
                    </div>
                    {domain.officialSourceSection && (
                      <div className="text-[11px] text-slate-500">{domain.officialSourceSection}</div>
                    )}
                  </div>

                  <span className="p-1.5 rounded-lg bg-slate-100 text-slate-600 shrink-0 mt-0.5">
                    {expanded ? <ChevronUp className="w-4 h-4" /> : <ChevronDown className="w-4 h-4" />}
                  </span>
                </button>

                {/* Level 2: Questions & Level 3: Required Evidence */}
                {expanded && (
                  <div className="border-t border-zu-border bg-slate-50/40 p-4 sm:p-5 space-y-4">
                    {questions.length > 0 && (
                      <div className="space-y-3">
                        {questions.map((q) => {
                          const linkedEvidence = q.requiredEvidenceCodes
                            .map((code) => evidenceByCode.get(code))
                            .filter(
                              (ev): ev is InstitutionalRequiredEvidenceCatalogDto => Boolean(ev)
                            );

                          return (
                            <div
                              key={q.id}
                              data-testid={`hc-guide-question-${q.questionCode}`}
                              className="bg-white rounded-xl border border-zu-border p-4 space-y-3"
                            >
                              {/* Level 2 Question Header */}
                              <div className="space-y-1">
                                <div className="flex flex-wrap items-center gap-2">
                                  <span className="px-2 py-0.5 rounded bg-indigo-50 text-indigo-900 font-mono text-[11px] font-bold">
                                    {q.questionCode}
                                  </span>
                                  <span
                                    className={`px-2 py-0.5 rounded text-[10px] font-semibold ${
                                      q.isMandatory
                                        ? 'bg-amber-100 text-amber-900'
                                        : 'bg-slate-100 text-slate-700'
                                    }`}
                                  >
                                    {q.isMandatory
                                      ? isRtl
                                        ? 'متطلب إلزامي'
                                        : 'Mandatory'
                                      : isRtl
                                        ? 'اختياري'
                                        : 'Optional'}
                                  </span>
                                  {q.isoClauseHint && (
                                    <span className="text-[11px] text-slate-500 font-mono">
                                      {q.isoClauseHint}
                                    </span>
                                  )}
                                </div>

                                <p className="text-xs sm:text-sm font-semibold text-zu-text leading-relaxed">
                                  {isRtl ? q.questionTextAr : q.questionTextEn}
                                </p>
                                <p className="text-[11px] text-zu-text-muted leading-relaxed">
                                  {isRtl ? q.questionTextEn : q.questionTextAr}
                                </p>
                              </div>

                              {/* Level 3 Required Evidence for this Question */}
                              <div className="pt-2 border-t border-slate-100 space-y-2">
                                <div className="text-[11px] font-bold text-slate-600 flex items-center gap-1.5">
                                  <FileText className="w-3.5 h-3.5 text-emerald-700" />
                                  <span>
                                    {isRtl
                                      ? `الأدلة المطلوبة لهذا السؤال (${linkedEvidence.length})`
                                      : `Required Evidence for This Question (${linkedEvidence.length})`}
                                  </span>
                                </div>

                                {linkedEvidence.length === 0 ? (
                                  <div className="text-[11px] text-zu-text-muted italic">
                                    {isRtl
                                      ? 'لا توجد أدلة مرتبطة بهذا السؤال في الدليل الحالي.'
                                      : 'No evidence items are linked to this question in the current catalog.'}
                                  </div>
                                ) : (
                                  <div className="grid grid-cols-1 md:grid-cols-2 gap-2.5">
                                    {linkedEvidence.map((ev) => (
                                      <div
                                        key={`${q.id}-${ev.id}`}
                                        data-testid={`hc-guide-evidence-${q.questionCode}-${ev.evidenceCode}`}
                                        className="rounded-lg border border-emerald-200/80 bg-emerald-50/30 p-3 flex flex-col justify-between gap-2"
                                      >
                                        <div className="space-y-1">
                                          <div className="flex flex-wrap items-center gap-1.5">
                                            <span className="px-1.5 py-0.5 rounded bg-emerald-100 text-emerald-900 font-mono text-[11px] font-bold">
                                              {ev.evidenceCode}
                                            </span>
                                            <span className="text-[10px] text-slate-500 font-mono">
                                              {domain.domainCode} · {q.questionCode}
                                            </span>
                                          </div>
                                          <div className="text-xs font-semibold text-zu-text">
                                            {isRtl ? ev.evidenceNameAr : ev.evidenceNameEn}
                                          </div>
                                          <div className="text-[11px] text-zu-text-muted">
                                            {isRtl ? ev.evidenceNameEn : ev.evidenceNameAr}
                                          </div>
                                          {ev.isoClauseHint && (
                                            <div className="text-[10px] text-slate-500 font-mono">
                                              {ev.isoClauseHint}
                                            </div>
                                          )}
                                        </div>

                                        {onNavigateToSubmissions && (
                                          <div className="pt-1 border-t border-emerald-100 flex justify-end">
                                            <button
                                              type="button"
                                              onClick={onNavigateToSubmissions}
                                              className="inline-flex items-center gap-1 text-[11px] font-semibold text-sky-800 hover:text-sky-950"
                                            >
                                              <span>
                                                {isRtl ? 'رفع ضمن طلب تسليم' : 'Upload via Submissions'}
                                              </span>
                                              <ArrowUpRight className="w-3 h-3" />
                                            </button>
                                          </div>
                                        )}
                                      </div>
                                    ))}
                                  </div>
                                )}
                              </div>
                            </div>
                          );
                        })}
                      </div>
                    )}

                    {/* Domain-Level Evidence Items without a Linked Question (Honest Rendering) */}
                    {unlinkedEvidence.length > 0 && (
                      <div
                        data-testid={`hc-guide-unlinked-evidence-${domain.domainCode}`}
                        className="bg-white rounded-xl border border-slate-200 p-4 space-y-2.5"
                      >
                        <div className="text-xs font-bold text-zu-text flex items-center gap-1.5">
                          <FileText className="w-3.5 h-3.5 text-slate-600" />
                          <span>
                            {isRtl
                              ? `أدلة إضافية على مستوى المجال (${unlinkedEvidence.length})`
                              : `Additional Domain-Level Evidence (${unlinkedEvidence.length})`}
                          </span>
                        </div>
                        <div className="grid grid-cols-1 md:grid-cols-2 gap-2.5">
                          {unlinkedEvidence.map((ev) => (
                            <div
                              key={ev.id}
                              data-testid={`hc-guide-domain-evidence-${ev.evidenceCode}`}
                              className="rounded-lg border border-slate-200 bg-slate-50/70 p-3 space-y-1"
                            >
                              <div className="flex flex-wrap items-center gap-1.5">
                                <span className="px-1.5 py-0.5 rounded bg-slate-200 text-slate-800 font-mono text-[11px] font-bold">
                                  {ev.evidenceCode}
                                </span>
                                <span className="text-[10px] text-slate-500 font-mono">
                                  {domain.domainCode}
                                </span>
                              </div>
                              <div className="text-xs font-semibold text-zu-text">
                                {isRtl ? ev.evidenceNameAr : ev.evidenceNameEn}
                              </div>
                              <div className="text-[11px] text-zu-text-muted">
                                {isRtl ? ev.evidenceNameEn : ev.evidenceNameAr}
                              </div>
                              {ev.isoClauseHint && (
                                <div className="text-[10px] text-slate-500 font-mono">
                                  {ev.isoClauseHint}
                                </div>
                              )}
                            </div>
                          ))}
                        </div>
                      </div>
                    )}
                  </div>
                )}
              </section>
            );
          })}
        </div>
      )}
    </div>
  );
};
