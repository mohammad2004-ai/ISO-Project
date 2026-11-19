import React, { useState } from 'react';
import type { AuditDetail } from '../../types/api';
import { getV1NextTransition } from './AuditTransitionModal';
import {
  X,
  Copy,
  Check,
  Building2,
  Calendar,
  ShieldCheck,
  UserCheck,
  Mail,
  Award,
  Hash,
  Layers,
  BookOpen,
  FolderArchive,
  ArrowRightCircle
} from 'lucide-react';

interface QualityManagerAuditDetailsProps {
  audit: AuditDetail | null;
  isOpen: boolean;
  onClose: () => void;
  onOpenEvidenceWorkspace?: (audit: AuditDetail) => void;
  onOpenWorkflowTransition?: (audit: AuditDetail) => void;
  isQualityManager?: boolean;
  getStatusBadge: (status: string) => { label: string; bg: string };
  isRtl: boolean;
}

export const QualityManagerAuditDetails: React.FC<QualityManagerAuditDetailsProps> = ({
  audit,
  isOpen,
  onClose,
  onOpenEvidenceWorkspace,
  onOpenWorkflowTransition,
  isQualityManager = false,
  getStatusBadge,
  isRtl,
}) => {
  const [copied, setCopied] = useState<boolean>(false);

  if (!isOpen || !audit) return null;

  const nextTransition = isQualityManager ? getV1NextTransition(audit.currentStatus) : null;

  const handleCopyId = () => {
    if (audit?.id) {
      navigator.clipboard.writeText(audit.id);
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
    }
  };

  const statusBadge = getStatusBadge(audit.currentStatus);

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/40 backdrop-blur-xs flex items-center justify-center p-4">
      <div className="bg-white rounded-xl shadow-2xl border border-zu-border w-full max-w-2xl overflow-hidden animate-in fade-in zoom-in-95 duration-150 flex flex-col max-h-[90vh]">
        {/* Modal Header */}
        <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex items-center justify-between">
          <div className="flex items-center gap-2">
            <div className="p-2 bg-blue-100 rounded-lg text-zu-primary">
              <ShieldCheck className="w-5 h-5" />
            </div>
            <div>
              <h3 className="text-sm font-bold text-zu-text">
                {isRtl ? 'تفاصيل عملية التدقيق الإداري' : 'Administrative Audit Details'}
              </h3>
              <p className="text-xs text-zu-text-muted">
                {isRtl ? audit.organizationalUnitNameAr : audit.organizationalUnitNameEn} — {audit.standardCode}
              </p>
            </div>
          </div>

          <button
            onClick={onClose}
            className="text-zu-text-muted hover:text-zu-text p-1.5 rounded-lg hover:bg-slate-100 transition-colors"
            title={isRtl ? 'إغلاق' : 'Close'}
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        {/* Modal Scrollable Body */}
        <div className="p-6 overflow-y-auto flex-1 space-y-5 text-xs">
          {/* Section 1: Audit Identification */}
          <div className="p-4 rounded-xl border border-zu-border bg-slate-50/70 space-y-3">
            <div className="flex items-center gap-2 text-zu-primary font-bold text-xs border-b border-zu-border/60 pb-2">
              <Hash className="w-4 h-4" />
              <span>{isRtl ? 'هوية التدقيق المرجعية' : 'Audit Identification'}</span>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5 pt-1">
              {/* Full Audit Reference ID with Copy Button */}
              <div>
                <span className="text-zu-text-muted block text-[10px] mb-1">
                  {isRtl ? 'رقم التدقيق المرجعي (ID):' : 'Audit Reference (ID):'}
                </span>
                <div className="flex items-center gap-1.5 bg-white p-1.5 rounded-lg border border-slate-200">
                  <span className="font-mono text-[11px] text-zu-text font-semibold flex-1 truncate select-all" dir="ltr">
                    {audit.id}
                  </span>
                  <button
                    onClick={handleCopyId}
                    className="p-1 text-slate-500 hover:text-zu-primary rounded hover:bg-slate-100 transition-colors"
                    title={isRtl ? 'نسخ المعرف الكامل' : 'Copy Full ID'}
                  >
                    {copied ? <Check className="w-3.5 h-3.5 text-status-success" /> : <Copy className="w-3.5 h-3.5" />}
                  </button>
                </div>
              </div>

              {/* Audit Cycle */}
              <div>
                <span className="text-zu-text-muted block text-[10px] mb-1">
                  {isRtl ? 'دورة التدقيق:' : 'Audit Cycle:'}
                </span>
                <div className="pt-1">
                  {audit.auditCycleCode ? (
                    <span className="inline-flex items-center gap-1 font-mono text-[11px] font-bold text-blue-800 bg-blue-50 px-2.5 py-1 rounded-md border border-blue-200" dir="ltr">
                      <Layers className="w-3 h-3 text-blue-600" />
                      {audit.auditCycleCode}
                    </span>
                  ) : (
                    <span className="text-zu-text-muted/60 italic text-[11px]">
                      {isRtl ? 'غير محدد' : 'Unspecified'}
                    </span>
                  )}
                </div>
              </div>

              {/* Created At */}
              <div className="sm:col-span-2">
                <span className="text-zu-text-muted block text-[10px]">
                  {isRtl ? 'تاريخ التوثيق والإنشاء:' : 'Created At:'}
                </span>
                <span className="text-zu-text font-medium text-[11px]">
                  {new Date(audit.createdAtUtc).toLocaleString(isRtl ? 'ar-JO' : 'en-US')}
                </span>
              </div>
            </div>
          </div>

          {/* Section 2: Organizational Information */}
          <div className="p-4 rounded-xl border border-zu-border bg-white shadow-xs space-y-3">
            <div className="flex items-center gap-2 text-zu-primary font-bold text-xs border-b border-zu-border/60 pb-2">
              <Building2 className="w-4 h-4" />
              <span>{isRtl ? 'المعلومات التنظيمية للوحدة' : 'Organizational Information'}</span>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-3 gap-3.5 pt-1">
              <div>
                <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'اسم الوحدة التنظيمية:' : 'Unit Name:'}</span>
                <span className="font-bold text-zu-text text-[11px] block mt-0.5">
                  {isRtl ? audit.organizationalUnitNameAr : audit.organizationalUnitNameEn}
                </span>
              </div>

              <div>
                <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'رمز الوحدة:' : 'Unit Code:'}</span>
                <span className="font-mono text-zu-text font-bold text-[11px] block mt-0.5" dir="ltr">
                  {audit.organizationalUnitCode}
                </span>
              </div>

              <div>
                <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'تصنيف الوحدة:' : 'Unit Type:'}</span>
                <span className="inline-block px-2 py-0.5 rounded bg-slate-100 text-slate-700 font-semibold text-[10px] mt-0.5">
                  {audit.unitType}
                </span>
              </div>
            </div>
          </div>

          {/* Section 3: Audit Schedule */}
          <div className="p-4 rounded-xl border border-zu-border bg-white shadow-xs space-y-3">
            <div className="flex items-center gap-2 text-zu-primary font-bold text-xs border-b border-zu-border/60 pb-2">
              <Calendar className="w-4 h-4" />
              <span>{isRtl ? 'الجدول الزمني للتدقيق' : 'Audit Schedule'}</span>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5 pt-1">
              <div>
                <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'تاريخ البدء المعتمد:' : 'Start Date:'}</span>
                <span className="font-mono text-[11px] font-bold text-zu-text block mt-0.5" dir="ltr">
                  {audit.startDate}
                </span>
              </div>

              <div>
                <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'تاريخ الانتهاء المعتمد:' : 'End Date:'}</span>
                <span className="font-mono text-[11px] font-bold text-zu-text block mt-0.5" dir="ltr">
                  {audit.endDate}
                </span>
              </div>
            </div>
          </div>

          {/* Section 4: Status & Accountability */}
          <div className="p-4 rounded-xl border border-zu-border bg-white shadow-xs space-y-3">
            <div className="flex items-center gap-2 text-zu-primary font-bold text-xs border-b border-zu-border/60 pb-2">
              <UserCheck className="w-4 h-4" />
              <span>{isRtl ? 'الحالة الحالية والمسؤوليات' : 'Status & Accountability'}</span>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-3 gap-3.5 pt-1">
              {/* Current Status */}
              <div>
                <span className="text-zu-text-muted block text-[10px] mb-1">{isRtl ? 'الحالة الحالية:' : 'Current Status:'}</span>
                <span className={`inline-block px-2.5 py-0.5 rounded-full text-[10px] font-semibold border ${statusBadge.bg}`}>
                  {statusBadge.label}
                </span>
              </div>

              {/* Lead Auditor Name */}
              <div>
                <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'المدقق الرئيس:' : 'Lead Auditor:'}</span>
                <span className="font-bold text-zu-text text-[11px] block mt-0.5">
                  {audit.leadAuditorNameAr || (isRtl ? 'غير محدد' : 'Unassigned')}
                </span>
              </div>

              {/* Lead Auditor Email */}
              <div>
                <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'البريد الإلكتروني:' : 'Auditor Email:'}</span>
                {audit.leadAuditorEmail ? (
                  <span className="font-mono text-[10px] text-zu-text flex items-center gap-1 mt-0.5" dir="ltr">
                    <Mail className="w-3 h-3 text-slate-400" />
                    {audit.leadAuditorEmail}
                  </span>
                ) : (
                  <span className="text-zu-text-muted/60 italic text-[11px]">—</span>
                )}
              </div>
            </div>
          </div>

          {/* Section 5: Reference Standard */}
          <div className="p-4 rounded-xl border border-zu-border bg-white shadow-xs space-y-3">
            <div className="flex items-center gap-2 text-zu-primary font-bold text-xs border-b border-zu-border/60 pb-2">
              <BookOpen className="w-4 h-4" />
              <span>{isRtl ? 'المعيار والمواصفة المرجعية' : 'Reference Standard'}</span>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5 pt-1">
              <div>
                <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'كود المعيار:' : 'Standard Code:'}</span>
                <span className="font-mono text-zu-primary font-bold text-xs block mt-0.5" dir="ltr">
                  {audit.standardCode}
                </span>
              </div>

              <div>
                <span className="text-zu-text-muted block text-[10px]">{isRtl ? 'العنوان الرسمي للمواصفة:' : 'Standard Title:'}</span>
                <span className="font-medium text-zu-text text-[11px] block mt-0.5">
                  {audit.standardTitleAr}
                </span>
              </div>
            </div>
          </div>

          {/* Section 6: Closure & Compliance — Visible ONLY when CurrentStatus = 'Closed' */}
          {audit.currentStatus === 'Closed' && (
            <div className="p-4 rounded-xl border border-status-success/30 bg-emerald-50/50 space-y-3">
              <div className="flex items-center gap-2 text-emerald-800 font-bold text-xs border-b border-emerald-200/60 pb-2">
                <Award className="w-4 h-4 text-status-success" />
                <span>{isRtl ? 'نتائج الإغلاق وتقييم الامتثال النهائي' : 'Closure & Final Compliance'}</span>
              </div>

              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5 pt-1">
                <div>
                  <span className="text-emerald-900/70 block text-[10px]">{isRtl ? 'تقييم الامتثال المعتمد:' : 'Final Compliance Rating:'}</span>
                  <span className="font-bold text-emerald-950 text-xs block mt-0.5">
                    {audit.finalComplianceRating || '—'}
                  </span>
                </div>

                <div>
                  <span className="text-emerald-900/70 block text-[10px]">{isRtl ? 'تاريخ الإغلاق المعتمد:' : 'Closed At:'}</span>
                  <span className="font-medium text-emerald-950 text-[11px] block mt-0.5">
                    {audit.closedAtUtc ? new Date(audit.closedAtUtc).toLocaleString(isRtl ? 'ar-JO' : 'en-US') : '—'}
                  </span>
                </div>

                <div className="sm:col-span-2">
                  <span className="text-emerald-900/70 block text-[10px]">{isRtl ? 'الملخص التنفيذي للإغلاق:' : 'Closure Summary:'}</span>
                  <p className="text-emerald-950 text-[11px] bg-white/80 p-2.5 rounded-lg border border-emerald-200 mt-1 leading-relaxed whitespace-pre-wrap">
                    {audit.closureSummary || '—'}
                  </p>
                </div>
              </div>
            </div>
          )}
        </div>

        {/* Modal Footer */}
        <div className="p-4 border-t border-zu-border bg-zu-subtle/40 flex flex-wrap items-center justify-between gap-2">
          <div className="flex flex-wrap items-center gap-2">
            {onOpenWorkflowTransition && nextTransition && (
              <button
                type="button"
                data-testid="audit-details-transition-btn"
                onClick={() => {
                  onOpenWorkflowTransition(audit);
                  onClose();
                }}
                className="px-4 py-2 rounded-lg bg-zu-primary text-white text-xs font-semibold hover:bg-zu-primary-dark transition-colors shadow-xs flex items-center gap-1.5"
              >
                <ArrowRightCircle className="w-4 h-4" />
                <span>{isRtl ? nextTransition.labelAr : nextTransition.labelEn}</span>
              </button>
            )}
            {onOpenEvidenceWorkspace && (
              <button
                type="button"
                onClick={() => {
                  onOpenEvidenceWorkspace(audit);
                  onClose();
                }}
                className="px-4 py-2 rounded-lg bg-amber-600 text-white text-xs font-semibold hover:bg-amber-700 transition-colors shadow-xs flex items-center gap-1.5"
              >
                <FolderArchive className="w-4 h-4" />
                <span>{isRtl ? 'فتح ساحة الأدلة التدقيقية' : 'Open Evidence Workspace'}</span>
              </button>
            )}
          </div>
          <button
            type="button"
            onClick={onClose}
            className="px-5 py-2 rounded-lg bg-white border border-zu-border text-xs font-semibold text-zu-text hover:bg-zu-subtle transition-colors shadow-xs"
          >
            {isRtl ? 'إغلاق' : 'Close'}
          </button>
        </div>
      </div>
    </div>
  );
};
