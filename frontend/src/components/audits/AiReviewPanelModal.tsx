import React, { useEffect, useState } from 'react';
import {
  Sparkles,
  X,
  RefreshCw,
  CheckCircle2,
  Edit3,
  XCircle,
  AlertTriangle,
  Wifi,
  WifiOff,
  FileSearch
} from 'lucide-react';
import type {
  AuditItem,
  AiServiceStatusDto,
  AiAuditDraftBundleDto,
  AiFindingDraftDto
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
  isRtl: boolean;
}

const CONCLUSION_BADGES: Record<string, { labelAr: string; cls: string }> = {
  CONFORMING: { labelAr: 'مطابق (مقترح)', cls: 'bg-emerald-50 text-emerald-700 border-emerald-200' },
  NON_CONFORMING: { labelAr: 'غير مطابق / فجوة (مقترح)', cls: 'bg-rose-50 text-rose-700 border-rose-200' },
  OBSERVATION: { labelAr: 'ملاحظة (مقترحة)', cls: 'bg-amber-50 text-amber-800 border-amber-200' },
  OPPORTUNITY_FOR_IMPROVEMENT: { labelAr: 'فرصة تحسين', cls: 'bg-sky-50 text-sky-700 border-sky-200' },
  EVIDENCE_NOT_PROVIDED: { labelAr: 'لم يُقدَّم دليل', cls: 'bg-slate-100 text-slate-700 border-slate-300' },
  NOT_APPLICABLE: { labelAr: 'غير مطبق', cls: 'bg-slate-50 text-slate-500 border-slate-200' }
};

