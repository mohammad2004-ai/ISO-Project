import React, { useEffect, useMemo, useState } from 'react';
import {
  Building2,
  CheckCircle2,
  AlertCircle,
  Clock,
  FileText,
  Search,
  Inbox,
  ShieldCheck,
  GraduationCap,
  ArrowUpRight,
  RefreshCw,
  ClipboardList,
  FolderOpen,
  BarChart3,
  AlertTriangle,
  Layers
} from 'lucide-react';
import {
  fetchV2InstitutionalOverview,
  searchV2Institutional,
  fetchV2Findings,
  fetchV2EvidenceOverview,
  fetchV2Reports
} from '../../services/api';
import type {
  AuditItem,
  DashboardMetrics,
  V2InstitutionalOverviewDto,
  V2EntityOperationalSummaryDto,
  V2GlobalSearchResponseDto,
  V2CrossEntityFindingDto,
  V2CrossEntityEvidenceOverviewDto,
  V2CrossEntityReportItemDto
} from '../../types/api';
import { COLLEGE_PROFILE_BY_CODE } from '../../entities/collegeProfiles';
import { resolveEntityExperienceCode, type V2EntityCode } from '../../entities/entityExperiences';

interface QmCommandCenterProps {
  isRtl: boolean;
  audits: AuditItem[];
  legacyMetrics?: DashboardMetrics | null;
  loadingAuditId?: string | null;
  onUrgentReview?: (item: DashboardMetrics['urgentActionItems'][number]) => void;
  onNavigateTab: (tab: 'audits' | 'submissions' | 'policies' | 'standards' | 'units' | 'v2-entities' | 'directory' | 'governance' | 'system-config') => void;
  onDrilldownAudits: (status?: string, unitId?: string) => void;
  onOpenEntityWorkspace: (unitId: string, experienceCode: V2EntityCode) => void;
  onScheduleAudit: (unitId?: string) => void;
  onOpenAuditDetails: (auditId: string) => void;
  onOpenEvidenceWorkspace: (audit: AuditItem) => void;
  onOpenFindings: (audit: AuditItem) => void;
  onOpenReport: (audit: AuditItem) => void;
}

type CommandCenterView = 'overview' | 'findings' | 'evidence' | 'reports';

