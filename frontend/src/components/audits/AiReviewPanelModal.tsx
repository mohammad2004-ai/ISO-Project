import React, { useEffect, useState } from 'react';
import {
  Sparkles,
  X,
  RefreshCw,
  CheckCircle2,
  Edit3,
  FilePenLine,
  XCircle,
  AlertTriangle,
  Wifi,
  WifiOff,
  FileSearch,
  ChevronDown,
  ChevronUp,
  Lock
} from 'lucide-react';
import type {
  AuditItem,
  AiServiceStatusDto,
  AiAuditDraftBundleDto,
  AiFindingDraftDto,
  QmDraftDecisionRequest
} from '../../types/api';
import {
  fetchAiStatus,
  fetchAiDrafts,
  runAiAuditAnalysis,
  recordQmDraftDecision
} from '../../services/api';

interface AiReviewPanelModalProps {
  isOpen: boolean;
  onClose: () => void;
  audit: AuditItem | null;
  auditStatus?: string;
  isRtl: boolean;
}

const CONCLUSION_BADGES: Record<string, { labelAr: string; cls: string }> = {
  CONFORMING: { labelAr: 'مطابق (مقترح)', cls: 'bg-emerald-50 text-emerald-700 border-emerald-200' },
  NON_CONFORMING: { labelAr: 'غير مطابق / فجوة (مقترح)', cls: 'bg-rose-50 text-rose-700 border-rose-200' },
  VERIFIED_NONCONFORMITY: { labelAr: 'عدم مطابقة مؤكد (مقترح)', cls: 'bg-rose-50 text-rose-700 border-rose-200' },
  POTENTIAL_NONCONFORMITY: { labelAr: 'عدم مطابقة محتمل (مقترح)', cls: 'bg-orange-50 text-orange-800 border-orange-200' },
  REQUIRES_HUMAN_REVIEW: { labelAr: 'يتطلب مراجعة المدقق البشري', cls: 'bg-violet-50 text-violet-800 border-violet-200' },
  OBSERVATION: { labelAr: 'ملاحظة (مقترحة)', cls: 'bg-amber-50 text-amber-800 border-amber-200' },
  OPPORTUNITY_FOR_IMPROVEMENT: { labelAr: 'فرصة تحسين', cls: 'bg-sky-50 text-sky-700 border-sky-200' },
  EVIDENCE_NOT_PROVIDED: { labelAr: 'لم يُقدَّم دليل', cls: 'bg-slate-100 text-slate-700 border-slate-300' },
  NOT_APPLICABLE: { labelAr: 'غير مطبق', cls: 'bg-slate-50 text-slate-500 border-slate-200' }
};