export const AiReviewPanelModal: React.FC<AiReviewPanelModalProps> = ({
  isOpen,
  onClose,
  audit,
  isRtl
}) => {
  const [status, setStatus] = useState<AiServiceStatusDto | null>(null);
  const [bundle, setBundle] = useState<AiAuditDraftBundleDto | null>(null);
  const [loading, setLoading] = useState<boolean>(false);
  const [analyzing, setAnalyzing] = useState<boolean>(false);
  const [supplementalText, setSupplementalText] = useState<string>('');
  const [error, setError] = useState<string | null>(null);

  // Per-draft QM override form state
  const [overrideTargetId, setOverrideTargetId] = useState<string | null>(null);
  const [overrideCategory, setOverrideCategory] = useState<string>('CONFORMING');
  const [overrideReason, setOverrideReason] = useState<string>('');
  const [recordFormal, setRecordFormal] = useState<boolean>(false);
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
      setOverrideTargetId(null);
      setOverrideReason('');
      loadInitial();
    }
  }, [isOpen, audit?.id]);

  if (!isOpen || !audit) return null;

  const handleRunAnalysis = async () => {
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
    decision: 'Accept' | 'Override' | 'Reject',
    formalFlag: boolean
  ) => {
    setSubmittingDecisionId(draft.draftId);
    setError(null);
    try {
      const updated = await recordQmDraftDecision(audit.id, draft.draftId, {
        decision,
        qmFinalCategory: decision === 'Override' ? overrideCategory : undefined,
        overrideReason: decision === 'Override' ? overrideReason : undefined,
        recordFormalFinding: formalFlag
      });
      setBundle(prev => prev
        ? { ...prev, drafts: prev.drafts.map(d => (d.draftId === updated.draftId ? updated : d)) }
        : prev
      );
      setOverrideTargetId(null);
      setOverrideReason('');
    } catch (err: any) {
      setError(err.message || 'تعذر حفظ قرار مدير الجودة.');
    } finally {
      setSubmittingDecisionId(null);
    }
  };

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
                {audit.organizationalUnitNameAr} — {audit.standardCode} ({audit.currentStatus})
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

          {/* Service Health + Trigger Bar */}
          <div className="p-4 rounded-xl border border-zu-border bg-slate-50 space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2">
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
              </div>

              <button
                onClick={handleRunAnalysis}
                disabled={analyzing || !status?.isOnline}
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
                onChange={e => setSupplementalText(e.target.value)}
                placeholder={isRtl ? 'أضف نصوص أو ملخصات وثائق معتمدة لمقارنتها مع بنود ISO 21001...' : 'Paste excerpt from approved documents for AI gap analysis...'}
                className="w-full p-2 rounded-lg border border-zu-border bg-white"
              />
            </div>
          </div>

          {error && (
            <div className="p-3 bg-rose-50 border border-rose-200 rounded-xl text-rose-800">{error}</div>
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
              <div className="flex flex-wrap items-center justify-between text-[11px] text-zu-text-muted px-1">
                <span>
                  {isRtl ? `آخر تشغيل: ${bundle.lastRunSessionId} | عدد المسودات: ${bundle.drafts.length}` : `Run: ${bundle.lastRunSessionId} | Drafts: ${bundle.drafts.length}`}
                </span>
                <span className="font-mono" dir="ltr">
                  Models: {bundle.usedModelNames.join(', ') || 'RULE_GUARD'}
                </span>
              </div>

              {bundle.drafts.map(draft => {
                const catStyle = CONCLUSION_BADGES[draft.aiConclusionCategory] || { labelAr: draft.aiConclusionCategory, cls: 'bg-slate-100 text-slate-700 border-slate-200' };
                const isOverriding = overrideTargetId === draft.draftId;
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
                          draft.qmDecisionStatus === 'Accepted'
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

                    <p className="text-zu-text leading-relaxed bg-zu-subtle/50 p-2.5 rounded-lg border border-zu-border/50">
                      {draft.summaryAr}
                    </p>

                    {draft.matchedLocators.length > 0 && (
                      <div className="text-[11px] text-emerald-900 bg-emerald-50/50 p-2 rounded-lg border border-emerald-200/60">
                        <span className="font-bold">{isRtl ? 'الشاهد المستخرج:' : 'Matched Citation:'} </span>
                        <span className="font-mono">{draft.matchedLocators[0].originalFilename}</span> — "{draft.matchedLocators[0].verbatimText}"
                      </div>
                    )}

                    {draft.qmOverrideReason && (
                      <div className="text-[11px] text-blue-900 bg-blue-50/50 p-2 rounded-lg border border-blue-200">
                        <span className="font-bold">{isRtl ? 'مبرر التعديل المعتمد:' : 'QM Override Rationale:'} </span>
                        {draft.qmOverrideReason}
                      </div>
                    )}

                    {/* QM Action Controls */}
                    <div className="pt-2 border-t border-zu-border/60 flex flex-wrap items-center justify-between gap-2">
                      <label className="inline-flex items-center gap-1.5 text-[11px] text-zu-text-muted cursor-pointer">
                        <input
                          type="checkbox"
                          checked={recordFormal}
                          onChange={e => setRecordFormal(e.target.checked)}
                        />
                        <span>{isRtl ? 'تسجيل كمخالفة/ملاحظة رسمية عند الاعتماد لغير المطابق' : 'Record formal PG finding if Non-Conforming/Observation'}</span>
                      </label>

                      <div className="flex flex-wrap items-center gap-1.5">
                        <button
                          disabled={submittingDecisionId === draft.draftId}
                          onClick={() => handleDecision(draft, 'Accept', recordFormal)}
                          className="px-3 py-1 rounded-lg bg-emerald-600 text-white font-semibold hover:bg-emerald-700 disabled:opacity-50 flex items-center gap-1"
                        >
                          <CheckCircle2 className="w-3.5 h-3.5" />
                          <span>{isRtl ? 'اعتماد التوصية' : 'Accept Draft'}</span>
                        </button>
                        <button
                          onClick={() => {
                            setOverrideTargetId(isOverriding ? null : draft.draftId);
                            setOverrideCategory(draft.aiConclusionCategory === 'NON_CONFORMING' ? 'CONFORMING' : 'NON_CONFORMING');
                          }}
                          className="px-3 py-1 rounded-lg border border-blue-300 bg-blue-50 text-blue-800 font-semibold hover:bg-blue-100 flex items-center gap-1"
                        >
                          <Edit3 className="w-3.5 h-3.5" />
                          <span>{isRtl ? 'تعديل بمبرر (Override)' : 'Override'}</span>
                        </button>
                        <button
                          disabled={submittingDecisionId === draft.draftId}
                          onClick={() => handleDecision(draft, 'Reject', false)}
                          className="px-3 py-1 rounded-lg border border-rose-300 bg-rose-50 text-rose-700 font-semibold hover:bg-rose-100 disabled:opacity-50 flex items-center gap-1"
                        >
                          <XCircle className="w-3.5 h-3.5" />
                          <span>{isRtl ? 'رفض المسودة' : 'Reject'}</span>
                        </button>
                      </div>
                    </div>

                    {isOverriding && (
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
                            onClick={() => setOverrideTargetId(null)}
                            className="px-3 py-1 rounded border border-slate-300 bg-white"
                          >
                            {isRtl ? 'إلغاء' : 'Cancel'}
                          </button>
                          <button
                            disabled={!overrideReason.trim() || submittingDecisionId === draft.draftId}
                            onClick={() => handleDecision(draft, 'Override', recordFormal)}
                            className="px-3 py-1 rounded bg-blue-600 text-white font-semibold disabled:opacity-50"
                          >
                            {isRtl ? 'حفظ التعديل المسبب' : 'Save Override'}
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

