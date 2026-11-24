import React, { useEffect, useState } from 'react';
import { isOperationalEntityUnit } from '../../entities/entityExperiences';
import {
  FileCheck2,
  X,
  RefreshCw,
  Printer,
  ShieldCheck,
  AlertCircle,
  Download,
  Lock,
  CheckCircle2,
  AlertTriangle,
  Plus,
  Trash2,
  ClipboardCheck,
  ChevronDown,
  ChevronUp
} from 'lucide-react';
import type {
  AuditItem,
  FinalizeOfficialReportRequest,
  OfficialAuditReportDto,
  ReportExportFormat,
  ReportExportLanguage,
  AuditChecklistWorkspaceDto
} from '../../types/api';
import {
  fetchOfficialAuditReport,
  previewOfficialAuditReportWithOverrides,
  finalizeOfficialAuditReport,
  exportOfficialAuditReport,
  fetchAuditChecklistWorkspace,
  addOfficialReportRecommendation,
  deleteOfficialReportRecommendation
} from '../../services/api';

interface AuditReportModalProps {
  isOpen: boolean;
  onClose: () => void;
  audit: AuditItem | null;
  isRtl: boolean;
  isQualityManager?: boolean;
  onUpdated?: () => Promise<void> | void;
}

export const AuditReportModal: React.FC<AuditReportModalProps> = ({
  isOpen,
  onClose,
  audit,
  isRtl,
  isQualityManager = true,
  onUpdated
}) => {
  const [report, setReport] = useState<OfficialAuditReportDto | null>(null);
  const [loading, setLoading] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [viewLang, setViewLang] = useState<ReportExportLanguage>('bilingual');
  const [exportLang, setExportLang] = useState<ReportExportLanguage>('bilingual');
  const [exporting, setExporting] = useState<string | null>(null);
  const [finalizing, setFinalizing] = useState<boolean>(false);
  const [previewing, setPreviewing] = useState<boolean>(false);
  const [checklistWs, setChecklistWs] = useState<AuditChecklistWorkspaceDto | null>(null);
  const [showAppendix, setShowAppendix] = useState<boolean>(true);

  const [recAr, setRecAr] = useState<string>('');
  const [recEn, setRecEn] = useState<string>('');
  const [recQuestionId, setRecQuestionId] = useState<string>('');
  const [recResponsibleAr, setRecResponsibleAr] = useState<string>('');
  const [recTimeline, setRecTimeline] = useState<string>('');
  const [savingRec, setSavingRec] = useState<boolean>(false);
  const [deletingRecId, setDeletingRecId] = useState<string | null>(null);

  const [overrides, setOverrides] = useState<FinalizeOfficialReportRequest>({
    auditType: 'Periodic',
    complianceLevel: 'Compliant',
    institutionalRating: '',
    riskLevel: 'Low',
    conclusionSummaryAr: '',
    conclusionSummaryEn: '',
    entityRepresentativeName: '',
    auditorNameOverride: ''
  });

  useEffect(() => {
    if (!isOpen || !audit) return;
    setLoading(true);
    setError(null);
    setNotice(null);
    Promise.all([
      fetchOfficialAuditReport(audit.id),
      fetchAuditChecklistWorkspace(audit.id).catch(() => null)
    ])
      .then(([data, ws]) => {
        setReport(data);
        setChecklistWs(ws);
        const fiveTier = ['ممتاز', 'جيد جداً', 'جيد', 'مقبول', 'ضعيف'];
        const serverTier = data.section8OverallAssessment?.institutionalRatingAr || '';
        setOverrides({
          auditType: data.section1GeneralInfo?.auditTypeCode || 'Periodic',
          complianceLevel: 'Compliant',
          institutionalRating: fiveTier.includes(serverTier) ? serverTier : '',
          riskLevel: 'Low',
          conclusionSummaryAr: data.section9Conclusion?.conclusionAr || '',
          conclusionSummaryEn: data.section9Conclusion?.conclusionEn || '',
          entityRepresentativeName: '',
          auditorNameOverride: data.section1GeneralInfo?.auditorNameAr || ''
        });
      })
      .catch(err => setError(err.message || (isRtl ? 'تعذر تحميل التقرير الرسمي.' : 'Failed to load official report.')))
      .finally(() => setLoading(false));
  }, [isOpen, audit?.id]);

  if (!isOpen || !audit) return null;

  const isFinalized = report?.reportStatus === 'Finalized';
  const isHealthCenter = isOperationalEntityUnit(audit.organizationalUnitCode);
  const showAr = viewLang === 'ar' || viewLang === 'bilingual';
  const showEn = viewLang === 'en' || viewLang === 'bilingual';

  const handlePreviewOverrides = async (e: React.FormEvent) => {
    e.preventDefault();
    setPreviewing(true);
    setError(null);
    setNotice(null);
    try {
      const updated = await previewOfficialAuditReportWithOverrides(audit.id, overrides);
      setReport(updated);
      setNotice(isRtl ? 'تم تحديث معاينة التقرير الرسمية بالمعطيات المدخلة.' : 'Report preview refreshed with overrides.');
    } catch (err: any) {
      setError(err.message || (isRtl ? 'فشل تحديث معاينة التقرير.' : 'Failed to preview report.'));
    } finally {
      setPreviewing(false);
    }
  };

  const handleFinalizeReport = async () => {
    setFinalizing(true);
    setError(null);
    setNotice(null);
    try {
      const finalized = await finalizeOfficialAuditReport(audit.id, overrides);
      setReport(finalized);
      setNotice(
        isRtl
          ? 'تم اعتماد وتثبيت التقرير الرسمي وحساب بصمة المحتوى SHA-256.'
          : 'Official audit report finalized and SHA-256 fingerprint recorded.'
      );
      if (onUpdated) await onUpdated();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر اعتماد التقرير النهائي.' : 'Failed to finalize official report.'));
    } finally {
      setFinalizing(false);
    }
  };

  const handleExport = async (format: ReportExportFormat) => {
    setExporting(format);
    setError(null);
    try {
      await exportOfficialAuditReport(audit.id, format, exportLang);
    } catch (err: any) {
      setError(err.message || (isRtl ? `فشل تصدير التقرير بصيغة ${format.toUpperCase()}.` : `Failed to export ${format}.`));
    } finally {
      setExporting(null);
    }
  };

  const handleAddRecommendation = async () => {
    if (recAr.trim().length < 5) {
      setError(isRtl ? 'نص التوصية بالعربية يجب ألا يقل عن 5 أحرف.' : 'Arabic recommendation text must be at least 5 characters.');
      return;
    }
    setSavingRec(true);
    setError(null);
    setNotice(null);
    try {
      await addOfficialReportRecommendation(audit.id, {
        recommendationAr: recAr.trim(),
        recommendationEn: recEn.trim() || undefined,
        checklistQuestionId: recQuestionId || null,
        responsibleAr: recResponsibleAr.trim() || undefined,
        timeline: recTimeline.trim() || undefined
      });
      setRecAr('');
      setRecEn('');
      setRecQuestionId('');
      setRecResponsibleAr('');
      setRecTimeline('');
      const refreshed = await previewOfficialAuditReportWithOverrides(audit.id, overrides);
      setReport(refreshed);
      setNotice(isRtl ? 'تمت إضافة التوصية المستقلة للقسم 7 بنجاح.' : 'Standalone recommendation added to Section 7.');
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر إضافة التوصية.' : 'Failed to add recommendation.'));
    } finally {
      setSavingRec(false);
    }
  };

  const handleDeleteRecommendation = async (recommendationId: string) => {
    setDeletingRecId(recommendationId);
    setError(null);
    setNotice(null);
    try {
      await deleteOfficialReportRecommendation(audit.id, recommendationId);
      const refreshed = await previewOfficialAuditReportWithOverrides(audit.id, overrides);
      setReport(refreshed);
      setNotice(isRtl ? 'تم حذف التوصية من القسم 7.' : 'Recommendation removed from Section 7.');
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر حذف التوصية.' : 'Failed to delete recommendation.'));
    } finally {
      setDeletingRecId(null);
    }
  };

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-xs flex items-center justify-center p-4" dir={isRtl ? 'rtl' : 'ltr'}>
      <div className="bg-white rounded-2xl shadow-2xl border border-zu-border w-full max-w-5xl max-h-[92vh] overflow-hidden flex flex-col">
        {/* Header */}
        <div className="p-4 border-b border-zu-border bg-zu-subtle/50 flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2.5">
            <div className="p-2 rounded-xl bg-emerald-100 text-emerald-700">
              <FileCheck2 className="w-5 h-5" />
            </div>
            <div>
              <h3 className="text-sm font-bold text-zu-text flex items-center gap-2">
                <span>{isRtl ? 'التقرير الرسمي المعتمد للتدقيق الداخلي (10 أقسام)' : 'Official 10-Section ISO Audit Report'}</span>
                {report && (
                  <span
                    className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                      isFinalized ? 'bg-emerald-600 text-white' : 'bg-amber-100 text-amber-800'
                    }`}
                  >
                    {isFinalized ? (isRtl ? 'معتمد نهائياً' : 'Finalized') : (isRtl ? 'مسودة معاينة' : 'DraftPreview')}
                  </span>
                )}
              </h3>
              {report && (
                <p className="text-[11px] text-zu-text-muted font-mono" dir="ltr">
                  {report.reportNumber} · {new Date(report.generatedAtUtc).toISOString().slice(0, 16).replace('T', ' ')} UTC
                </p>
              )}
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            {/* Language View Switcher */}
            <div className="flex rounded-lg border border-zu-border bg-white overflow-hidden text-[11px] font-bold">
              {(['bilingual', 'ar', 'en'] as ReportExportLanguage[]).map(l => (
                <button
                  key={l}
                  type="button"
                  onClick={() => setViewLang(l)}
                  className={`px-2.5 py-1 ${viewLang === l ? 'bg-zu-primary text-white' : 'text-zu-text hover:bg-gray-100'}`}
                >
                  {l === 'bilingual' ? (isRtl ? 'ثنائي' : 'Bilingual') : l.toUpperCase()}
                </button>
              ))}
            </div>

            <select
              value={exportLang}
              onChange={e => setExportLang(e.target.value as ReportExportLanguage)}
              className="px-2 py-1.5 rounded-lg border border-zu-border bg-white text-[11px] font-semibold"
              aria-label="Export language"
            >
              <option value="bilingual">{isRtl ? 'تصدير: ثنائي اللغة' : 'Export: Bilingual'}</option>
              <option value="ar">{isRtl ? 'تصدير: العربية' : 'Export: Arabic'}</option>
              <option value="en">{isRtl ? 'تصدير: الإنجليزية' : 'Export: English'}</option>
            </select>

            <button
              type="button"
              onClick={() => handleExport('pdf')}
              disabled={!report || exporting !== null}
              className="px-3 py-1.5 rounded-lg bg-rose-600 hover:bg-rose-700 text-white text-xs font-bold flex items-center gap-1 disabled:opacity-50"
            >
              <Download className="w-3.5 h-3.5" />
              <span>{exporting === 'pdf' ? '...' : 'PDF'}</span>
            </button>

            <button
              type="button"
              onClick={() => handleExport('docx')}
              disabled={!report || exporting !== null}
              className="px-3 py-1.5 rounded-lg bg-blue-600 hover:bg-blue-700 text-white text-xs font-bold flex items-center gap-1 disabled:opacity-50"
            >
              <Download className="w-3.5 h-3.5" />
              <span>{exporting === 'docx' ? '...' : 'DOCX'}</span>
            </button>

            <button
              type="button"
              onClick={() => window.print()}
              className="px-3 py-1.5 rounded-lg border border-zu-border bg-white hover:bg-slate-50 text-xs font-semibold flex items-center gap-1"
            >
              <Printer className="w-3.5 h-3.5" />
              <span>{isRtl ? 'طباعة' : 'Print'}</span>
            </button>

            <button onClick={onClose} className="p-1.5 rounded-lg hover:bg-slate-200/70 text-zu-text-muted">
              <X className="w-4 h-4" />
            </button>
          </div>
        </div>

        <div className="p-6 overflow-y-auto space-y-5 flex-1 text-xs">
          {loading ? (
            <div className="p-10 text-center text-zu-text-muted">
              <RefreshCw className="w-6 h-6 animate-spin mx-auto mb-2 text-zu-primary" />
              {isRtl ? 'جاري تجميع بيانات التقرير الرسمي...' : 'Compiling official ISO audit report...'}
            </div>
          ) : error ? (
            <div className="p-4 rounded-xl bg-rose-50 border border-rose-200 text-rose-800 flex items-center gap-2">
              <AlertCircle className="w-5 h-5 shrink-0" />
              <span>{error}</span>
            </div>
          ) : report ? (
            <>
              {notice && (
                <div className="p-3 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-800 flex items-center gap-2">
                  <CheckCircle2 className="w-4 h-4 shrink-0" />
                  <span>{notice}</span>
                </div>
              )}

              {/* Honest Incomplete Data Banner */}
              {report.section8OverallAssessment?.hasIncompleteData && (
                <div className="p-3.5 rounded-xl bg-amber-50 border border-amber-300 text-amber-900 space-y-1">
                  <div className="font-bold flex items-center gap-1.5">
                    <AlertTriangle className="w-4 h-4 shrink-0" />
                    <span>{isRtl ? 'تنبيه اكتمال البيانات (إبلاغ صريح)' : 'Data Completeness Notice'}</span>
                  </div>
                  {showAr && <p>{report.section8OverallAssessment.dataCompletenessNoteAr}</p>}
                  {showEn && <p dir="ltr">{report.section8OverallAssessment.dataCompletenessNoteEn}</p>}
                </div>
              )}

              {/* Section 1: General Info */}
              <section className="p-4 rounded-xl border border-zu-border bg-zu-subtle/30 space-y-2">
                <h4 className="font-bold text-sm text-zu-primary">
                  1. {isRtl ? 'البيانات العامة' : 'General Information'}
                </h4>
                <div className="grid grid-cols-1 md:grid-cols-3 gap-3">
                  <div>
                    <span className="text-zu-text-muted block">{isRtl ? 'الجهة المدقق عليها' : 'Audited Entity'}</span>
                    <strong>{report.section1GeneralInfo?.auditedEntityAr || report.audit.organizationalUnitNameAr}</strong>
                    {showEn && <div className="text-[11px] text-zu-text-muted">{report.section1GeneralInfo?.auditedEntityEn || report.audit.organizationalUnitNameEn}</div>}
                  </div>
                  <div>
                    <span className="text-zu-text-muted block">{isRtl ? 'المعيار ونوع التدقيق' : 'Standard & Type'}</span>
                    <strong dir="ltr">{report.audit.standardCode}</strong> ·{' '}
                    <span>{showAr ? report.section1GeneralInfo?.auditTypeAr : report.section1GeneralInfo?.auditTypeEn}</span>
                  </div>
                  <div>
                    <span className="text-zu-text-muted block">{isRtl ? 'المدقق والحالة' : 'Lead Auditor & Status'}</span>
                    <strong>{report.section1GeneralInfo?.auditorNameAr || report.audit.leadAuditorNameAr || '—'}</strong> ({report.audit.currentStatus})
                  </div>
                </div>
              </section>

              {/* Section 2: Audit Scope & Linked Policies */}
              <section className="p-4 rounded-xl border border-zu-border bg-white space-y-3">
                <h4 className="font-bold text-sm text-zu-primary">
                  2. {isRtl ? 'نطاق التدقيق والسياسات المرتبطة' : 'Audit Scope & Linked Policies'}
                </h4>
                {showAr && report.section2AuditScope?.scopeNarrativeAr && <p>{report.section2AuditScope.scopeNarrativeAr}</p>}
                {showEn && report.section2AuditScope?.scopeNarrativeEn && <p dir="ltr" className="text-zu-text-muted">{report.section2AuditScope.scopeNarrativeEn}</p>}
                <div className="grid grid-cols-2 sm:grid-cols-4 gap-2 text-center">
                  <div className="p-2.5 rounded-lg bg-slate-50 border border-zu-border">
                    <div className="font-bold text-base">{report.applicableRequirementsCount} / {report.totalCatalogRequirements}</div>
                    <div className="text-[10px] text-zu-text-muted">{isRtl ? 'المتطلبات المنطبقة' : 'Applicable / Total'}</div>
                  </div>
                  <div className="p-2.5 rounded-lg bg-slate-50 border border-zu-border">
                    <div className="font-bold text-base">{report.notApplicableRequirementsCount}</div>
                    <div className="text-[10px] text-zu-text-muted">{isRtl ? 'غير منطبق' : 'Not Applicable'}</div>
                  </div>
                  <div className="p-2.5 rounded-lg bg-emerald-50 border border-emerald-200">
                    <div className="font-bold text-base text-emerald-700">{report.sufficientMappingsCount}</div>
                    <div className="text-[10px] text-emerald-700">{isRtl ? 'متطلبات مستوفاة' : 'Sufficient'}</div>
                  </div>
                  <div className="p-2.5 rounded-lg bg-slate-50 border border-zu-border">
                    <div className="font-bold text-base">{report.evidenceCoveragePercentage.toFixed(1)}%</div>
                    <div className="text-[10px] text-zu-text-muted">{isRtl ? 'تغطية الأدلة' : 'Evidence Coverage'}</div>
                  </div>
                </div>
                {report.section2AuditScope?.scopeSnapshotSha256 && (
                  <div className="font-mono text-[10px] bg-zu-surface border border-zu-border rounded p-2" dir="ltr">
                    Frozen Scope SHA-256: {report.section2AuditScope.scopeSnapshotSha256}
                  </div>
                )}
              </section>

              {/* Section 3: Methodology */}
              <section className="p-4 rounded-xl border border-zu-border bg-white space-y-2">
                <h4 className="font-bold text-sm text-zu-primary">3. {isRtl ? 'منهجية التدقيق' : 'Audit Methodology'}</h4>
                {showAr && <p>{report.section3Methodology?.standardMethodologyAr}</p>}
                {showEn && <p dir="ltr" className="text-zu-text-muted">{report.section3Methodology?.standardMethodologyEn}</p>}
                <div className="text-[11px] text-zu-text-muted">
                  {isRtl ? 'وثائق الأدلة:' : 'Evidence Docs:'} <strong>{report.totalEvidenceDocuments}</strong> ·{' '}
                  {isRtl ? 'نسخ مفحوصة Passed:' : 'Passed:'} <strong>{report.activePassedEvidenceVersions}</strong> ·{' '}
                  {isRtl ? 'بانتظار الفحص:' : 'PendingScan:'} <strong>{report.pendingScanEvidenceVersions}</strong>
                </div>
              </section>

              {/* Section 4 & 5: Strengths & Non-Conformities */}
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                <section className="p-4 rounded-xl border border-zu-border bg-white space-y-2">
                  <h4 className="font-bold text-sm text-emerald-700">
                    4. {isRtl ? 'نقاط القوة' : 'Strengths'} ({report.section4Strengths?.length || 0})
                  </h4>
                  {(!report.section4Strengths || report.section4Strengths.length === 0) ? (
                    <p className="text-zu-text-muted">{isRtl ? 'لا توجد نقاط قوة موثقة بعد.' : 'No strengths documented yet.'}</p>
                  ) : (
                    <ul className="space-y-1.5">
                      {report.section4Strengths.map(s => (
                        <li key={s.index} className="p-2 rounded bg-emerald-50/50 border border-emerald-200">
                          <strong className="font-mono" dir="ltr">{s.requirementCode}</strong> — {isRtl ? s.descriptionAr : s.descriptionEn}
                        </li>
                      ))}
                    </ul>
                  )}
                </section>

                <section className="p-4 rounded-xl border border-zu-border bg-white space-y-2">
                  <h4 className="font-bold text-sm text-rose-700">
                    5. {isRtl ? 'حالات عدم المطابقة' : 'Non-Conformities'} ({report.section5NonConformities?.length ?? 0})
                  </h4>
                  {!report.section5NonConformities || report.section5NonConformities.length === 0 ? (
                    <div className="space-y-1 text-zu-text-muted">
                      <p>{isRtl ? 'لا توجد حالات عدم مطابقة رسمية مسجلة في القسم 5.' : 'No official non-conformities recorded in Section 5.'}</p>
                      {report.officialFindings.length > 0 && (
                        <p className="text-[11px] text-amber-800 bg-amber-50 border border-amber-200 rounded p-2">
                          {isRtl
                            ? `ملاحظة: توجد (${report.officialFindings.length}) ملاحظات/فرص تحسين منفصلة معروضة في القسم 6 وليست ضمن عدم المطابقة.`
                            : `Note: ${report.officialFindings.length} observation/OFI record(s) are routed to Section 6 and excluded from Section 5 Non-Conformities.`}
                        </p>
                      )}
                    </div>
                  ) : (
                    <ul className="space-y-1.5">
                      {report.section5NonConformities.map(nc => (
                        <li key={nc.findingId} className="p-2.5 rounded bg-rose-50/50 border border-rose-200 space-y-1">
                          <div className="flex flex-wrap items-center justify-between gap-1.5">
                            <span className="font-mono font-bold text-rose-900" dir="ltr">
                              {nc.requirementCode || nc.clauseNumber}
                            </span>
                            <span className="px-1.5 py-0.5 rounded bg-rose-100 text-rose-800 text-[10px] font-bold">
                              {nc.severity} · {nc.status}
                            </span>
                          </div>
                          <p className="text-zu-text">{nc.description}</p>
                        </li>
                      ))}
                    </ul>
                  )}
                </section>
              </div>

              {/* Section 6 & 7: Opportunities & Recommendations */}
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                <section className="p-4 rounded-xl border border-zu-border bg-white space-y-2">
                  <h4 className="font-bold text-sm text-zu-primary">
                    6. {isRtl ? 'فرص التحسين' : 'Opportunities for Improvement'} ({report.section6OpportunitiesForImprovement?.length || 0})
                  </h4>
                  {(!report.section6OpportunitiesForImprovement || report.section6OpportunitiesForImprovement.length === 0) ? (
                    <p className="text-zu-text-muted">{isRtl ? 'لا توجد فرص تحسين موثقة.' : 'No improvement opportunities recorded.'}</p>
                  ) : (
                    <ul className="space-y-1.5">
                      {report.section6OpportunitiesForImprovement.map(o => (
                        <li key={o.index} className="p-2 rounded bg-slate-50 border border-zu-border">
                          <strong>{isRtl ? o.areaAr : o.areaEn}:</strong> {o.observation}
                        </li>
                      ))}
                    </ul>
                  )}
                </section>

                <section className="p-4 rounded-xl border border-zu-border bg-white space-y-2.5">
                  <h4 className="font-bold text-sm text-zu-primary">
                    7. {isRtl ? 'التوصيات المستقلة ومقترحات التحسين' : 'Recommendations'} ({report.section7Recommendations?.length || 0})
                  </h4>
                  {(!report.section7Recommendations || report.section7Recommendations.length === 0) ? (
                    <p className="text-zu-text-muted">{isRtl ? 'لا توجد توصيات مسجلة بعد.' : 'No recommendations recorded yet.'}</p>
                  ) : (
                    <ul className="space-y-1.5">
                      {report.section7Recommendations.map(r => (
                        <li key={r.recommendationId || r.index} className="p-2 rounded bg-slate-50 border border-zu-border space-y-1">
                          <div className="flex items-start justify-between gap-2">
                            <div>
                              <strong>{showAr ? r.recommendationAr : r.recommendationEn}</strong>
                              {showAr && showEn && r.recommendationEn && r.recommendationEn !== r.recommendationAr && (
                                <div dir="ltr" className="text-[11px] text-zu-text-muted">{r.recommendationEn}</div>
                              )}
                            </div>
                            <div className="flex items-center gap-1 shrink-0">
                              {r.checklistQuestionCode && (
                                <span className="px-1.5 py-0.5 rounded bg-indigo-100 text-indigo-800 text-[10px] font-mono" dir="ltr">
                                  {r.checklistQuestionCode}
                                </span>
                              )}
                              <span className="px-1.5 py-0.5 rounded bg-gray-200 text-[10px] font-mono">{r.provenance}</span>
                              {r.recommendationId && isQualityManager && isHealthCenter && !isFinalized && (
                                <button
                                  type="button"
                                  onClick={() => handleDeleteRecommendation(r.recommendationId!)}
                                  disabled={deletingRecId === r.recommendationId}
                                  className="p-1 text-rose-600 hover:bg-rose-100 rounded disabled:opacity-50"
                                  title={isRtl ? 'حذف التوصية' : 'Delete recommendation'}
                                >
                                  <Trash2 className="w-3.5 h-3.5" />
                                </button>
                              )}
                            </div>
                          </div>
                          {(r.responsibleAr || r.timeline) && (
                            <div className="text-[10px] text-zu-text-muted">
                              {isRtl ? 'المسؤول:' : 'Owner:'} {isRtl ? r.responsibleAr : r.responsibleEn} · {isRtl ? 'المدة:' : 'Timeline:'} {r.timeline}
                            </div>
                          )}
                        </li>
                      ))}
                    </ul>
                  )}

                  {isQualityManager && isHealthCenter && !isFinalized && (
                    <div className="p-2.5 rounded-lg border border-zu-border bg-zu-subtle/40 space-y-2">
                      <div className="font-semibold text-[11px] text-zu-primary flex items-center gap-1">
                        <Plus className="w-3.5 h-3.5" />
                        <span>{isRtl ? 'إضافة توصية مستقلة للقسم 7 (تعمل حتى مع 0 عدم مطابقة)' : 'Add Standalone Section 7 Recommendation'}</span>
                      </div>
                      <textarea
                        rows={2}
                        value={recAr}
                        onChange={e => setRecAr(e.target.value)}
                        placeholder={isRtl ? 'أضف نص التوصية الرسمية (≥ 5 أحرف)...' : 'Recommendation text in Arabic (>= 5 chars)...'}
                        className="w-full p-2 border border-zu-border rounded bg-white text-[11px]"
                      />
                      <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
                        <input
                          value={recEn}
                          onChange={e => setRecEn(e.target.value)}
                          placeholder="English text (optional)"
                          dir="ltr"
                          className="p-1.5 border border-zu-border rounded bg-white text-[11px]"
                        />
                        <select
                          value={recQuestionId}
                          onChange={e => setRecQuestionId(e.target.value)}
                          className="p-1.5 border border-zu-border rounded bg-white text-[11px]"
                        >
                          <option value="">{isRtl ? 'توصية عامة على التدقيق' : 'Audit-wide recommendation'}</option>
                          {checklistWs?.domains.flatMap(d => d.questions).map(q => (
                            <option key={q.questionId} value={q.questionId}>
                              [{q.questionCode}] {isRtl ? q.questionTextAr.slice(0, 40) : q.questionTextEn.slice(0, 40)}
                            </option>
                          ))}
                        </select>
                        <input
                          value={recResponsibleAr}
                          onChange={e => setRecResponsibleAr(e.target.value)}
                          placeholder={isRtl ? 'الجهة المسؤولة (مثال: المركز الصحي)' : 'Responsible party'}
                          className="p-1.5 border border-zu-border rounded bg-white text-[11px]"
                        />
                        <input
                          value={recTimeline}
                          onChange={e => setRecTimeline(e.target.value)}
                          placeholder={isRtl ? 'الإطار الزمني (مثال: خلال 30 يوماً)' : 'Timeline (e.g. 30 days)'}
                          className="p-1.5 border border-zu-border rounded bg-white text-[11px]"
                        />
                      </div>
                      <div className="flex justify-end">
                        <button
                          type="button"
                          onClick={handleAddRecommendation}
                          disabled={savingRec}
                          className="px-3 py-1 rounded bg-zu-primary text-white text-[11px] font-bold hover:bg-zu-primary-dark disabled:opacity-50"
                        >
                          {savingRec ? (isRtl ? 'جاري الحفظ...' : 'Saving...') : (isRtl ? 'إضافة التوصية' : 'Add Recommendation')}
                        </button>
                      </div>
                    </div>
                  )}
                </section>
              </div>

              {/* Section 8 & 9: Overall Assessment & Conclusion */}
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                <section className="p-4 rounded-xl border border-zu-border bg-white space-y-2">
                  <h4 className="font-bold text-sm text-zu-primary">8. {isRtl ? 'التقييم العام للمطابقة' : 'Overall Assessment'}</h4>
                  <p>
                    <strong>{isRtl ? 'التقييم المؤسسي المعتمد (السلم الخماسي):' : 'Official University Grade (5-Tier):'}</strong>{' '}
                    <span className="px-2 py-0.5 rounded bg-indigo-100 text-indigo-900 font-bold">
                      {showAr
                        ? report.section8OverallAssessment?.institutionalRatingAr || '—'
                        : report.section8OverallAssessment?.institutionalRatingEn || '—'}
                    </span>
                  </p>
                  <p>
                    <strong>{isRtl ? 'مستوى الامتثال:' : 'Compliance Level:'}</strong>{' '}
                    {showAr ? report.section8OverallAssessment?.complianceLevelAr : report.section8OverallAssessment?.complianceLevelEn}
                  </p>
                  {(report.section8OverallAssessment?.workflowClosureStatusAr || report.section8OverallAssessment?.workflowClosureStatusEn) && (
                    <p>
                      <strong>{isRtl ? 'تصنيف الإغلاق الإجرائي (النظام):' : 'Workflow Closure Status (3-State):'}</strong>{' '}
                      {showAr
                        ? report.section8OverallAssessment?.workflowClosureStatusAr
                        : report.section8OverallAssessment?.workflowClosureStatusEn}
                    </p>
                  )}
                  <p>
                    <strong>{isRtl ? 'مستوى المخاطر:' : 'Risk Level:'}</strong>{' '}
                    {showAr ? report.section8OverallAssessment?.riskLevelAr : report.section8OverallAssessment?.riskLevelEn}
                  </p>
                  <p className="text-zu-text-muted">
                    {showAr ? report.section8OverallAssessment?.compliancePercentageDisplayAr : report.section8OverallAssessment?.compliancePercentageDisplayEn}
                  </p>
                </section>

                <section className="p-4 rounded-xl border border-emerald-200 bg-emerald-50/40 space-y-2">
                  <h4 className="font-bold text-sm text-emerald-900">9. {isRtl ? 'الخلاصة الرسمية' : 'Official Conclusion'}</h4>
                  {showAr && <p>{report.section9Conclusion?.conclusionAr || report.overallStatementAr}</p>}
                  {showEn && <p dir="ltr" className="text-zu-text-muted">{report.section9Conclusion?.conclusionEn || report.overallStatementEn}</p>}
                </section>
              </div>

              {/* Section 10: Approvals, SHA-256 & Advisory Boundary */}
              <section className="p-4 rounded-xl border border-zu-border bg-slate-50 space-y-2">
                <h4 className="font-bold text-sm text-zu-primary">10. {isRtl ? 'الاعتمادات والتواقيع' : 'Approvals & Sign-Off'}</h4>
                {report.section10Approvals?.signatures?.map((sig, idx) => (
                  <div key={idx} className="flex flex-wrap items-center justify-between bg-white border border-zu-border rounded-lg p-2">
                    <span>
                      <strong>{isRtl ? sig.roleAr : sig.roleEn}:</strong> {isRtl ? sig.nameAr : sig.nameEn}
                    </span>
                    <span className="font-semibold text-zu-primary">{isRtl ? sig.signOffStatusAr : sig.signOffStatusEn}</span>
                  </div>
                ))}
                {report.section10Approvals?.contentSha256 && (
                  <div className="font-mono text-[10px] bg-white border border-zu-border rounded p-2" dir="ltr">
                    Finalized SHA-256: {report.section10Approvals.contentSha256}
                  </div>
                )}
                <div className="p-2.5 rounded-lg bg-slate-900 text-white text-[11px] flex items-center gap-2">
                  <ShieldCheck className="w-4 h-4 text-emerald-400 shrink-0" />
                  <span>
                    {isRtl
                      ? report.section10Approvals?.advisoryBoundaryNoticeAr ||
                        'إخلاء مسؤولية الحوكمة: مخرجات الذكاء الاصطناعي استشارية فقط وتقع سلطة الاعتماد النهائية حصراً على مدير الجودة.'
                      : report.section10Approvals?.advisoryBoundaryNoticeEn}
                  </span>
                </div>
              </section>

              {/* Official Checklist Appendix (13 Domains / 31 Questions) */}
              {report.checklistAppendix && (
                <section className="p-4 rounded-xl border border-indigo-200 bg-indigo-50/30 space-y-3">
                  <button
                    type="button"
                    onClick={() => setShowAppendix(!showAppendix)}
                    className="w-full flex items-center justify-between text-start font-bold text-sm text-indigo-900"
                  >
                    <span className="flex items-center gap-2">
                      <ClipboardCheck className="w-4 h-4 text-indigo-700" />
                      <span>
                        {isRtl
                          ? `ملحق قائمة التحقق المؤسسية (${report.checklistAppendix.totalDomains} مجالاً · ${report.checklistAppendix.assessedCount}/${report.checklistAppendix.totalQuestions} مُقيّمة)`
                          : `Official Checklist Appendix (${report.checklistAppendix.totalDomains} Domains · ${report.checklistAppendix.assessedCount}/${report.checklistAppendix.totalQuestions} Assessed)`}
                      </span>
                    </span>
                    {showAppendix ? <ChevronUp className="w-4 h-4" /> : <ChevronDown className="w-4 h-4" />}
                  </button>

                  <div className="p-2.5 rounded-lg bg-white border border-indigo-200 text-[11px] space-y-1">
                    <div className="flex flex-wrap gap-2">
                      <span className="px-2 py-0.5 rounded bg-emerald-100 text-emerald-800 font-bold">
                        {isRtl ? 'مطابق:' : 'Compliant:'} {report.checklistAppendix.compliantCount}
                      </span>
                      <span className="px-2 py-0.5 rounded bg-rose-100 text-rose-800 font-bold">
                        {isRtl ? 'غير مطابق:' : 'Non-Compliant:'} {report.checklistAppendix.nonCompliantCount}
                      </span>
                      <span className="px-2 py-0.5 rounded bg-slate-100 text-slate-800 font-bold">
                        {isRtl ? 'غير مُقيّم:' : 'NotAssessed:'} {report.checklistAppendix.notAssessedCount}
                      </span>
                      <span className="px-2 py-0.5 rounded bg-amber-100 text-amber-900 font-semibold">
                        {isRtl ? 'بوابة التفويض:' : 'Auth Gate:'} {report.checklistAppendix.authorizationGateStatus}
                        {report.checklistAppendix.authorizationProgrammeRef ? ` (${report.checklistAppendix.authorizationProgrammeRef})` : ''}
                        {report.checklistAppendix.authorizationProvenanceStatus ? ` · ${report.checklistAppendix.authorizationProvenanceStatus}` : ''}
                        {report.checklistAppendix.authorizationCycleLabel ? ` · ${report.checklistAppendix.authorizationCycleLabel}` : ''}
                      </span>
                    </div>
                    {(report.checklistAppendix.verificationDisclosureAr || report.checklistAppendix.verificationDisclosureEn) && (
                      <p className="text-[10px] text-amber-900 font-medium">
                        {showAr
                          ? report.checklistAppendix.verificationDisclosureAr
                          : report.checklistAppendix.verificationDisclosureEn}
                      </p>
                    )}
                    <p className="text-zu-text-muted">
                      {showAr ? report.checklistAppendix.completenessNoticeAr : report.checklistAppendix.completenessNoticeEn}
                    </p>
                  </div>

                  {showAppendix && (
                    <div className="max-h-72 overflow-y-auto border border-indigo-200 rounded-lg bg-white">
                      <table className="w-full text-[11px] border-collapse">
                        <thead className="bg-indigo-900 text-white sticky top-0">
                          <tr>
                            <th className="p-2 border border-indigo-800">#</th>
                            <th className="p-2 border border-indigo-800">{isRtl ? 'المجال' : 'Domain'}</th>
                            <th className="p-2 border border-indigo-800">{isRtl ? 'الرمز' : 'Code'}</th>
                            <th className="p-2 border border-indigo-800">{isRtl ? 'السؤال التدقيقي' : 'Question'}</th>
                            <th className="p-2 border border-indigo-800">{isRtl ? 'الحالة' : 'Status'}</th>
                            <th className="p-2 border border-indigo-800">{isRtl ? 'الأدلة / الملاحظات' : 'Evidence & Findings'}</th>
                          </tr>
                        </thead>
                        <tbody>
                          {report.checklistAppendix.items.map(item => (
                            <tr key={item.questionCode} className="hover:bg-indigo-50/40">
                              <td className="p-1.5 border border-slate-200 text-center font-mono">{item.sequenceGlobal}</td>
                              <td className="p-1.5 border border-slate-200">
                                <span className="font-mono font-bold">{item.domainCode}</span>{' '}
                                <span className={`px-1 rounded text-[9px] ${item.domainScope === 'Shared' ? 'bg-blue-100 text-blue-800' : 'bg-teal-100 text-teal-800'}`}>
                                  {item.domainScope}
                                </span>
                              </td>
                              <td className="p-1.5 border border-slate-200 font-mono" dir="ltr">{item.questionCode}</td>
                              <td className="p-1.5 border border-slate-200">{showAr ? item.questionTextAr : item.questionTextEn}</td>
                              <td className="p-1.5 border border-slate-200 font-bold text-center">{item.assessmentStatus}</td>
                              <td className="p-1.5 border border-slate-200 text-[10px] text-zu-text-muted">
                                {item.evidenceSummary}{item.findingsSummary ? ` · ${item.findingsSummary}` : ''}
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  )}
                </section>
              )}

              {/* Narrative Overrides & Finalize Controls (QM HEALTH_CENTER & Not Finalized) */}
              {isQualityManager && isHealthCenter && !isFinalized && (
                <form onSubmit={handlePreviewOverrides} className="p-4 rounded-xl border-2 border-zu-primary/30 bg-zu-primary/5 space-y-3">
                  <h4 className="font-bold text-sm text-zu-primary flex items-center gap-1.5">
                    <Lock className="w-4 h-4" />
                    <span>{isRtl ? 'معاينة التعديلات واعتماد التقرير الرسمي نهائياً' : 'Narrative Overrides & Finalize Report'}</span>
                  </h4>
                  <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
                    <div>
                      <label className="block font-semibold mb-1">{isRtl ? 'نوع التدقيق' : 'Audit Type'}</label>
                      <select
                        value={overrides.auditType || 'Periodic'}
                        onChange={e => setOverrides({ ...overrides, auditType: e.target.value })}
                        className="w-full p-2 border border-zu-border rounded-lg bg-white"
                      >
                        <option value="Periodic">Periodic (دوري)</option>
                        <option value="FollowUp">FollowUp (متابعة)</option>
                        <option value="Special">Special (خاص)</option>
                      </select>
                    </div>
                    <div>
                      <label className="block font-semibold mb-1">{isRtl ? 'مستوى الامتثال' : 'Compliance Level'}</label>
                      <select
                        value={overrides.complianceLevel || 'Compliant'}
                        onChange={e => setOverrides({ ...overrides, complianceLevel: e.target.value })}
                        className="w-full p-2 border border-zu-border rounded-lg bg-white"
                      >
                        <option value="Compliant">Compliant (ممتثل)</option>
                        <option value="VeryGood">VeryGood (جيد جداً)</option>
                        <option value="PartiallyCompliant">PartiallyCompliant (جزئي)</option>
                        <option value="NonCompliant">NonCompliant (غير ممتثل)</option>
                      </select>
                    </div>
                    <div>
                      <label className="block font-semibold mb-1">{isRtl ? 'التقييم الجامعي (5 مستويات)' : 'University Grade (5-Tier)'}</label>
                      <select
                        value={overrides.institutionalRating || ''}
                        onChange={e => setOverrides({ ...overrides, institutionalRating: e.target.value })}
                        className="w-full p-2 border border-zu-border rounded-lg bg-white"
                      >
                        <option value="">{isRtl ? 'احتساب تلقائي من السلم' : 'Auto-compute 5-tier'}</option>
                        <option value="ممتاز">ممتاز (Excellent)</option>
                        <option value="جيد جداً">جيد جداً (Very Good)</option>
                        <option value="جيد">جيد (Good)</option>
                        <option value="مقبول">مقبول (Acceptable)</option>
                        <option value="ضعيف">ضعيف (Weak)</option>
                      </select>
                    </div>
                    <div>
                      <label className="block font-semibold mb-1">{isRtl ? 'مستوى المخاطر' : 'Risk Level'}</label>
                      <select
                        value={overrides.riskLevel || 'Low'}
                        onChange={e => setOverrides({ ...overrides, riskLevel: e.target.value })}
                        className="w-full p-2 border border-zu-border rounded-lg bg-white"
                      >
                        <option value="Low">Low (منخفض)</option>
                        <option value="Medium">Medium (متوسط)</option>
                        <option value="High">High (مرتفع)</option>
                      </select>
                    </div>
                  </div>
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                    <input
                      value={overrides.entityRepresentativeName || ''}
                      onChange={e => setOverrides({ ...overrides, entityRepresentativeName: e.target.value })}
                      placeholder={isRtl ? 'اسم ممثل الجهة المدقق عليها (اختياري)' : 'Audited entity representative name'}
                      className="p-2 border border-zu-border rounded-lg bg-white"
                    />
                    <input
                      value={overrides.auditorNameOverride || ''}
                      onChange={e => setOverrides({ ...overrides, auditorNameOverride: e.target.value })}
                      placeholder={isRtl ? 'اسم المدقق / مدير الجودة بالتقرير' : 'Auditor display name'}
                      className="p-2 border border-zu-border rounded-lg bg-white"
                    />
                  </div>
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                    <textarea
                      rows={2}
                      value={overrides.conclusionSummaryAr || ''}
                      onChange={e => setOverrides({ ...overrides, conclusionSummaryAr: e.target.value })}
                      placeholder={isRtl ? 'الخلاصة النهائية بالعربية...' : 'Conclusion Summary (AR)'}
                      className="p-2 border border-zu-border rounded-lg bg-white"
                    />
                    <textarea
                      rows={2}
                      value={overrides.conclusionSummaryEn || ''}
                      onChange={e => setOverrides({ ...overrides, conclusionSummaryEn: e.target.value })}
                      placeholder="Final Conclusion Summary (EN)..."
                      className="p-2 border border-zu-border rounded-lg bg-white"
                      dir="ltr"
                    />
                  </div>
                  {report.checklistAppendix && (
                    report.checklistAppendix.authorizationGateStatus !== 'AuthorizedByReference' ||
                    (!!report.checklistAppendix.authorizationProvenanceStatus &&
                      report.checklistAppendix.authorizationProvenanceStatus !== 'QmAttestedWithSupportingDocument') ||
                    (!!report.checklistAppendix.authorizationCycleLabel &&
                      report.checklistAppendix.authorizationCycleLabel !== '2026/2027')
                  ) && (
                    <div
                      data-testid="report-auth-gate-warning"
                      className="p-2.5 rounded-lg border border-rose-300 bg-rose-50 text-rose-900 text-xs font-semibold flex items-center gap-2"
                    >
                      <AlertTriangle className="w-4 h-4 text-rose-700 shrink-0" />
                      <span>
                        {report.checklistAppendix.authorizationGateStatus === 'DiagnosticPreAuditOnly'
                          ? (isRtl
                              ? 'وضع الفحص التشخيصي التمهيدي (DiagnosticPreAuditOnly): المعاينة والتصدير متاحان لأغراض التشخيص فقط، ولكن الاعتماد النهائي للتقرير الرسمي وإغلاق التدقيق محظوران شرعاً ونظاماً في هذا الوضع.'
                              : 'Diagnostic Pre-Audit Only mode: Preview and exports are permitted strictly as diagnostic aids; official report finalization and formal audit closure remain blocked.')
                          : (isRtl
                              ? 'بانتظار استكمال تفويض الدورة النشطة (2026/2027): يجب توثيق المرجع والوثيقة الداعمة وإقرار مدير الجودة (QmAttestedWithSupportingDocument) من نافذة قائمة التحقق قبل الاعتماد النهائي.'
                              : 'Pending Validated Cycle Authorization (2026/2027): Supporting university document provenance and explicit QM attestation (QmAttestedWithSupportingDocument) must be recorded before finalizing the official report.')}
                      </span>
                    </div>
                  )}
                  <div className="flex flex-wrap justify-end gap-2">
                    <button
                      type="submit"
                      disabled={previewing || finalizing}
                      className="px-4 py-2 rounded-lg border border-zu-primary text-zu-primary bg-white font-bold hover:bg-zu-primary/10 disabled:opacity-50"
                    >
                      {previewing ? (isRtl ? 'جاري التحديث...' : 'Updating Preview...') : (isRtl ? 'معاينة بالتعديلات' : 'Preview Overrides')}
                    </button>
                    <button
                      type="button"
                      onClick={handleFinalizeReport}
                      disabled={
                        finalizing ||
                        previewing ||
                        (!!report.checklistAppendix && (
                          report.checklistAppendix.authorizationGateStatus !== 'AuthorizedByReference' ||
                          (!!report.checklistAppendix.authorizationProvenanceStatus &&
                            report.checklistAppendix.authorizationProvenanceStatus !== 'QmAttestedWithSupportingDocument') ||
                          (!!report.checklistAppendix.authorizationCycleLabel &&
                            report.checklistAppendix.authorizationCycleLabel !== '2026/2027')
                        ))
                      }
                      title={report.checklistAppendix && report.checklistAppendix.authorizationGateStatus !== 'AuthorizedByReference'
                        ? 'Requires AuthorizedByReference gate status with valid provenance for 2026/2027'
                        : undefined}
                      className="px-4 py-2 rounded-lg bg-emerald-600 hover:bg-emerald-700 text-white font-bold disabled:opacity-50 flex items-center gap-1.5"
                    >
                      <ShieldCheck className="w-4 h-4" />
                      <span>{finalizing ? (isRtl ? 'جاري الاعتماد...' : 'Finalizing...') : (isRtl ? 'اعتماد وتثبيت التقرير الرسمي' : 'Finalize Official Report')}</span>
                    </button>
                  </div>
                </form>
              )}
            </>
          ) : null}
        </div>
      </div>
    </div>
  );
};