export const AiReviewPanelModal: React.FC<AiReviewPanelModalProps> = ({
  isOpen,
  onClose,
  audit,
  auditStatus,
  isRtl
}) => {
  const [status, setStatus] = useState<AiServiceStatusDto | null>(null);
  const [bundle, setBundle] = useState<AiAuditDraftBundleDto | null>(null);
  const [loading, setLoading] = useState<boolean>(false);
  const [analyzing, setAnalyzing] = useState<boolean>(false);
  const [supplementalText, setSupplementalText] = useState<string>('');
  const [error, setError] = useState<string | null>(null);
  const [showTraces, setShowTraces] = useState<boolean>(false);

  // Per-draft QM interactive form states
  const [activeActionMode, setActiveActionMode] = useState<{
    draftId: string;
    mode: 'Override' | 'EditAndAccept' | 'Reject';
  } | null>(null);
  const [overrideCategory, setOverrideCategory] = useState<string>('CONFORMING');
  const [editedSummaryAr, setEditedSummaryAr] = useState<string>('');
  const [overrideReason, setOverrideReason] = useState<string>('');
  const [recordFormalByDraftId, setRecordFormalByDraftId] = useState<Record<string, boolean>>({});
  const [submittingDecisionId, setSubmittingDecisionId] = useState<string | null>(null);

  const loadInitial = async () => {
    if (!audit) return;
    setLoading(true);
    setError(null);
    try {
      const [st, br] = await Promise.all([
        fetchAiStatus(audit.id),
        fetchAiDrafts(audit.id)
      ]);
      setStatus(st);
      setBundle(br);
    } catch (err: any) {
      setError(err.message || 'تعذر تحميل لوحة المساعد الذكي.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (isOpen && audit) {
      setActiveActionMode(null);
      setOverrideReason('');
      setEditedSummaryAr('');
      setRecordFormalByDraftId({});
      setShowTraces(false);
      loadInitial();
    }
  }, [isOpen, audit?.id]);

  if (!isOpen || !audit) return null;

  const effectiveAuditStatus = auditStatus ?? audit.currentStatus;
  const isClosedAudit = effectiveAuditStatus === 'Closed';
  const operationalState = status?.operationalState || (status?.isOnline ? (status.ollamaModelReady ? 'READY' : 'DEGRADED_NO_INFERENCE') : 'SERVICE_UNAVAILABLE');

  const handleRunAnalysis = async () => {
    if (isClosedAudit) return;
    setAnalyzing(true);
    setError(null);
    try {
      const res = await runAiAuditAnalysis(audit.id, {
        supplementalEvidenceText: supplementalText.trim() || undefined
      });
      setBundle(res);
    } catch (err: any) {
      setError(err.message || 'تعذر تشغيل التحليل الذكي.');
    } finally {
      setAnalyzing(false);
    }
  };

  const handleDecision = async (
    draft: AiFindingDraftDto,
    decision: QmDraftDecisionRequest['decision'],
    formalFlag: boolean
  ) => {
    if (isClosedAudit) return;
    const trimmedReason = overrideReason.trim();
    const trimmedSummary = editedSummaryAr.trim();

    if (decision === 'Reject' && !trimmedReason) {
      setError(isRtl ? 'يجب إدخال سبب الرفض قبل رفض مسودة الذكاء الاصطناعي.' : 'A rejection reason is required when rejecting an AI draft.');
      return;
    }
    if (decision === 'Override' && !trimmedReason) {
      setError(isRtl ? 'يجب تقديم مبرر واضح عند تعديل تصنيف الذكاء الاصطناعي.' : 'An override rationale is required.');
      return;
    }
    if (decision === 'EditAndAccept' && (!trimmedSummary || !trimmedReason)) {
      setError(isRtl ? 'يجب إدخال الصياغة المعدلة ومبرر التعديل قبل الاعتماد.' : 'Both edited summary and rationale are required for Edit & Accept.');
      return;
    }

    setSubmittingDecisionId(draft.draftId);
    setError(null);
    try {
      const updated = await recordQmDraftDecision(audit.id, draft.draftId, {
        decision,
        qmFinalCategory: decision === 'Override' ? overrideCategory : undefined,
        editedSummaryAr: decision === 'EditAndAccept' ? trimmedSummary : undefined,
        overrideReason: decision === 'Accept' ? undefined : trimmedReason,
        recordFormalFinding: decision === 'Reject' ? false : formalFlag
      });
      setBundle(prev => prev
        ? { ...prev, drafts: prev.drafts.map(d => (d.draftId === updated.draftId ? updated : d)) }
        : prev
      );
      setActiveActionMode(null);
      setOverrideReason('');
      setEditedSummaryAr('');
    } catch (err: any) {
      setError(err.message || 'تعذر حفظ قرار مدير الجودة.');
    } finally {
      setSubmittingDecisionId(null);
    }
  };

  const traces = bundle?.agentTraces || [];
  const extractionWarnings = bundle?.extractionWarnings || [];
  const agentErrors = bundle?.agentErrors || [];

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-xs flex items-center justify-center p-4">
      <div className="bg-white rounded-xl shadow-2xl border border-zu-border w-full max-w-5xl max-h-[92vh] flex flex-col overflow-hidden">
        {/* Header */}
        <div className="p-4 border-b border-zu-border bg-zu-subtle/60 flex items-center justify-between">
          <div className="flex items-center gap-2.5">
            <div className="p-2 bg-indigo-100 text-indigo-700 rounded-lg">
              <Sparkles className="w-5 h-5" />
            </div>
            <div>
              <h3 className="text-sm font-bold text-zu-text">
                {isRtl ? 'المساعد التحليلي متعدد الوكلاء (استشاري فقط) ومراجعة مدير الجودة' : 'Multi-Agent AI Advisory & Quality Manager Review'}
              </h3>
              <p className="text-xs text-zu-text-muted">
                {audit.organizationalUnitNameAr} — {audit.standardCode} ({effectiveAuditStatus})
              </p>
            </div>
          </div>
          <button onClick={onClose} className="p-1.5 rounded-lg text-zu-text-muted hover:text-zu-text hover:bg-slate-100">
            <X className="w-4 h-4" />
          </button>
        </div>

        <div className="p-5 overflow-y-auto flex-1 space-y-4 text-xs">
          {/* Governance Boundary Notice */}
          <div className="p-3 rounded-xl border border-indigo-200 bg-indigo-50/70 text-indigo-950 flex items-start gap-2.5">
            <AlertTriangle className="w-4 h-4 text-indigo-600 shrink-0 mt-0.5" />
            <div>
              <span className="font-bold block">
                {isRtl ? 'ضابط حوكمة: مخرجات استشارية — الصلاحية الكاملة لمدير الجودة' : 'Governance Control: Strictly Advisory Output'}
              </span>
              <span className="text-[11px] text-indigo-900">
                {isRtl
                  ? 'يحلل النظام المحلي الأدلة المجتازة للفحص الأمني (Passed) والسياسات الفعالة فقط، ولا يغير حالة التدقيق أو يغلقه تلقائياً. القرار النهائي يصدر باعتماد مدير الجودة أو تعديله المسبب.'
                  : 'Local air-gapped agents analyze security-passed evidence & active policies only. AI never modifies formal audit state or closes an audit.'}
              </span>
            </div>
          </div>

          {isClosedAudit && (
            <div className="p-3 rounded-xl border border-slate-300 bg-slate-100 text-slate-800 flex items-center gap-2 font-semibold">
              <Lock className="w-4 h-4 text-slate-600 shrink-0" />
              <span>
                {isRtl
                  ? 'عملية التدقيق مغلقة رسمياً (Closed) — لوحة المساعد الذكي ومراجعات مدير الجودة للقراءة فقط.'
                  : 'This audit is Closed — AI execution and Quality Manager draft decisions are disabled (read-only).'}
              </span>
            </div>
          )}

          {/* Service Health + Trigger Bar */}
          <div className="p-4 rounded-xl border border-zu-border bg-slate-50 space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex flex-wrap items-center gap-2">
                {status?.isOnline ? (
                  <span className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full bg-emerald-50 border border-emerald-200 text-emerald-700 font-semibold">
                    <Wifi className="w-3.5 h-3.5" />
                    {isRtl ? `الخدمة متصلة (${status.configuredModel || 'Ollama'})` : `AI Service Online (${status.configuredModel})`}
                    {!status.ollamaModelReady && (
                      <span className="text-amber-700 ms-1">
                        — {isRtl ? 'وضع احتياطي RULE_GUARD (النموذج غير جاهز)' : 'Fallback MODE'}
                      </span>
                    )}
                  </span>
                ) : (
                  <span className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full bg-amber-50 border border-amber-200 text-amber-800 font-semibold">
                    <WifiOff className="w-3.5 h-3.5" />
                    {isRtl ? 'خدمة AI غير متصلة — يمكنك متابعة المراجعة والتدقيق يدوياً' : 'AI Service Offline — Manual workflow unaffected'}
                  </span>
                )}
                <span className="px-2 py-0.5 rounded bg-slate-200/80 text-slate-700 font-mono text-[10px]" dir="ltr">
                  State: {operationalState}
                </span>
              </div>

              <button
                onClick={handleRunAnalysis}
                disabled={isClosedAudit || analyzing || !status?.isOnline}
                className="px-4 py-2 rounded-lg bg-indigo-600 text-white font-semibold hover:bg-indigo-700 disabled:opacity-50 disabled:cursor-not-allowed flex items-center gap-1.5"
              >
                <RefreshCw className={`w-3.5 h-3.5 ${analyzing ? 'animate-spin' : ''}`} />
                <span>{analyzing ? (isRtl ? 'جاري التحليل متعدد الوكلاء...' : 'Running Analysis...') : (isRtl ? 'تشغيل التحليل الاستشاري (AI)' : 'Run Advisory Analysis')}</span>
              </button>
            </div>

            <div>
              <label className="block font-semibold text-zu-text-muted mb-1">
                {isRtl ? 'مقتطفات أو ملاحظات أدلة إضافية للتحليل (اختياري):' : 'Supplemental Evidence Excerpt (Optional):'}
              </label>
              <textarea
                rows={2}
                value={supplementalText}
                disabled={isClosedAudit}
                onChange={e => setSupplementalText(e.target.value)}
                placeholder={isRtl ? 'أضف نصوص أو ملخصات وثائق معتمدة لمقارنتها مع بنود المعيار...' : 'Paste excerpt from approved documents for AI gap analysis...'}
                className="w-full p-2 rounded-lg border border-zu-border bg-white disabled:bg-slate-100"
              />
            </div>
          </div>

          {error && (
            <div className="p-3 bg-rose-50 border border-rose-200 rounded-xl text-rose-800">{error}</div>
          )}

          {/* Extraction warnings / agent errors */}
          {extractionWarnings.length > 0 && (
            <div className="p-3 bg-amber-50 border border-amber-200 rounded-xl text-amber-900 space-y-1">
              <div className="font-bold">{isRtl ? 'تنبيهات استخراج الأدلة:' : 'Evidence Extraction Warnings:'}</div>
              {extractionWarnings.map((w, idx) => (
                <div key={idx} className="text-[11px]">• {w}</div>
              ))}
            </div>
          )}
          {agentErrors.length > 0 && (
            <div className="p-3 bg-rose-50 border border-rose-200 rounded-xl text-rose-900 space-y-1">
              <div className="font-bold">{isRtl ? 'أخطاء تشغيلية مرصودة في الوكلاء:' : 'Agent Runtime Errors:'}</div>
              {agentErrors.map((e, idx) => (
                <div key={idx} className="text-[11px] font-mono" dir="ltr">• {e}</div>
              ))}
            </div>
          )}

          {/* Draft Results & QM Review Controls */}
          {loading ? (
            <div className="p-8 text-center text-zu-text-muted">
              <RefreshCw className="w-5 h-5 animate-spin mx-auto mb-2" />
              {isRtl ? 'جاري تحميل المسودات...' : 'Loading drafts...'}
            </div>
          ) : !bundle || bundle.drafts.length === 0 ? (
            <div className="p-10 text-center bg-white border border-dashed border-zu-border rounded-xl space-y-2">
              <FileSearch className="w-9 h-9 text-zu-text-muted mx-auto" />
              <p className="font-bold text-zu-text">{isRtl ? 'لا توجد مسودات تحليلية محفوظة لهذا التدقيق بعد' : 'No AI advisory drafts generated yet'}</p>
              <p className="text-zu-text-muted">{isRtl ? 'اضغط "تشغيل التحليل الاستشاري" عندما تكون الخدمة المحلية متصلة.' : 'Click Run Advisory Analysis when the local AI service is online.'}</p>
            </div>
          ) : (
            <div className="space-y-3">
              <div className="flex flex-wrap items-center justify-between gap-2 text-[11px] text-zu-text-muted px-1">
                <span>
                  {isRtl
                    ? `آخر تشغيل: ${bundle.lastRunSessionId || '-'} | الحالة: ${bundle.executionStatus || (bundle.degradedMode ? 'DEGRADED_NO_LLM' : 'COMPLETED')} | LLM: ${bundle.usedLlmInference ? 'نعم' : 'لا'} | المسودات: ${bundle.drafts.length}`
                    : `Run: ${bundle.lastRunSessionId || '-'} | Exec: ${bundle.executionStatus || '-'} | LLM: ${bundle.usedLlmInference ? 'Yes' : 'No'} | Drafts: ${bundle.drafts.length}`}
                </span>
                <div className="flex items-center gap-2">
                  <span className="font-mono" dir="ltr">
                    Models: {bundle.usedModelNames.join(', ') || 'RULE_GUARD'}
                  </span>
                  {traces.length > 0 && (
                    <button
                      type="button"
                      onClick={() => setShowTraces(prev => !prev)}
                      className="inline-flex items-center gap-1 px-2 py-0.5 rounded border border-zu-border bg-white text-zu-text hover:bg-slate-50"
                    >
                      <span>{isRtl ? `سجل الوكلاء (${traces.length})` : `Agent Traces (${traces.length})`}</span>
                      {showTraces ? <ChevronUp className="w-3 h-3" /> : <ChevronDown className="w-3 h-3" />}
                    </button>
                  )}
                </div>
              </div>

              {showTraces && traces.length > 0 && (
                <div className="p-3 rounded-xl border border-zu-border bg-slate-50 space-y-1.5 max-h-48 overflow-y-auto">
                  <div className="font-bold text-[11px] text-zu-text">
                    {isRtl ? 'تسلسل تنفيذ الوكلاء متعددي المراحل:' : 'Multi-Agent Execution Trace Timeline:'}
                  </div>
                  {traces.map(tr => (
                    <div key={tr.id || `${tr.sequenceNumber}-${tr.traceId}`} className="flex flex-wrap items-center justify-between gap-2 text-[11px] bg-white px-2.5 py-1.5 rounded border border-zu-border/70">
                      <span className="font-mono font-semibold text-indigo-800" dir="ltr">
                        #{tr.sequenceNumber} {tr.agentRole} [{tr.agentStatus}]
                      </span>
                      <span className="font-mono text-zu-text-muted" dir="ltr">
                        {tr.modelName || 'RULE_GUARD'} • {tr.executionTimeMs.toFixed(1)}ms
                        {tr.criticVerdict ? ` • ${tr.criticVerdict}` : ''}
                      </span>
                    </div>
                  ))}
                </div>
              )}

              {bundle.drafts.map(draft => {
                const catStyle = CONCLUSION_BADGES[draft.aiConclusionCategory] || { labelAr: draft.aiConclusionCategory, cls: 'bg-slate-100 text-slate-700 border-slate-200' };
                const activeModeForDraft = activeActionMode?.draftId === draft.draftId ? activeActionMode.mode : null;
                const formalChecked = !!recordFormalByDraftId[draft.draftId];
                return (
                  <div key={draft.draftId} className="p-4 rounded-xl border border-zu-border bg-white shadow-2xs space-y-2.5">
                    <div className="flex flex-wrap items-start justify-between gap-2">
                      <div>
                        <span className="font-mono text-[11px] font-bold text-zu-primary" dir="ltr">
                          {draft.itemCode} ({draft.clauseReference})
                        </span>
                        <h4 className="font-bold text-zu-text mt-0.5">{draft.criteriaText}</h4>
                      </div>
                      <div className="flex flex-wrap items-center gap-1.5">
                        <span className={`px-2 py-0.5 rounded-full text-[10px] font-semibold border ${catStyle.cls}`}>
                          {catStyle.labelAr}
                        </span>
                        <span className={`px-2 py-0.5 rounded-full text-[10px] font-semibold border ${
                          draft.qmDecisionStatus === 'Accepted' || draft.qmDecisionStatus === 'EditedAndAccepted'
                            ? 'bg-emerald-100 text-emerald-800 border-emerald-300'
                            : draft.qmDecisionStatus === 'Overridden'
                              ? 'bg-blue-100 text-blue-800 border-blue-300'
                              : draft.qmDecisionStatus === 'Rejected'
                                ? 'bg-rose-100 text-rose-800 border-rose-300'
                                : 'bg-amber-50 text-amber-800 border-amber-200'
                        }`}>
                          {isRtl ? 'قرار الجودة:' : 'QM:'} {draft.qmDecisionStatus}
                          {draft.qmFinalCategory && draft.qmDecisionStatus !== 'PendingReview' ? ` (${draft.qmFinalCategory})` : ''}
                        </span>
                      </div>
                    </div>

                    <div className="bg-zu-subtle/50 p-2.5 rounded-lg border border-zu-border/50 space-y-1">
                      <span className="text-[10px] font-semibold text-zu-text-muted block">
                        {isRtl ? 'صياغة الذكاء الاصطناعي الأصلية (محفوظة غير قابلة للتعديل):' : 'Immutable AI Advisory Summary:'}
                      </span>
                      <p className="text-zu-text leading-relaxed">{draft.summaryAr}</p>
                    </div>

                    {draft.qmEditedSummaryAr && (
                      <div className="bg-emerald-50/70 p-2.5 rounded-lg border border-emerald-200 space-y-1">
                        <span className="text-[10px] font-semibold text-emerald-900 block">
                          {isRtl ? 'الصياغة المعتمدة والمعدلة من مدير الجودة:' : 'Quality Manager Edited Summary:'}
                        </span>
                        <p className="text-emerald-950 leading-relaxed">{draft.qmEditedSummaryAr}</p>
                      </div>
                    )}

                    {draft.matchedLocators.length > 0 && (
                      <div className="text-[11px] text-emerald-900 bg-emerald-50/50 p-2 rounded-lg border border-emerald-200/60">
                        <span className="font-bold">{isRtl ? 'الشاهد المستخرج:' : 'Matched Citation:'} </span>
                        <span className="font-mono">{draft.matchedLocators[0].originalFilename}</span> — "{draft.matchedLocators[0].verbatimText}"
                      </div>
                    )}

                    {draft.qmOverrideReason && (
                      <div className="text-[11px] text-blue-900 bg-blue-50/50 p-2 rounded-lg border border-blue-200">
                        <span className="font-bold">{isRtl ? 'مبرر/سبب قرار مدير الجودة:' : 'QM Decision Rationale:'} </span>
                        {draft.qmOverrideReason}
                      </div>
                    )}

                    {/* QM Action Controls */}
                    <div className="pt-2 border-t border-zu-border/60 flex flex-wrap items-center justify-between gap-2">
                      <label className="inline-flex items-center gap-1.5 text-[11px] text-zu-text-muted cursor-pointer">
                        <input
                          type="checkbox"
                          disabled={isClosedAudit}
                          checked={formalChecked}
                          onChange={e =>
                            setRecordFormalByDraftId(prev => ({
                              ...prev,
                              [draft.draftId]: e.target.checked
                            }))
                          }
                        />
                        <span>{isRtl ? 'ترحيل كمخالفة/ملاحظة رسمية في سجل التدقيق عند الاعتماد' : 'Promote to formal finding in audit storage when accepted'}</span>
                      </label>

                      <div className="flex flex-wrap items-center gap-1.5">
                        <button
                          disabled={isClosedAudit || submittingDecisionId === draft.draftId}
                          onClick={() => handleDecision(draft, 'Accept', formalChecked)}
                          className="px-3 py-1 rounded-lg bg-emerald-600 text-white font-semibold hover:bg-emerald-700 disabled:opacity-50 flex items-center gap-1"
                        >
                          <CheckCircle2 className="w-3.5 h-3.5" />
                          <span>{isRtl ? 'اعتماد التوصية' : 'Accept Draft'}</span>
                        </button>
                        <button
                          disabled={isClosedAudit}
                          onClick={() => {
                            if (activeModeForDraft === 'EditAndAccept') {
                              setActiveActionMode(null);
                            } else {
                              setActiveActionMode({ draftId: draft.draftId, mode: 'EditAndAccept' });
                              setEditedSummaryAr(draft.qmEditedSummaryAr || draft.summaryAr);
                              setOverrideReason('');
                            }
                          }}
                          className="px-3 py-1 rounded-lg border border-teal-300 bg-teal-50 text-teal-800 font-semibold hover:bg-teal-100 disabled:opacity-50 flex items-center gap-1"
                        >
                          <FilePenLine className="w-3.5 h-3.5" />
                          <span>{isRtl ? 'تعديل الصياغة والاعتماد' : 'Edit & Accept'}</span>
                        </button>
                        <button
                          disabled={isClosedAudit}
                          onClick={() => {
                            if (activeModeForDraft === 'Override') {
                              setActiveActionMode(null);
                            } else {
                              setActiveActionMode({ draftId: draft.draftId, mode: 'Override' });
                              setOverrideCategory(draft.aiConclusionCategory === 'NON_CONFORMING' ? 'CONFORMING' : 'NON_CONFORMING');
                              setOverrideReason('');
                            }
                          }}
                          className="px-3 py-1 rounded-lg border border-blue-300 bg-blue-50 text-blue-800 font-semibold hover:bg-blue-100 disabled:opacity-50 flex items-center gap-1"
                        >
                          <Edit3 className="w-3.5 h-3.5" />
                          <span>{isRtl ? 'تعديل بمبرر (Override)' : 'Override'}</span>
                        </button>
                        <button
                          disabled={isClosedAudit || submittingDecisionId === draft.draftId}
                          onClick={() => {
                            if (activeModeForDraft === 'Reject') {
                              setActiveActionMode(null);
                            } else {
                              setActiveActionMode({ draftId: draft.draftId, mode: 'Reject' });
                              setOverrideReason('');
                            }
                          }}
                          className="px-3 py-1 rounded-lg border border-rose-300 bg-rose-50 text-rose-700 font-semibold hover:bg-rose-100 disabled:opacity-50 flex items-center gap-1"
                        >
                          <XCircle className="w-3.5 h-3.5" />
                          <span>{isRtl ? 'رفض المسودة' : 'Reject'}</span>
                        </button>
                      </div>
                    </div>

                    {activeModeForDraft === 'EditAndAccept' && (
                      <div className="p-3 bg-teal-50/70 border border-teal-200 rounded-lg space-y-2">
                        <textarea
                          rows={2}
                          value={editedSummaryAr}
                          onChange={e => setEditedSummaryAr(e.target.value)}
                          placeholder={isRtl ? 'الصياغة المعدلة المعتمدة (إلزامي)...' : 'Edited authoritative summary (required)...'}
                          className="w-full p-2 rounded-lg border border-teal-300 bg-white"
                        />
                        <input
                          value={overrideReason}
                          onChange={e => setOverrideReason(e.target.value)}
                          placeholder={isRtl ? 'مبرر تعديل الصياغة (إلزامي)...' : 'Mandatory rationale for editing wording...'}
                          className="w-full p-2 rounded-lg border border-teal-300 bg-white"
                        />
                        <div className="flex justify-end gap-2">
                          <button
                            onClick={() => setActiveActionMode(null)}
                            className="px-3 py-1 rounded border border-slate-300 bg-white"
                          >
                            {isRtl ? 'إلغاء' : 'Cancel'}
                          </button>
                          <button
                            disabled={!editedSummaryAr.trim() || !overrideReason.trim() || submittingDecisionId === draft.draftId}
                            onClick={() => handleDecision(draft, 'EditAndAccept', formalChecked)}
                            className="px-3 py-1 rounded bg-teal-600 text-white font-semibold disabled:opacity-50"
                          >
                            {isRtl ? 'حفظ الصياغة واعتماد المسودة' : 'Save Edit & Accept'}
                          </button>
                        </div>
                      </div>
                    )}

                    {activeModeForDraft === 'Override' && (
                      <div className="p-3 bg-blue-50/70 border border-blue-200 rounded-lg space-y-2">
                        <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
                          <select
                            value={overrideCategory}
                            onChange={e => setOverrideCategory(e.target.value)}
                            className="p-2 rounded-lg border border-blue-300 bg-white font-semibold"
                          >
                            <option value="CONFORMING">CONFORMING (مطابق)</option>
                            <option value="NON_CONFORMING">NON_CONFORMING (عدم مطابقة)</option>
                            <option value="OBSERVATION">OBSERVATION (ملاحظة)</option>
                            <option value="OPPORTUNITY_FOR_IMPROVEMENT">OPPORTUNITY_FOR_IMPROVEMENT (فرصة تحسين)</option>
                            <option value="NOT_APPLICABLE">NOT_APPLICABLE (غير مطبق)</option>
                          </select>
                          <input
                            value={overrideReason}
                            onChange={e => setOverrideReason(e.target.value)}
                            placeholder={isRtl ? 'مبرر مدير الجودة (إلزامي)...' : 'Mandatory QM override rationale...'}
                            className="p-2 rounded-lg border border-blue-300 bg-white"
                          />
                        </div>
                        <div className="flex justify-end gap-2">
                          <button
                            onClick={() => setActiveActionMode(null)}
                            className="px-3 py-1 rounded border border-slate-300 bg-white"
                          >
                            {isRtl ? 'إلغاء' : 'Cancel'}
                          </button>
                          <button
                            disabled={!overrideReason.trim() || submittingDecisionId === draft.draftId}
                            onClick={() => handleDecision(draft, 'Override', formalChecked)}
                            className="px-3 py-1 rounded bg-blue-600 text-white font-semibold disabled:opacity-50"
                          >
                            {isRtl ? 'حفظ التعديل المسبب' : 'Save Override'}
                          </button>
                        </div>
                      </div>
                    )}

                    {activeModeForDraft === 'Reject' && (
                      <div className="p-3 bg-rose-50/70 border border-rose-200 rounded-lg space-y-2">
                        <input
                          value={overrideReason}
                          onChange={e => setOverrideReason(e.target.value)}
                          placeholder={isRtl ? 'سبب رفض مسودة الذكاء الاصطناعي (إلزامي)...' : 'Mandatory rejection reason...'}
                          className="w-full p-2 rounded-lg border border-rose-300 bg-white"
                        />
                        <div className="flex justify-end gap-2">
                          <button
                            onClick={() => setActiveActionMode(null)}
                            className="px-3 py-1 rounded border border-slate-300 bg-white"
                          >
                            {isRtl ? 'إلغاء' : 'Cancel'}
                          </button>
                          <button
                            disabled={!overrideReason.trim() || submittingDecisionId === draft.draftId}
                            onClick={() => handleDecision(draft, 'Reject', false)}
                            className="px-3 py-1 rounded bg-rose-600 text-white font-semibold disabled:opacity-50"
                          >
                            {isRtl ? 'تأكيد الرفض المسبب' : 'Confirm Reject'}
                          </button>
                        </div>
                      </div>
                    )}
                  </div>
                );
              })}
            </div>
          )}
        </div>
      </div>
    </div>
  );
};

