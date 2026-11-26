import React from 'react';
import type { AuditItem, OrganizationalUnit, IsoStandard } from '../../types/api';
import { Plus, Filter, RotateCcw, RefreshCw, ClipboardList, ClipboardCheck, Users, CheckCircle2, FolderArchive, FolderPlus, ArrowRightCircle, Sparkles, Printer, ListChecks, AlertOctagon, Lock } from 'lucide-react';
import { getV1NextTransition } from './AuditTransitionModal';
import { isOperationalEntityUnit } from '../../entities/entityExperiences';

interface QualityManagerAuditListProps {
  audits: AuditItem[];
  loading: boolean;
  units: OrganizationalUnit[];
  standards: IsoStandard[];
  filterUnitId: string;
  filterStandardId: string;
  filterStatus: string;
  hasActiveFilters: boolean;
  onUnitFilterChange: (unitId: string) => void;
  onStandardFilterChange: (standardId: string) => void;
  onStatusFilterChange: (status: string) => void;
  onResetFilters: () => void;
  onOpenScheduleModal: () => void;
  onOpenDetails?: (auditId: string) => void;
  loadingAuditId?: string | null;
  onOpenAuditDetails: (auditId: string) => void;
  onPromoteAudit?: (audit: AuditItem) => void;
  onStartEvidenceCollection?: (audit: AuditItem) => void;
  onOpenScope?: (audit: AuditItem) => void;
  onOpenChecklist?: (audit: AuditItem) => void;
  onOpenFindings?: (audit: AuditItem) => void;
  onOpenEvidenceWorkspace?: (audit: AuditItem) => void;
  onV1Transition?: (audit: AuditItem) => void;
  onOpenAiReview?: (audit: AuditItem) => void;
  onOpenReport?: (audit: AuditItem) => void;
  isQualityManager: boolean;
  getStatusBadge: (status: string) => { label: string; bg: string };
  isRtl: boolean;
}