export const QmCommandCenter: React.FC<QmCommandCenterProps> = ({
  isRtl,
  audits,
  legacyMetrics,
  loadingAuditId,
  onUrgentReview,
  onNavigateTab,
  onDrilldownAudits,
  onOpenEntityWorkspace,
  onScheduleAudit,
  onOpenAuditDetails,
  onOpenEvidenceWorkspace,
  onOpenFindings,
  onOpenReport
}) => {
  const [overview, setOverview] = useState<V2InstitutionalOverviewDto | null>(null);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);

  const [entitySearch, setEntitySearch] = useState<string>('');
  const [categoryFilter, setCategoryFilter] = useState<'all' | 'College' | 'AdminService'>('all');
  const [activeView, setActiveView] = useState<CommandCenterView>('overview');

  // Global backend search state
  const [globalQuery, setGlobalQuery] = useState<string>('');
  const [globalType, setGlobalType] = useState<string>('all');
  const [searchResults, setSearchResults] = useState<V2GlobalSearchResponseDto | null>(null);
  const [searching, setSearching] = useState<boolean>(false);

  // Cross-entity operational panels state
  const [panelUnitFilter, setPanelUnitFilter] = useState<string>('');
  const [findings, setFindings] = useState<V2CrossEntityFindingDto[]>([]);
  const [findingsStatusFilter, setFindingsStatusFilter] = useState<string>('');
  const [overdueOnly, setOverdueOnly] = useState<boolean>(false);
  const [evidenceOverview, setEvidenceOverview] = useState<V2CrossEntityEvidenceOverviewDto | null>(null);
  const [reports, setReports] = useState<V2CrossEntityReportItemDto[]>([]);
  const [panelLoading, setPanelLoading] = useState<boolean>(false);

  const loadOverview = async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await fetchV2InstitutionalOverview();
      setOverview(data);
    } catch (err) {
      setError(err instanceof Error ? err.message : (isRtl ? 'تعذر تحميل بيانات مركز القيادة الجامعي' : 'Failed to load university command center'));
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadOverview();
  }, []);

  useEffect(() => {
    if (activeView === 'findings') {
      setPanelLoading(true);
      fetchV2Findings({
        unitId: panelUnitFilter || undefined,
        status: findingsStatusFilter || undefined,
        overdueOnly: overdueOnly || undefined
      })
        .then(setFindings)
        .catch(() => setFindings([]))
        .finally(() => setPanelLoading(false));
    } else if (activeView === 'evidence') {
      setPanelLoading(true);
      fetchV2EvidenceOverview({ unitId: panelUnitFilter || undefined })
        .then(setEvidenceOverview)
        .catch(() => setEvidenceOverview(null))
        .finally(() => setPanelLoading(false));
    } else if (activeView === 'reports') {
      setPanelLoading(true);
      fetchV2Reports({ unitId: panelUnitFilter || undefined })
        .then(setReports)
        .catch(() => setReports([]))
        .finally(() => setPanelLoading(false));
    }
  }, [activeView, panelUnitFilter, findingsStatusFilter, overdueOnly]);

  const handleGlobalSearch = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!globalQuery.trim()) {
      setSearchResults(null);
      return;
    }
    setSearching(true);
    try {
      const res = await searchV2Institutional({ q: globalQuery.trim(), type: globalType });
      setSearchResults(res);
    } catch {
      setSearchResults({ query: globalQuery.trim(), totalCount: 0, items: [] });
    } finally {
      setSearching(false);
    }
  };

  const filteredEntities = useMemo(() => {
    const list = overview?.entities ?? [];
    const q = entitySearch.trim().toLowerCase();
    return list.filter((e) => {
      if (categoryFilter !== 'all' && e.category !== categoryFilter) return false;
      if (!q) return true;
      return (
        e.code.toLowerCase().includes(q) ||
        e.nameAr.toLowerCase().includes(q) ||
        e.nameEn.toLowerCase().includes(q)
      );
    });
  }, [overview, entitySearch, categoryFilter]);

  const collegeEntities = useMemo(
    () => filteredEntities.filter((e) => e.category === 'College'),
    [filteredEntities]
  );

  const adminServiceEntities = useMemo(
    () => filteredEntities.filter((e) => e.category !== 'College'),
    [filteredEntities]
  );

  const findAuditForAction = (auditId: string): AuditItem | undefined =>
    audits.find((a) => a.id === auditId);

  const renderEntityCard = (entity: V2EntityOperationalSummaryDto) => {
    const collegeMeta = COLLEGE_PROFILE_BY_CODE[entity.code.toUpperCase()];
    const expCode = (entity.experienceCode || resolveEntityExperienceCode(entity.code)) as V2EntityCode | null;
    const hasCapDue = entity.openFindingsCount > 0 || entity.outstandingCapCount > 0;
    return (
      <div
        key={entity.unitId}
        data-testid={`qm-entity-card-${entity.code}`}
        className="bg-white rounded-xl border border-zu-border p-4 shadow-xs hover:border-zu-primary/60 transition-all flex flex-col justify-between gap-3"
      >
        <div>
          <div className="flex items-start justify-between gap-2">
            <div className="min-w-0">
              <div className="flex items-center gap-1.5 flex-wrap">
                <span className="text-[10px] font-mono font-bold px-1.5 py-0.5 rounded bg-slate-100 text-slate-700">
                  {entity.code}
                </span>
                <span
                  className={`text-[10px] font-bold px-2 py-0.5 rounded-full border ${
                    hasCapDue
                      ? 'bg-rose-50 text-rose-700 border-rose-200'
                      : entity.pendingSubmissionCount > 0
                      ? 'bg-amber-50 text-amber-800 border-amber-200'
                      : entity.activeAuditCount > 0
                      ? 'bg-blue-50 text-blue-700 border-blue-200'
                      : 'bg-slate-100 text-slate-700 border-slate-200'
                  }`}
                >
                  {hasCapDue
                    ? (isRtl ? 'إجراء تصحيحي مستحق' : 'Corrective Action Due')
                    : entity.pendingSubmissionCount > 0
                    ? (isRtl ? 'تسليم معلق' : 'Pending Submission')
                    : entity.activeAuditCount > 0
                    ? (isRtl ? 'تدقيق نشط' : 'Active Audit')
                    : (isRtl ? 'لا توجد تدقيقات نشطة' : 'No Active Audits')}
                </span>
              </div>
              <h4 className="text-sm font-bold text-zu-text mt-2 truncate" title={isRtl ? entity.nameAr : entity.nameEn}>
                {isRtl ? entity.nameAr : entity.nameEn}
              </h4>
              <p className="text-[11px] text-zu-text-muted truncate">
                {isRtl ? entity.nameEn : entity.nameAr}
              </p>
              {collegeMeta && (
                <p className="text-[10px] text-indigo-700 font-semibold mt-1">
                  {collegeMeta.cluster}
                </p>
              )}
            </div>
          </div>

          <div className="grid grid-cols-4 gap-1.5 mt-3 text-center">
            <div className="rounded-lg bg-slate-50 border border-slate-200/80 p-1.5">
              <div className="text-[10px] text-zu-text-muted">{isRtl ? 'تدقيق' : 'Audits'}</div>
              <div className="text-xs font-bold text-zu-text">{entity.activeAuditCount}</div>
            </div>
            <div className="rounded-lg bg-slate-50 border border-slate-200/80 p-1.5">
              <div className="text-[10px] text-zu-text-muted">{isRtl ? 'تسليم' : 'Subs'}</div>
              <div className="text-xs font-bold text-indigo-700">{entity.pendingSubmissionCount}</div>
            </div>
            <div className="rounded-lg bg-slate-50 border border-slate-200/80 p-1.5">
              <div className="text-[10px] text-zu-text-muted">{isRtl ? 'ملاحظات' : 'Findings'}</div>
              <div className="text-xs font-bold text-amber-700">{entity.openFindingsCount}</div>
            </div>
            <div className="rounded-lg bg-slate-50 border border-slate-200/80 p-1.5">
              <div className="text-[10px] text-zu-text-muted">CAP</div>
              <div className="text-xs font-bold text-rose-700">{entity.outstandingCapCount}</div>
            </div>
          </div>

          {(entity.lastActivitySummaryAr || entity.lastActivitySummaryEn) && (
            <p className="text-[10px] text-zu-text-muted mt-2 truncate">
              {isRtl ? entity.lastActivitySummaryAr : entity.lastActivitySummaryEn}
            </p>
          )}
        </div>

        <div className="flex items-center gap-2 pt-2 border-t border-zu-border/70">
          {expCode ? (
            <button
              type="button"
              data-testid={`qm-open-entity-${entity.code}`}
              onClick={() => onOpenEntityWorkspace(entity.unitId, expCode)}
              className="flex-1 inline-flex items-center justify-center gap-1.5 px-3 py-1.5 rounded-lg bg-zu-primary hover:bg-zu-primary-dark text-white text-xs font-semibold transition-colors"
            >
              <span>{isRtl ? 'فتح مساحة العمل' : 'Open Workspace'}</span>
              <ArrowUpRight className="w-3.5 h-3.5" />
            </button>
          ) : (
            <span className="flex-1 text-center px-3 py-1.5 rounded-lg bg-amber-50 border border-amber-200 text-amber-800 text-[11px] font-semibold">
              {isRtl ? 'بانتظار ربط مساحة العمل' : 'Workspace Unmapped'}
            </span>
          )}
          <button
            type="button"
            onClick={() => onScheduleAudit(entity.unitId)}
            title={isRtl ? 'جدولة تدقيق لهذه الجهة' : 'Schedule audit for entity'}
            className="px-2.5 py-1.5 rounded-lg border border-zu-border bg-slate-50 hover:bg-slate-100 text-xs font-semibold text-zu-text"
          >
            {isRtl ? '+ تدقيق' : '+ Audit'}
          </button>
        </div>
      </div>
    );
  };

  return (
    <div className="space-y-6" data-testid="qm-command-center">
      {/* 1. Command Center Header & Global University Search */}
      <div className="bg-white rounded-2xl border border-zu-border p-5 shadow-xs space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <div className="flex items-center gap-2">
              <ShieldCheck className="w-5 h-5 text-zu-primary" />
              <h2 className="text-lg font-bold text-zu-text">
                {isRtl ? 'مركز القيادة الجامعي لمدير الجودة' : 'University-Wide Quality Manager Command Center'}
              </h2>
            </div>
            <p className="text-xs text-zu-text-muted mt-0.5">
              {isRtl
                ? 'الإشراف المؤسسي الكامل على الكليات الـ 16 والوحدات الإدارية والخدمية من سجلات الخادم الفعلية'
                : 'Real-time institutional oversight across all 16 official colleges and 7 administrative & service entities'}
            </p>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              onClick={loadOverview}
              disabled={loading}
              className="inline-flex items-center gap-1.5 px-3 py-2 rounded-lg border border-zu-border bg-white hover:bg-slate-50 text-xs font-semibold text-zu-text disabled:opacity-50"
            >
              <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
              <span>{isRtl ? 'تحديث' : 'Refresh'}</span>
            </button>
            <button
              type="button"
              onClick={() => onScheduleAudit()}
              className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-lg bg-zu-primary hover:bg-zu-primary-dark text-white text-xs font-bold"
            >
              <span>{isRtl ? '+ جدولة تدقيق مؤسسي' : '+ Schedule Institutional Audit'}</span>
            </button>
          </div>
        </div>

        {/* Global Search Bar */}
        <form onSubmit={handleGlobalSearch} className="flex flex-col sm:flex-row gap-2">
          <div className="relative flex-1">
            <Search className="w-4 h-4 text-zu-text-muted absolute top-2.5 start-3" />
            <input
              type="text"
              data-testid="qm-global-search-input"
              value={globalQuery}
              onChange={(e) => {
                setGlobalQuery(e.target.value);
                if (!e.target.value.trim()) setSearchResults(null);
              }}
              placeholder={
                isRtl
                  ? 'بحث شامل في الكليات، الجهات، عمليات التدقيق، الأدلة، التسليمات، الملاحظات، والتقارير...'
                  : 'Global search across colleges, entities, audits, evidence, submissions, findings, and reports...'
              }
              className="w-full ps-9 pe-3 py-2 rounded-lg border border-zu-border text-xs focus:outline-zu-primary"
            />
          </div>
          <select
            value={globalType}
            onChange={(e) => setGlobalType(e.target.value)}
            className="px-3 py-2 rounded-lg border border-zu-border bg-white text-xs font-semibold"
          >
            <option value="all">{isRtl ? 'جميع السجلات' : 'All Records'}</option>
            <option value="entities">{isRtl ? 'الجهات والكليات' : 'Entities & Colleges'}</option>
            <option value="audits">{isRtl ? 'عمليات التدقيق' : 'Audits'}</option>
            <option value="submissions">{isRtl ? 'التسليمات' : 'Submissions'}</option>
            <option value="evidence">{isRtl ? 'الأدلة' : 'Evidence'}</option>
            <option value="findings">{isRtl ? 'الملاحظات' : 'Findings'}</option>
            <option value="reports">{isRtl ? 'التقارير' : 'Reports'}</option>
          </select>
          <button
            type="submit"
            disabled={searching}
            className="px-4 py-2 rounded-lg bg-slate-800 hover:bg-slate-900 text-white text-xs font-bold disabled:opacity-50"
          >
            {searching ? (isRtl ? 'جاري البحث...' : 'Searching...') : (isRtl ? 'بحث' : 'Search')}
          </button>
        </form>

        {searchResults && (
          <div className="rounded-xl border border-indigo-200 bg-indigo-50/40 p-3 space-y-2" data-testid="qm-global-search-results">
            <div className="flex items-center justify-between text-xs font-bold text-indigo-900">
              <span>
                {isRtl ? `نتائج البحث (${searchResults.totalCount})` : `Search Results (${searchResults.totalCount})`}
              </span>
              <button type="button" onClick={() => setSearchResults(null)} className="text-indigo-700 hover:underline">
                {isRtl ? 'إغلاق' : 'Clear'}
              </button>
            </div>
            {searchResults.items.length === 0 ? (
              <p className="text-xs text-zu-text-muted">{isRtl ? 'لا توجد نتائج مطابقة.' : 'No matching records found.'}</p>
            ) : (
              <div className="grid grid-cols-1 md:grid-cols-2 gap-2 max-h-60 overflow-y-auto">
                {searchResults.items.map((item) => (
                  <button
                    key={`${item.itemType}-${item.id}`}
                    type="button"
                    onClick={() => {
                      const matchedEntity = overview?.entities.find((e) => e.unitId === item.unitId);
                      const expCode = (matchedEntity?.experienceCode ||
                        resolveEntityExperienceCode(item.unitCode, matchedEntity?.unitType)) as V2EntityCode | null;
                      if (expCode) {
                        onOpenEntityWorkspace(item.unitId, expCode);
                      }
                    }}
                    className="text-start bg-white p-2.5 rounded-lg border border-zu-border hover:border-zu-primary transition-colors flex items-center justify-between gap-2"
                  >
                    <div className="min-w-0">
                      <div className="flex items-center gap-1.5 text-[10px]">
                        <span className="px-1.5 py-0.5 rounded bg-indigo-100 text-indigo-800 font-bold">{item.itemType}</span>
                        <span className="font-mono text-slate-600">{item.unitCode}</span>
                        <span className="text-zu-text-muted truncate">{isRtl ? item.unitNameAr : item.unitNameEn}</span>
                      </div>
                      <div className="text-xs font-semibold text-zu-text truncate mt-1">
                        {isRtl ? item.titleAr : item.titleEn}
                      </div>
                    </div>
                    <span className="text-[10px] font-semibold px-2 py-0.5 rounded bg-slate-100 text-slate-700 shrink-0">
                      {item.status}
                    </span>
                  </button>
                ))}
              </div>
            )}
          </div>
        )}
      </div>

      {error && (
        <div className="bg-red-50 border border-red-200 rounded-xl p-4 flex items-center justify-between text-xs text-red-800">
          <span className="flex items-center gap-2">
            <AlertCircle className="w-4 h-4 shrink-0" />
            <span>{error}</span>
          </span>
          <button type="button" onClick={loadOverview} className="font-bold underline">
            {isRtl ? 'إعادة المحاولة' : 'Retry'}
          </button>
        </div>
      )}

      {/* 2. University-Wide Clickable KPI Indicators */}
      <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-6 gap-3">
        <button
          type="button"
          onClick={() => { setActiveView('overview'); setCategoryFilter('all'); }}
          className="bg-white p-4 rounded-xl border border-zu-border shadow-xs text-start hover:border-zu-primary transition-colors"
        >
          <div className="flex items-center justify-between text-[11px] text-zu-text-muted font-semibold">
            <span>{isRtl ? 'الجهات المدعومة' : 'Supported Entities'}</span>
            <Building2 className="w-4 h-4 text-zu-primary" />
          </div>
          <div className="text-2xl font-bold text-zu-text mt-1" data-testid="kpi-total-entities">
            {overview ? overview.totalSupportedEntities : '—'}
          </div>
          <div className="text-[10px] text-zu-text-muted mt-1">
            {overview
              ? (isRtl ? `${overview.totalColleges} كلية + ${overview.totalAdminAndServiceEntities} جهات` : `${overview.totalColleges} colleges + ${overview.totalAdminAndServiceEntities} units`)
              : (isRtl ? 'بانتظار التحميل' : 'Loading...')}
          </div>
        </button>

        <button
          type="button"
          onClick={() => { setActiveView('overview'); setCategoryFilter('College'); }}
          className="bg-white p-4 rounded-xl border border-zu-border shadow-xs text-start hover:border-indigo-500 transition-colors"
        >
          <div className="flex items-center justify-between text-[11px] text-zu-text-muted font-semibold">
            <span>{isRtl ? 'إجمالي الكليات' : 'Total Colleges'}</span>
            <GraduationCap className="w-4 h-4 text-indigo-600" />
          </div>
          <div className="text-2xl font-bold text-indigo-700 mt-1" data-testid="kpi-total-colleges">
            {overview ? overview.totalColleges : '—'}
          </div>
          <div className="text-[10px] text-zu-text-muted mt-1">
            {isRtl ? 'كليات جامعة الزرقاء' : 'Official ZU Colleges'}
          </div>
        </button>

        <button
          type="button"
          onClick={() => onDrilldownAudits('')}
          className="bg-white p-4 rounded-xl border border-zu-border shadow-xs text-start hover:border-blue-500 transition-colors"
        >
          <div className="flex items-center justify-between text-[11px] text-zu-text-muted font-semibold">
            <span>{isRtl ? 'التدقيقات النشطة' : 'Active Audits'}</span>
            <ClipboardList className="w-4 h-4 text-blue-600" />
          </div>
          <div className="text-2xl font-bold text-zu-text mt-1" data-testid="kpi-active-audits">
            {overview ? overview.activeAudits : '—'}
          </div>
          <div className="text-[10px] text-zu-text-muted mt-1">
            {overview ? `${overview.draftAudits} ${isRtl ? 'مسودة' : 'draft'} · ${overview.completedAudits} ${isRtl ? 'مغلق' : 'closed'}` : ''}
          </div>
        </button>

        <button
          type="button"
          onClick={() => onNavigateTab('submissions')}
          className="bg-white p-4 rounded-xl border border-zu-border shadow-xs text-start hover:border-sky-500 transition-colors"
        >
          <div className="flex items-center justify-between text-[11px] text-zu-text-muted font-semibold">
            <span>{isRtl ? 'تسليمات قيد المتابعة' : 'Pending Submissions'}</span>
            <Inbox className="w-4 h-4 text-sky-600" />
          </div>
          <div className="text-2xl font-bold text-sky-700 mt-1" data-testid="kpi-pending-submissions">
            {overview ? overview.pendingSubmissions : '—'}
          </div>
          <div className="text-[10px] text-zu-text-muted mt-1">
            {overview ? `${overview.incomingSubmissions} ${isRtl ? 'واردة للمراجعة' : 'incoming review'}` : ''}
          </div>
        </button>

        <button
          type="button"
          onClick={() => setActiveView('evidence')}
          className="bg-white p-4 rounded-xl border border-zu-border shadow-xs text-start hover:border-emerald-500 transition-colors"
        >
          <div className="flex items-center justify-between text-[11px] text-zu-text-muted font-semibold">
            <span>{isRtl ? 'الأدلة المفحوصة' : 'Verified Evidence'}</span>
            <CheckCircle2 className="w-4 h-4 text-emerald-600" />
          </div>
          <div className="text-2xl font-bold text-emerald-700 mt-1" data-testid="kpi-verified-evidence">
            {overview ? overview.verifiedEvidence : '—'}
          </div>
          <div className="text-[10px] text-amber-700 mt-1">
            {overview ? `${overview.missingEvidence} ${isRtl ? 'بند ناقص' : 'missing items'}` : ''}
          </div>
        </button>

        <button
          type="button"
          onClick={() => setActiveView('findings')}
          className="bg-white p-4 rounded-xl border border-zu-border shadow-xs text-start hover:border-rose-500 transition-colors"
        >
          <div className="flex items-center justify-between text-[11px] text-zu-text-muted font-semibold">
            <span>{isRtl ? 'الملاحظات المفتوحة' : 'Open Findings'}</span>
            <AlertTriangle className="w-4 h-4 text-rose-600" />
          </div>
          <div className="text-2xl font-bold text-rose-700 mt-1" data-testid="kpi-open-findings">
            {overview ? overview.openFindings : '—'}
          </div>
          <div className="text-[10px] text-rose-700 mt-1">
            {overview
              ? `${overview.correctiveActionsInProgress} ${isRtl ? 'إجراء تصحيحي نشط' : 'active CAP'} · ${overview.overdueCorrectiveActions} ${isRtl ? 'إجراء متأخر' : 'overdue CAP'}`
              : ''}
          </div>
        </button>
      </div>

      {/* 2B. Quality Manager Pending & Urgent Actions */}
      {legacyMetrics && (
        <div className="bg-white rounded-xl border border-zu-border shadow-xs p-5" data-testid="qm-urgent-actions-panel">
          <div className="flex items-center justify-between mb-3">
            <h3 className="text-sm font-bold text-zu-text">
              {isRtl ? 'إجراءات مدير الجودة العاجلة' : 'Quality Manager Urgent Actions'}
            </h3>
            <span className="text-xs bg-red-100 text-red-800 font-bold px-2 py-0.5 rounded-full">
              {legacyMetrics.urgentActions}
            </span>
          </div>
          {legacyMetrics.urgentActionItems.length === 0 ? (
            <div className="py-4 px-4 text-center border border-dashed border-zu-border rounded-lg bg-zu-subtle/50 text-xs text-zu-text-muted">
              {isRtl ? 'لا توجد مهام مستعجلة معلقة.' : 'No pending urgent actions.'}
            </div>
          ) : (
            <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3">
              {legacyMetrics.urgentActionItems.map((item, idx) => (
                <div key={`${item.auditId}-${item.actionType}-${idx}`} className="p-3 rounded-lg border border-red-200 bg-red-50/50 text-xs flex flex-col justify-between">
                  <div>
                    <div className="flex items-center justify-between mb-1">
                      <span className="font-bold text-red-900">{item.unitNameAr}</span>
                      <span className="text-[10px] font-semibold text-red-700 bg-red-100 px-1.5 py-0.5 rounded">
                        {item.severity}
                      </span>
                    </div>
                    <p className="text-zu-text-muted mb-2">{item.descriptionAr}</p>
                  </div>
                  <div className="flex items-center justify-between text-[10px] text-red-700 pt-1 border-t border-red-200/60">
                    <span>{isRtl ? 'تاريخ الاستحقاق: ' : 'Due: '}{item.dueDate}</span>
                    {onUrgentReview && (
                      <button
                        type="button"
                        data-testid={`urgent-review-btn-${item.auditId}`}
                        disabled={!item.auditId || Boolean(loadingAuditId)}
                        onClick={() => onUrgentReview(item)}
                        className="font-bold underline hover:text-red-900 disabled:opacity-50 disabled:cursor-not-allowed"
                      >
                        {loadingAuditId === item.auditId
                          ? (isRtl ? 'جاري التحميل...' : 'Loading...')
                          : (isRtl ? 'مراجعة الآن' : 'Review')}
                      </button>
                    )}
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>
      )}

      {/* 3. Cross-Entity Command Center Mode Switcher */}
      <div className="bg-white rounded-xl border border-zu-border p-2 flex flex-wrap items-center justify-between gap-2 shadow-xs">
        <div className="flex flex-wrap gap-1.5">
          {[
            { id: 'overview' as const, labelAr: `دليل الجهات والكليات (${overview ? overview.totalSupportedEntities : '—'})`, labelEn: `Institutional Directory (${overview ? overview.totalSupportedEntities : '—'})`, icon: Layers },
            { id: 'findings' as const, labelAr: 'الملاحظات والإجراءات التصحيحية', labelEn: 'Findings & CAP', icon: AlertTriangle },
            { id: 'evidence' as const, labelAr: 'الأدلة والنواقص المؤسسية', labelEn: 'Evidence & Missing Items', icon: FolderOpen },
            { id: 'reports' as const, labelAr: 'التقارير الجامعية', labelEn: 'University Reports', icon: BarChart3 }
          ].map((tab) => {
            const Icon = tab.icon;
            return (
              <button
                key={tab.id}
                type="button"
                data-testid={`qm-view-tab-${tab.id}`}
                onClick={() => setActiveView(tab.id)}
                className={`inline-flex items-center gap-1.5 px-3 py-2 rounded-lg text-xs font-bold transition-colors ${
                  activeView === tab.id
                    ? 'bg-zu-primary text-white'
                    : 'text-zu-text-muted hover:bg-slate-100 hover:text-zu-text'
                }`}
              >
                <Icon className="w-3.5 h-3.5" />
                <span>{isRtl ? tab.labelAr : tab.labelEn}</span>
              </button>
            );
          })}
        </div>

        <div className="flex items-center gap-2 text-xs px-2">
          <button
            type="button"
            onClick={() => onNavigateTab('policies')}
            className="text-zu-primary font-semibold hover:underline inline-flex items-center gap-1"
          >
            <FileText className="w-3.5 h-3.5" />
            <span>{isRtl ? `السياسات (${overview?.policiesCount ?? 0})` : `Policies (${overview?.policiesCount ?? 0})`}</span>
          </button>
        </div>
      </div>

      {/* 4. Active View Content */}
      {activeView === 'overview' && (
        <div className="space-y-6" data-testid="qm-entity-directory">
          {/* Lifecycle Distribution Bar */}
          {(overview || legacyMetrics) && (
            <div className="bg-white rounded-xl border border-zu-border p-4 shadow-xs">
              <div className="flex items-center justify-between mb-3">
                <h3 className="text-xs font-bold text-zu-text">
                  {isRtl ? 'توزيع عمليات التدقيق على مستوى الجامعة' : 'University-Wide Audit Lifecycle Distribution'}
                </h3>
                <span className="text-[11px] font-semibold text-zu-primary">
                  {isRtl ? 'نسبة الامتثال: ' : 'Compliance Rate: '}
                  <strong>{overview ? overview.institutionalComplianceRate : legacyMetrics!.institutionalComplianceRate}%</strong>
                </span>
              </div>
              <div className="grid grid-cols-3 sm:grid-cols-5 lg:grid-cols-9 gap-2">
                {[
                  { key: 'Draft', labelAr: 'مسودة', labelEn: 'Draft', count: (overview ?? legacyMetrics!).auditsByStatus.draft },
                  { key: 'Ready', labelAr: 'جاهز', labelEn: 'Ready', count: (overview ?? legacyMetrics!).auditsByStatus.ready },
                  { key: 'EvidenceCollection', labelAr: 'جمع الأدلة', labelEn: 'Evidence', count: (overview ?? legacyMetrics!).auditsByStatus.evidenceCollection },
                  { key: 'Assessment', labelAr: 'التقييم', labelEn: 'Assessment', count: (overview ?? legacyMetrics!).auditsByStatus.assessment },
                  { key: 'QualityReview', labelAr: 'مراجعة الجودة', labelEn: 'Review', count: (overview ?? legacyMetrics!).auditsByStatus.qualityReview },
                  { key: 'CorrectiveActions', labelAr: 'إجراءات تصحيحية', labelEn: 'CAP', count: (overview ?? legacyMetrics!).auditsByStatus.correctiveActions ?? 0 },
                  { key: 'CapPlanRequired', labelAr: 'خطة تصحيح', labelEn: 'CAP Plan', count: (overview ?? legacyMetrics!).auditsByStatus.capPlanRequired },
                  { key: 'ReadyForClosure', labelAr: 'للإغلاق', labelEn: 'Closure', count: (overview ?? legacyMetrics!).auditsByStatus.readyForClosure },
                  { key: 'Closed', labelAr: 'مغلق', labelEn: 'Closed', count: (overview ?? legacyMetrics!).auditsByStatus.closed }
                ].map((s) => (
                  <button
                    key={s.key}
                    type="button"
                    onClick={() => onDrilldownAudits(s.key)}
                    className="p-2 rounded-lg border border-zu-border bg-slate-50 hover:border-zu-primary text-center transition-colors"
                  >
                    <span className="text-[10px] font-bold text-zu-text-muted block truncate">
                      {isRtl ? s.labelAr : s.labelEn}
                    </span>
                    <span className="text-base font-bold text-zu-text">{s.count}</span>
                  </button>
                ))}
              </div>
            </div>
          )}

          {/* Entity Directory Filter Bar */}
          <div className="bg-white rounded-xl border border-zu-border p-4 shadow-xs flex flex-wrap items-center justify-between gap-3">
            <div className="relative flex-1 min-w-[220px]">
              <Search className="w-4 h-4 text-zu-text-muted absolute top-2.5 start-3" />
              <input
                type="text"
                data-testid="qm-entity-search-input"
                value={entitySearch}
                onChange={(e) => setEntitySearch(e.target.value)}
                placeholder={isRtl ? 'ابحث باسم الكلية أو الجهة أو الرمز...' : 'Filter colleges or entities by name or code...'}
                className="w-full ps-9 pe-3 py-2 rounded-lg border border-zu-border text-xs focus:outline-zu-primary"
              />
            </div>

            <div className="flex items-center gap-1.5 text-xs">
              {[
                { id: 'all' as const, labelAr: `الكل (${overview?.totalSupportedEntities ?? 23})`, labelEn: `All (${overview?.totalSupportedEntities ?? 23})` },
                { id: 'College' as const, labelAr: `الكليات (${overview?.totalColleges ?? 16})`, labelEn: `Colleges (${overview?.totalColleges ?? 16})` },
                { id: 'AdminService' as const, labelAr: `الإدارات والخدمات (${overview?.totalAdminAndServiceEntities ?? 7})`, labelEn: `Admin & Service (${overview?.totalAdminAndServiceEntities ?? 7})` }
              ].map((cat) => (
                <button
                  key={cat.id}
                  type="button"
                  data-testid={`qm-category-filter-${cat.id}`}
                  onClick={() => setCategoryFilter(cat.id)}
                  className={`px-3 py-1.5 rounded-lg font-bold transition-colors ${
                    categoryFilter === cat.id
                      ? 'bg-zu-primary text-white'
                      : 'bg-slate-100 text-zu-text-muted hover:text-zu-text'
                  }`}
                >
                  {isRtl ? cat.labelAr : cat.labelEn}
                </button>
              ))}
            </div>
          </div>

          {/* Colleges Grouping (16 Independent Colleges) */}
          {collegeEntities.length > 0 && (
            <section className="space-y-3" data-testid="qm-colleges-section">
              <div className="flex items-center justify-between">
                <h3 className="text-sm font-bold text-zu-text flex items-center gap-2">
                  <GraduationCap className="w-4 h-4 text-indigo-600" />
                  <span>{isRtl ? 'الكليات الأكاديمية الرسمية (16 كلية مستقلة)' : 'Official Academic Colleges (16 Independent Entities)'}</span>
                </h3>
                <span className="text-xs font-bold text-indigo-700 bg-indigo-50 px-2.5 py-0.5 rounded-full">
                  {collegeEntities.length}
                </span>
              </div>
              <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-3" data-testid="qm-colleges-grid">
                {collegeEntities.map(renderEntityCard)}
              </div>
            </section>
          )}

          {/* Administrative & Service Entities Grouping */}
          {adminServiceEntities.length > 0 && (
            <section className="space-y-3" data-testid="qm-admin-entities-section">
              <div className="flex items-center justify-between">
                <h3 className="text-sm font-bold text-zu-text flex items-center gap-2">
                  <Building2 className="w-4 h-4 text-emerald-600" />
                  <span>{isRtl ? 'المراكز والوحدات الإدارية والخدمية' : 'Administrative & Service Entities'}</span>
                </h3>
                <span className="text-xs font-bold text-emerald-700 bg-emerald-50 px-2.5 py-0.5 rounded-full">
                  {adminServiceEntities.length}
                </span>
              </div>
              <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-3" data-testid="qm-admin-entities-grid">
                {adminServiceEntities.map(renderEntityCard)}
              </div>
            </section>
          )}

          {/* Recent University-Wide Activities */}
          {overview && overview.recentlyCompletedActivities.length > 0 && (
            <section className="bg-white rounded-xl border border-zu-border p-4 shadow-xs space-y-3">
              <h3 className="text-xs font-bold text-zu-text flex items-center gap-2">
                <Clock className="w-4 h-4 text-zu-primary" />
                <span>{isRtl ? 'أحدث الأنشطة عبر الجامعة' : 'Recent University-Wide Activities'}</span>
              </h3>
              <div className="divide-y divide-zu-border/60">
                {overview.recentlyCompletedActivities.map((act) => (
                  <div key={`${act.activityType}-${act.referenceId}`} className="py-2 flex items-center justify-between gap-3 text-xs">
                    <div className="min-w-0">
                      <span className="font-mono text-[10px] px-1.5 py-0.5 rounded bg-slate-100 text-slate-700 me-2">
                        {act.entityCode}
                      </span>
                      <span className="font-semibold text-zu-text">{isRtl ? act.titleAr : act.titleEn}</span>
                    </div>
                    <div className="flex items-center gap-2 shrink-0">
                      <span className="px-2 py-0.5 rounded-full bg-blue-50 text-blue-700 text-[10px] font-bold">
                        {act.status}
                      </span>
                      {act.activityType === 'Audit' || act.activityType === 'CompletedAudit' ? (
                        <button
                          type="button"
                          onClick={() => onOpenAuditDetails(act.referenceId)}
                          className="text-zu-primary font-semibold hover:underline"
                        >
                          {isRtl ? 'التفاصيل' : 'Details'}
                        </button>
                      ) : null}
                    </div>
                  </div>
                ))}
              </div>
            </section>
          )}
        </div>
      )}

      {/* Cross-Entity Findings & CAP Panel */}
      {activeView === 'findings' && (
        <div className="bg-white rounded-xl border border-zu-border p-5 shadow-xs space-y-4" data-testid="qm-cross-findings-panel">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <h3 className="text-sm font-bold text-zu-text">
              {isRtl ? 'الملاحظات والإجراءات التصحيحية عبر الجهات' : 'Cross-Entity Findings & Corrective Actions'}
            </h3>
            <div className="flex flex-wrap items-center gap-2 text-xs">
              <select
                value={panelUnitFilter}
                onChange={(e) => setPanelUnitFilter(e.target.value)}
                className="p-2 rounded-lg border border-zu-border bg-white"
              >
                <option value="">{isRtl ? 'جميع الجهات' : 'All Entities'}</option>
                {(overview?.entities ?? []).map((e) => (
                  <option key={e.unitId} value={e.unitId}>
                    {isRtl ? e.nameAr : e.nameEn} ({e.code})
                  </option>
                ))}
              </select>
              <select
                value={findingsStatusFilter}
                onChange={(e) => setFindingsStatusFilter(e.target.value)}
                className="p-2 rounded-lg border border-zu-border bg-white"
              >
                <option value="">{isRtl ? 'جميع الحالات' : 'All Statuses'}</option>
                <option value="Open">{isRtl ? 'مفتوحة' : 'Open'}</option>
                <option value="Closed">{isRtl ? 'مغلقة' : 'Closed'}</option>
              </select>
              <label className="inline-flex items-center gap-1.5 px-2.5 py-2 rounded-lg border border-zu-border cursor-pointer">
                <input
                  type="checkbox"
                  checked={overdueOnly}
                  onChange={(e) => setOverdueOnly(e.target.checked)}
                />
                <span>{isRtl ? 'المتأخرة فقط' : 'Overdue Only'}</span>
              </label>
            </div>
          </div>

          {panelLoading ? (
            <p className="text-xs text-zu-text-muted">{isRtl ? 'جاري التحميل...' : 'Loading findings...'}</p>
          ) : findings.length === 0 ? (
            <p className="text-xs text-zu-text-muted">{isRtl ? 'لا توجد ملاحظات مطابقة.' : 'No matching findings.'}</p>
          ) : (
            <div className="space-y-2">
              {findings.map((f) => {
                const matchedAudit = findAuditForAction(f.auditId);
                return (
                  <div key={f.findingId} className="p-3 rounded-lg border border-zu-border flex flex-wrap items-center justify-between gap-3 text-xs">
                    <div className="space-y-1 min-w-0 flex-1">
                      <div className="flex items-center gap-2 flex-wrap">
                        <span className="font-mono text-[10px] px-1.5 py-0.5 rounded bg-slate-100">{f.unitCode}</span>
                        <span className="font-bold text-zu-text">{isRtl ? f.unitNameAr : f.unitNameEn}</span>
                        <span className="px-2 py-0.5 rounded bg-amber-50 text-amber-800 font-semibold">{f.severity}</span>
                        <span className="px-2 py-0.5 rounded bg-slate-100 text-slate-700 font-semibold">CAP: {f.capStatus}</span>
                        {f.isOverdue && (
                          <span className="px-2 py-0.5 rounded bg-red-100 text-red-800 font-bold">
                            {isRtl ? 'متأخر' : 'Overdue'}
                          </span>
                        )}
                      </div>
                      <p className="text-zu-text">{isRtl ? f.descriptionAr : (f.descriptionEn ?? f.descriptionAr)}</p>
                    </div>
                    {matchedAudit && (
                      <button
                        type="button"
                        onClick={() => onOpenFindings(matchedAudit)}
                        className="px-3 py-1.5 rounded-lg bg-zu-primary text-white font-semibold"
                      >
                        {isRtl ? 'إدارة CAP' : 'Manage CAP'}
                      </button>
                    )}
                  </div>
                );
              })}
            </div>
          )}
        </div>
      )}

      {/* Cross-Entity Evidence & Missing Evidence Panel */}
      {activeView === 'evidence' && (
        <div className="bg-white rounded-xl border border-zu-border p-5 shadow-xs space-y-4" data-testid="qm-cross-evidence-panel">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <h3 className="text-sm font-bold text-zu-text">
              {isRtl ? 'الأدلة والنواقص عبر الجهات المؤسسية' : 'Cross-Entity Evidence & Missing Items'}
            </h3>
            <select
              value={panelUnitFilter}
              onChange={(e) => setPanelUnitFilter(e.target.value)}
              className="p-2 rounded-lg border border-zu-border bg-white text-xs"
            >
              <option value="">{isRtl ? 'جميع الجهات' : 'All Entities'}</option>
              {(overview?.entities ?? []).map((e) => (
                <option key={e.unitId} value={e.unitId}>
                  {isRtl ? e.nameAr : e.nameEn} ({e.code})
                </option>
              ))}
            </select>
          </div>

          {panelLoading ? (
            <p className="text-xs text-zu-text-muted">{isRtl ? 'جاري التحميل...' : 'Loading evidence overview...'}</p>
          ) : evidenceOverview ? (
            <div className="space-y-4">
              <div className="grid grid-cols-3 gap-3 text-xs">
                <div className="p-3 rounded-lg bg-slate-50 border border-zu-border">
                  <div className="text-zu-text-muted">{isRtl ? 'وثائق الأدلة' : 'Documents'}</div>
                  <div className="text-lg font-bold">{evidenceOverview.totalDocuments}</div>
                </div>
                <div className="p-3 rounded-lg bg-emerald-50 border border-emerald-200">
                  <div className="text-emerald-800">{isRtl ? 'نسخ مفحوصة' : 'Verified Versions'}</div>
                  <div className="text-lg font-bold text-emerald-900">{evidenceOverview.totalVerifiedVersions}</div>
                </div>
                <div className="p-3 rounded-lg bg-amber-50 border border-amber-200">
                  <div className="text-amber-800">{isRtl ? 'بنود ناقصة' : 'Missing Checklist Items'}</div>
                  <div className="text-lg font-bold text-amber-900">{evidenceOverview.totalMissingQuestions}</div>
                </div>
              </div>

              {evidenceOverview.missingEvidenceAudits.length > 0 && (
                <div className="space-y-2">
                  <h4 className="text-xs font-bold text-amber-900">
                    {isRtl ? 'عمليات تدقيق تحتوي أدلة ناقصة' : 'Audits with Missing Evidence'}
                  </h4>
                  {evidenceOverview.missingEvidenceAudits.map((m) => {
                    const matchedAudit = findAuditForAction(m.auditId);
                    return (
                      <div key={m.auditId} className="p-3 rounded-lg border border-amber-200 bg-amber-50/40 flex items-center justify-between gap-3 text-xs">
                        <div>
                          <span className="font-mono text-[10px] me-2">{m.unitCode}</span>
                          <span className="font-bold">{isRtl ? m.unitNameAr : m.unitNameEn}</span>
                          <span className="text-zu-text-muted ms-2">
                            ({m.verifiedMappedQuestions}/{m.totalChecklistQuestions} {isRtl ? 'مغطى' : 'covered'}, {m.missingQuestionsCount} {isRtl ? 'ناقص' : 'missing'})
                          </span>
                        </div>
                        {matchedAudit && (
                          <button
                            type="button"
                            onClick={() => onOpenEvidenceWorkspace(matchedAudit)}
                            className="px-3 py-1.5 rounded-lg bg-zu-primary text-white font-semibold"
                          >
                            {isRtl ? 'فتح ملف الأدلة' : 'Open Evidence'}
                          </button>
                        )}
                      </div>
                    );
                  })}
                </div>
              )}
            </div>
          ) : (
            <p className="text-xs text-zu-text-muted">{isRtl ? 'لا توجد بيانات أدلة.' : 'No evidence data.'}</p>
          )}
        </div>
      )}

      {/* Cross-Entity Reports Panel */}
      {activeView === 'reports' && (
        <div className="bg-white rounded-xl border border-zu-border p-5 shadow-xs space-y-4" data-testid="qm-cross-reports-panel">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <h3 className="text-sm font-bold text-zu-text">
              {isRtl ? 'تقارير التدقيق على مستوى الجامعة والجهات' : 'University & Entity-Specific Audit Reports'}
            </h3>
            <select
              value={panelUnitFilter}
              onChange={(e) => setPanelUnitFilter(e.target.value)}
              className="p-2 rounded-lg border border-zu-border bg-white text-xs"
            >
              <option value="">{isRtl ? 'جميع الجهات' : 'All Entities'}</option>
              {(overview?.entities ?? []).map((e) => (
                <option key={e.unitId} value={e.unitId}>
                  {isRtl ? e.nameAr : e.nameEn} ({e.code})
                </option>
              ))}
            </select>
          </div>

          {panelLoading ? (
            <p className="text-xs text-zu-text-muted">{isRtl ? 'جاري التحميل...' : 'Loading reports...'}</p>
          ) : reports.length === 0 ? (
            <p className="text-xs text-zu-text-muted">{isRtl ? 'لا توجد تقارير مطابقة.' : 'No matching reports.'}</p>
          ) : (
            <div className="space-y-2">
              {reports.map((r) => {
                const matchedAudit = findAuditForAction(r.auditId);
                return (
                  <div key={r.auditId} className="p-3 rounded-lg border border-zu-border flex flex-wrap items-center justify-between gap-3 text-xs">
                    <div>
                      <div className="flex items-center gap-2">
                        <span className="font-mono text-[10px] px-1.5 py-0.5 rounded bg-slate-100">{r.unitCode}</span>
                        <span className="font-bold">{isRtl ? r.unitNameAr : r.unitNameEn}</span>
                        <span className="text-zu-text-muted">{r.standardCode}</span>
                        <span className={`px-2 py-0.5 rounded font-bold ${r.isFinalized ? 'bg-emerald-100 text-emerald-800' : 'bg-blue-50 text-blue-700'}`}>
                          {r.isFinalized ? (isRtl ? 'معتمد نهائياً' : 'Finalized') : r.auditStatus}
                        </span>
                      </div>
                      <p className="text-[11px] text-zu-text-muted mt-1">
                        {isRtl ? `الملاحظات المفتوحة: ${r.openFindingsCount} · الأدلة: ${r.evidenceCount}` : `Open Findings: ${r.openFindingsCount} · Evidence: ${r.evidenceCount}`}
                      </p>
                    </div>
                    {matchedAudit && (
                      <button
                        type="button"
                        onClick={() => onOpenReport(matchedAudit)}
                        className="px-3 py-1.5 rounded-lg bg-zu-primary text-white font-semibold"
                      >
                        {isRtl ? 'عرض التقرير' : 'Open Report'}
                      </button>
                    )}
                  </div>
                );
              })}
            </div>
          )}
        </div>
      )}
    </div>
  );
};