export const QualityManagerAuditList: React.FC<QualityManagerAuditListProps> = ({
  audits,
  loading,
  units,
  standards,
  filterUnitId,
  filterStandardId,
  filterStatus,
  hasActiveFilters,
  onUnitFilterChange,
  onStandardFilterChange,
  onStatusFilterChange,
  onResetFilters,
  onOpenScheduleModal,
  onOpenDetails,
  loadingAuditId,
  onOpenAuditDetails,
  onPromoteAudit,
  onStartEvidenceCollection,
  onOpenScope,
  onOpenChecklist,
  onOpenFindings,
  onOpenEvidenceWorkspace,
  onV1Transition,
  onOpenAiReview,
  onOpenReport,
  isQualityManager,
  getStatusBadge,
  isRtl,
}) => {
  return (
    <div className="space-y-6">
      {/* 1. Header Bar */}
      <div className="flex items-center justify-between">
        <div>
          <h2 className="text-lg font-bold text-zu-text">
            {isRtl ? 'إدارة وجدولة عمليات التدقيق الإداري' : 'Administrative Audit Scheduling & Lifecycle'}
          </h2>
          <p className="text-xs text-zu-text-muted">
            {isRtl
              ? 'جدولة عمليات التدقيق للوحدات التنظيمية، وتعيين المدققين، وتتبع مسار الحالات وسجل الانتقالات'
              : 'Schedule administrative audits, assign lead auditors, track lifecycle states and transition logs'}
          </p>
        </div>

        {isQualityManager && (
          <button
            onClick={onOpenScheduleModal}
            className="flex items-center gap-1.5 px-4 py-2 rounded-lg bg-zu-primary text-white text-xs font-semibold hover:bg-zu-primary-dark transition-colors shadow-xs"
          >
            <Plus className="w-4 h-4" />
            <span>{isRtl ? 'جدولة تدقيق إداري جديد' : 'Schedule New Audit'}</span>
          </button>
        )}
      </div>

      {/* 2. Server-Side Multi-Unit & Multi-Criteria Filter Bar */}
      <div className="bg-white rounded-xl border border-zu-border p-4 shadow-xs">
        <div className="flex flex-col md:flex-row items-stretch md:items-center justify-between gap-3">
          <div className="flex flex-wrap items-center gap-3 flex-1 text-xs">
            <div className="flex items-center gap-1.5 text-zu-text-muted font-bold">
              <Filter className="w-3.5 h-3.5 text-zu-primary" />
              <span>{isRtl ? 'تصفية العمليات:' : 'Filter Audits:'}</span>
            </div>

            {/* Filter by Organizational Unit */}
            <div className="min-w-44">
              <select
                value={filterUnitId}
                onChange={e => onUnitFilterChange(e.target.value)}
                className="w-full p-2 rounded-lg border border-zu-border bg-white text-xs font-medium focus:outline-zu-primary"
              >
                <option value="">{isRtl ? '— جميع الوحدات التنظيمية —' : '— All Units —'}</option>
                {units.map(u => (
                  <option key={u.id} value={u.id}>
                    {u.nameAr} ({u.code})
                  </option>
                ))}
              </select>
            </div>

            {/* Filter by ISO Standard */}
            <div className="min-w-44">
              <select
                value={filterStandardId}
                onChange={e => onStandardFilterChange(e.target.value)}
                className="w-full p-2 rounded-lg border border-zu-border bg-white text-xs font-medium focus:outline-zu-primary"
              >
                <option value="">{isRtl ? '— جميع المعايير المرجعية —' : '— All Standards —'}</option>
                {standards.map(s => (
                  <option key={s.id} value={s.id}>
                    {s.code}
                  </option>
                ))}
              </select>
            </div>

            {/* Filter by Lifecycle Status */}
            <div className="min-w-36">
              <select
                value={filterStatus}
                onChange={e => onStatusFilterChange(e.target.value)}
                className="w-full p-2 rounded-lg border border-zu-border bg-white text-xs font-medium focus:outline-zu-primary"
              >
                <option value="">{isRtl ? '— جميع الحالات —' : '— All Statuses —'}</option>
                <option value="Draft">{isRtl ? 'مسودة (Draft)' : 'Draft'}</option>
                <option value="Ready">{isRtl ? 'جاهز للبدء (Ready)' : 'Ready'}</option>
                <option value="EvidenceCollection">{isRtl ? 'جمع الأدلة' : 'Evidence Collection'}</option>
                <option value="Assessment">{isRtl ? 'التقييم الميداني' : 'Assessment'}</option>
                <option value="QualityReview">{isRtl ? 'مراجعة الجودة' : 'Quality Review'}</option>
                <option value="CapPlanRequired">{isRtl ? 'خطة تصحيحية' : 'CAP Plan Required'}</option>
                <option value="CorrectiveActions">{isRtl ? 'إجراءات تصحيحية' : 'Corrective Actions'}</option>
                <option value="ReadyForClosure">{isRtl ? 'جاهز للإغلاق' : 'Ready For Closure'}</option>
                <option value="Closed">{isRtl ? 'مغلق ومعتمد' : 'Closed'}</option>
              </select>
            </div>

            {/* Reset Filters Button */}
            {hasActiveFilters && (
              <button
                onClick={onResetFilters}
                className="flex items-center gap-1 px-3 py-2 rounded-lg border border-zu-border bg-zu-subtle text-zu-text hover:bg-slate-200 text-xs font-medium transition-colors"
                title={isRtl ? 'إعادة ضبط خيارات التصفية' : 'Reset Filters'}
              >
                <RotateCcw className="w-3.5 h-3.5" />
                <span>{isRtl ? 'إعادة ضبط' : 'Reset'}</span>
              </button>
            )}
          </div>

          {/* Server Response Count Pill */}
          <div className="flex items-center gap-2 self-end md:self-center">
            <span className="text-[11px] font-bold text-zu-text-muted bg-slate-100 px-2.5 py-1 rounded-md border border-slate-200">
              {loading ? (
                <span className="flex items-center gap-1 text-zu-primary">
                  <RefreshCw className="w-3 h-3 animate-spin" />
                  {isRtl ? 'جاري الفلترة من الخادم...' : 'Filtering from server...'}
                </span>
              ) : (
                <span>
                  {isRtl ? `النتائج المسترجعة: ${audits.length} عملية` : `Server Results: ${audits.length}`}
                </span>
              )}
            </span>
          </div>
        </div>
      </div>

      {/* 3. Main Audits Table / Empty State / Loading State */}
      {loading ? (
        <div className="bg-white rounded-xl border border-zu-border p-12 text-center">
          <RefreshCw className="w-8 h-8 text-zu-primary animate-spin mx-auto mb-2" />
          <p className="text-xs text-zu-text-muted">
            {isRtl ? 'جاري استرجاع البيانات المصفاة من قاعدة البيانات...' : 'Querying PostgreSQL records...'}
          </p>
        </div>
      ) : audits.length === 0 ? (
        <div className="bg-white rounded-xl border border-zu-border p-12 text-center">
          <ClipboardList className="w-12 h-12 text-zu-text-muted mx-auto mb-3" />
          <h3 className="text-base font-bold text-zu-text mb-1">
            {hasActiveFilters
              ? isRtl
                ? 'لا توجد عمليات تدقيق مطابقة لمعايير التصفية المختارة'
                : 'No audits match the selected filter criteria'
              : isRtl
              ? 'لم يتم تسجيل أي عمليات تدقيق حتى الآن'
              : 'No audits registered yet'}
          </h3>
          <p className="text-xs text-zu-text-muted max-w-md mx-auto mb-4">
            {hasActiveFilters
              ? isRtl
                ? 'حاول تعديل خيارات التصفية أو إلغاء تحديدها لعرض كافة العمليات.'
                : 'Try adjusting or resetting your filter criteria to view all audits.'
              : isRtl
              ? 'قاعدة البيانات نقية ومطابقة لتعليمات التدقيق الداخلي لجامعة الزرقاء. يمكنك إنشاء أول عملية تدقيق الآن.'
              : 'Clean database adhering strictly to Zarqa University internal audit policy. Create the first audit now.'}
          </p>
          {hasActiveFilters ? (
            <button
              onClick={onResetFilters}
              className="inline-flex items-center gap-1.5 px-4 py-2 rounded-lg bg-zu-primary text-white text-xs font-semibold hover:bg-zu-primary-dark transition-colors shadow-xs"
            >
              <RotateCcw className="w-3.5 h-3.5" />
              <span>{isRtl ? 'إلغاء التصفية وعرض الكل' : 'Clear Filters & Show All'}</span>
            </button>
          ) : isQualityManager ? (
            <button
              onClick={onOpenScheduleModal}
              className="inline-flex items-center gap-1.5 px-4 py-2 rounded-lg bg-zu-primary text-white text-xs font-semibold hover:bg-zu-primary-dark transition-colors shadow-xs"
            >
              <Plus className="w-3.5 h-3.5" />
              <span>{isRtl ? 'جدولة تدقيق جديد' : 'Schedule Audit'}</span>
            </button>
          ) : null}
        </div>
      ) : (
        <div className="bg-white rounded-xl border border-zu-border shadow-xs overflow-hidden">
          <div className="overflow-x-auto">
            <table className="w-full text-xs text-right border-collapse">
              <thead>
                <tr className="bg-zu-subtle border-b border-zu-border text-zu-text-muted">
                  <th className="p-3.5 font-semibold">{isRtl ? 'رقم التدقيق المرجعي' : 'Audit Reference'}</th>
                  <th className="p-3.5 font-semibold">{isRtl ? 'رمز الوحدة والاسم' : 'Unit Code & Name'}</th>
                  <th className="p-3.5 font-semibold">{isRtl ? 'دورة التدقيق' : 'Audit Cycle'}</th>
                  <th className="p-3.5 font-semibold">{isRtl ? 'المعيار المرجعي' : 'ISO Standard'}</th>
                  <th className="p-3.5 font-semibold">{isRtl ? 'الحالة الحالية' : 'Current Status'}</th>
                  <th className="p-3.5 font-semibold">{isRtl ? 'المدقق الرئيس' : 'Lead Auditor'}</th>
                  <th className="p-3.5 font-semibold">{isRtl ? 'الفترة المجدولة' : 'Scheduled Range'}</th>
                  <th className="p-3.5 font-semibold">{isRtl ? 'تاريخ الإنشاء' : 'Created'}</th>
                  <th className="p-3.5 font-semibold text-center">{isRtl ? 'الإجراءات' : 'Actions'}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-zu-border">
                {audits.map(a => {
                  const badge = getStatusBadge(a.currentStatus);
                  return (
                    <tr key={a.id} data-audit-id={a.id} className="hover:bg-zu-subtle/40 transition-colors">
                      {/* 1. Audit Reference */}
                      <td className="p-3.5">
                        <span
                          className="font-mono text-[11px] font-semibold text-zu-text bg-slate-100 hover:bg-slate-200 px-2 py-0.5 rounded border border-slate-200 block truncate max-w-[140px] select-all cursor-help"
                          title={a.id}
                          dir="ltr"
                        >
                          {a.id}
                        </span>
                      </td>

                      {/* 2. Unit Code & Name */}
                      <td className="p-3.5">
                        <span className="font-bold text-zu-text block">
                          {isRtl ? a.organizationalUnitNameAr : a.organizationalUnitNameEn}
                        </span>
                        <div className="flex items-center gap-1.5 mt-0.5 flex-wrap">
                          <span className="font-mono text-[10px] text-zu-text-muted" dir="ltr">
                            {a.organizationalUnitCode}
                          </span>
                          {!isOperationalEntityUnit(a.organizationalUnitCode) && (
                            <span className="inline-flex items-center gap-0.5 px-1.5 py-0.5 rounded text-[9px] font-semibold bg-slate-100 text-slate-700 border border-slate-200">
                              <Lock className="w-2.5 h-2.5" />
                              {isRtl ? 'للعرض فقط' : 'Read-Only'}
                            </span>
                          )}
                        </div>
                      </td>

                      {/* 3. Audit Cycle */}
                      <td className="p-3.5">
                        {a.auditCycleCode ? (
                          <span
                            className="font-mono text-[10px] font-bold text-blue-800 bg-blue-50 px-2 py-0.5 rounded border border-blue-200 inline-block"
                            dir="ltr"
                          >
                            {a.auditCycleCode}
                          </span>
                        ) : (
                          <span className="text-zu-text-muted/60 italic text-[11px]">
                            {isRtl ? 'غير محدد' : 'Unspecified'}
                          </span>
                        )}
                      </td>

                      {/* 4. ISO Standard */}
                      <td className="p-3.5">
                        <span className="font-bold text-zu-primary font-mono text-[11px]" dir="ltr">
                          {a.standardCode}
                        </span>
                        <span className="text-[10px] text-zu-text-muted block">
                          {a.standardTitleAr}
                        </span>
                      </td>

                      {/* 5. Current Status */}
                      <td className="p-3.5">
                        <span className={`px-2.5 py-0.5 rounded-full text-[10px] font-semibold border ${badge.bg}`}>
                          {badge.label}
                        </span>
                      </td>

                      {/* 6. Lead Auditor */}
                      <td className="p-3.5">
                        {a.leadAuditorNameAr ? (
                          <div className="flex items-center gap-1.5 font-medium text-zu-text">
                            <Users className="w-3.5 h-3.5 text-zu-text-muted" />
                            <span>{a.leadAuditorNameAr}</span>
                          </div>
                        ) : (
                          <span className="text-zu-text-muted/60 italic">
                            {isRtl ? 'غير محدد' : 'Unassigned'}
                          </span>
                        )}
                      </td>

                      {/* 7. Scheduled Range */}
                      <td className="p-3.5 font-mono text-[10px] text-zu-text-muted" dir="ltr">
                        {a.startDate} → {a.endDate}
                      </td>

                      {/* 8. Created */}
                      <td className="p-3.5 text-zu-text-muted text-[11px]">
                        {new Date(a.createdAtUtc).toLocaleDateString(isRtl ? 'ar-JO' : 'en-US')}
                      </td>

                      {/* 9. Actions */}
                      <td className="p-3.5 text-center">
                        <div className="flex items-center justify-center gap-1.5">
                          {/* T-01: Promote to Ready button: appears ONLY for Quality Manager and when currentStatus === 'Draft' */}
                          {isQualityManager && a.currentStatus === 'Draft' && onPromoteAudit && (
                            <button
                              onClick={() => onPromoteAudit(a)}
                              className="px-2.5 py-1.5 rounded-lg border border-emerald-300 bg-emerald-50 hover:bg-emerald-100 text-emerald-800 text-xs font-semibold shadow-xs transition-colors flex items-center gap-1"
                              title={isRtl ? 'اعتماد جاهزية التدقيق (T-01: مسودة ➔ جاهز للبدء)' : 'Promote Audit to Ready (T-01)'}
                            >
                              <CheckCircle2 className="w-3.5 h-3.5 text-emerald-600" />
                              <span>{isRtl ? 'اعتماد الجاهزية' : 'Promote'}</span>
                            </button>
                          )}
                          {/* T-02: Start Evidence Collection button: appears ONLY for Quality Manager and when currentStatus === 'Ready' */}
                          {isQualityManager && a.currentStatus === 'Ready' && onStartEvidenceCollection && (
                            <button
                              onClick={() => onStartEvidenceCollection(a)}
                              className="px-2.5 py-1.5 rounded-lg border border-blue-300 bg-blue-50 hover:bg-blue-100 text-blue-800 text-xs font-semibold shadow-xs transition-colors flex items-center gap-1"
                              title={isRtl ? 'بدء جمع الأدلة الميدانية (T-02: جاهز للبدء ➔ جمع الأدلة)' : 'Start Evidence Collection (T-02)'}
                            >
                              <FolderPlus className="w-3.5 h-3.5 text-blue-600" />
                              <span>{isRtl ? 'بدء جمع الأدلة' : 'Start Collection'}</span>
                            </button>
                          )}
                          {/* Operational Transitions (T-03, T-04, T-07, T-10) for Quality Manager on operational V2 entities */}
                          {isQualityManager &&
                            isOperationalEntityUnit(a.organizationalUnitCode) &&
                            onV1Transition &&
                            (() => {
                              const nextMeta = getV1NextTransition(a.currentStatus);
                              if (!nextMeta) return null;
                              return (
                                <button
                                  onClick={() => onV1Transition(a)}
                                  className="px-2.5 py-1.5 rounded-lg border border-violet-300 bg-violet-50 hover:bg-violet-100 text-violet-800 text-xs font-semibold shadow-xs transition-colors flex items-center gap-1"
                                  title={isRtl ? nextMeta.labelAr : nextMeta.labelEn}
                                >
                                  <ArrowRightCircle className="w-3.5 h-3.5 text-violet-600" />
                                  <span>{nextMeta.code}</span>
                                </button>
                              );
                            })()}
                          {/* AI Advisory Review */}
                          {isQualityManager && isOperationalEntityUnit(a.organizationalUnitCode) && onOpenAiReview && (
                            <button
                              onClick={() => onOpenAiReview(a)}
                              className="px-2.5 py-1.5 rounded-lg border border-indigo-300 bg-indigo-50 hover:bg-indigo-100 text-indigo-800 text-xs font-semibold shadow-xs transition-colors flex items-center gap-1"
                              title={isRtl ? 'المساعد الذكي (استشاري) ومراجعة مدير الجودة' : 'AI Advisory & QM Review'}
                            >
                              <Sparkles className="w-3.5 h-3.5 text-indigo-600" />
                              <span>{isRtl ? 'AI استشاري' : 'AI Review'}</span>
                            </button>
                          )}
                          {/* Audit Scope & Applicability Snapshot */}
                          {isQualityManager && isOperationalEntityUnit(a.organizationalUnitCode) && onOpenScope && (
                            <button
                              onClick={() => onOpenScope(a)}
                              className="px-2.5 py-1.5 rounded-lg border border-cyan-300 bg-cyan-50 hover:bg-cyan-100 text-cyan-800 text-xs font-semibold shadow-xs transition-colors flex items-center gap-1"
                              title={isRtl ? 'تحديد واعتماد نطاق التطبيق (Applicability & Snapshot)' : 'Audit Scope & Applicability Snapshot'}
                            >
                              <ListChecks className="w-3.5 h-3.5 text-cyan-600" />
                              <span>{isRtl ? 'النطاق' : 'Scope'}</span>
                            </button>
                          )}
                          {/* Official University Internal Audit Checklist */}
                          {isQualityManager && isOperationalEntityUnit(a.organizationalUnitCode) && onOpenChecklist && (
                            <button
                              onClick={() => onOpenChecklist(a)}
                              className="px-2.5 py-1.5 rounded-lg border border-violet-300 bg-violet-50 hover:bg-violet-100 text-violet-900 text-xs font-semibold shadow-xs transition-colors flex items-center gap-1"
                              title={isRtl ? 'قائمة التحقق المؤسسية المعتمدة (13 مجالاً / 31 سؤالاً)' : 'Official University Checklist (13 Domains / 31 Questions)'}
                            >
                              <ClipboardCheck className="w-3.5 h-3.5 text-violet-700" />
                              <span>{isRtl ? 'قائمة التحقق' : 'Checklist'}</span>
                            </button>
                          )}
                          {/* Audit Findings & CAP Event Ledger */}
                          {isQualityManager && isOperationalEntityUnit(a.organizationalUnitCode) && onOpenFindings && (
                            <button
                              onClick={() => onOpenFindings(a)}
                              className="px-2.5 py-1.5 rounded-lg border border-orange-300 bg-orange-50 hover:bg-orange-100 text-orange-800 text-xs font-semibold shadow-xs transition-colors flex items-center gap-1"
                              title={isRtl ? 'الملاحظات وخطط الإجراءات التصحيحية (Findings & CAP)' : 'Findings & Corrective Actions (CAP)'}
                            >
                              <AlertOctagon className="w-3.5 h-3.5 text-orange-600" />
                              <span>{isRtl ? 'الملاحظات و CAP' : 'Findings/CAP'}</span>
                            </button>
                          )}
                          {/* Official Audit Report & Print PDF */}
                          {isQualityManager && onOpenReport && (
                            <button
                              onClick={() => onOpenReport(a)}
                              className="px-2.5 py-1.5 rounded-lg border border-teal-300 bg-teal-50 hover:bg-teal-100 text-teal-800 text-xs font-semibold shadow-xs transition-colors flex items-center gap-1"
                              title={isRtl ? 'التقرير الرسمي الموحد والطباعة' : 'Official Audit Report & Print PDF'}
                            >
                              <Printer className="w-3.5 h-3.5 text-teal-600" />
                              <span>{isRtl ? 'التقرير' : 'Report'}</span>
                            </button>
                          )}
                          {/* Evidence Workspace Action: Available to ALL authorized roles (Quality Manager, Lead Auditor, Quality Officer) */}
                          {onOpenEvidenceWorkspace && (
                            <button
                              onClick={() => onOpenEvidenceWorkspace(a)}
                              className="px-2.5 py-1.5 rounded-lg border border-amber-300 bg-amber-50 hover:bg-amber-100 text-amber-800 text-xs font-semibold shadow-xs transition-colors flex items-center gap-1"
                              title={isRtl ? 'فتح ساحة الأدلة التدقيقية' : 'Open Evidence Workspace'}
                            >
                              <FolderArchive className="w-3.5 h-3.5 text-amber-600" />
                              <span>{isRtl ? 'الأدلة' : 'Evidence'}</span>
                            </button>
                          )}
                          {onOpenDetails && (
                            <button
                              onClick={() => onOpenDetails(a.id)}
                              disabled={Boolean(loadingAuditId)}
                              className="px-2.5 py-1.5 rounded-lg border border-zu-primary/30 bg-blue-50 hover:bg-blue-100 text-zu-primary text-xs font-semibold shadow-xs transition-colors disabled:opacity-50 disabled:cursor-not-allowed flex items-center gap-1.5"
                            >
                              {loadingAuditId === a.id ? (
                                <>
                                  <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                                  <span>{isRtl ? 'جاري التحميل...' : 'Loading...'}</span>
                                </>
                              ) : (
                                <span>{isRtl ? 'التفاصيل' : 'Details'}</span>
                              )}
                            </button>
                          )}
                          <button
                            onClick={() => onOpenAuditDetails(a.id)}
                            className="px-2.5 py-1.5 rounded-lg border border-zu-border bg-white hover:bg-zu-subtle text-zu-text text-xs font-semibold shadow-xs transition-colors"
                          >
                            {isRtl ? 'عرض سجل الحالة' : 'Transitions'}
                          </button>
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </div>
  );
};

