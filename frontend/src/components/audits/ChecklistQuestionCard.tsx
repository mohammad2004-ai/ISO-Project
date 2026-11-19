import React, { useEffect, useState } from 'react';
import { CheckCircle2, XCircle, HelpCircle, AlertTriangle, Plus, Save } from 'lucide-react';
import type {
  AuditChecklistQuestionStateDto,
  AuditFindingType,
  ChecklistAssessmentStatus,
  CreateChecklistQuestionFindingRequest,
  UpdateChecklistQuestionAssessmentRequest
} from '../../types/api';

interface ChecklistQuestionCardProps {
  question: AuditChecklistQuestionStateDto;
  canMutate: boolean;
  isRtl: boolean;
  onSaveAssessment: (questionId: string, req: UpdateChecklistQuestionAssessmentRequest) => Promise<void>;
  onCreateFinding: (questionId: string, req: CreateChecklistQuestionFindingRequest) => Promise<void>;
}

const FINDING_TYPES: { value: AuditFindingType; ar: string; en: string }[] = [
  { value: 'NonConformance', ar: 'عدم مطابقة (NC)', en: 'Non-Conformance' },
  { value: 'MajorNonConformance', ar: 'عدم مطابقة جسيم (Major NC)', en: 'Major Non-Conformance' },
  { value: 'MinorNonConformance', ar: 'عدم مطابقة بسيط (Minor NC)', en: 'Minor Non-Conformance' },
  { value: 'Observation', ar: 'ملاحظة تدقيق (Observation)', en: 'Observation' },
  { value: 'OpportunityForImprovement', ar: 'فرصة للتحسين (OFI)', en: 'Opportunity for Improvement' }
];

export const ChecklistQuestionCard: React.FC<ChecklistQuestionCardProps> = ({
  question,
  canMutate,
  isRtl,
  onSaveAssessment,
  onCreateFinding
}) => {
  const [status, setStatus] = useState<ChecklistAssessmentStatus>(
    (question.assessmentStatus as ChecklistAssessmentStatus) || 'NotAssessed'
  );
  const [observation, setObservation] = useState<string>(question.auditorObservation || '');
  const [saving, setSaving] = useState<boolean>(false);

  const [showFindingForm, setShowFindingForm] = useState<boolean>(false);
  const [findingType, setFindingType] = useState<AuditFindingType>('NonConformance');
  const [findingDesc, setFindingDesc] = useState<string>('');
  const [dueDate, setDueDate] = useState<string>('');
  const [savingFinding, setSavingFinding] = useState<boolean>(false);
  const [localError, setLocalError] = useState<string | null>(null);

  useEffect(() => {
    setStatus((question.assessmentStatus as ChecklistAssessmentStatus) || 'NotAssessed');
    setObservation(question.auditorObservation || '');
  }, [question.questionId, question.assessmentStatus, question.auditorObservation]);

  const handleSave = async () => {
    setSaving(true);
    setLocalError(null);
    try {
      await onSaveAssessment(question.questionId, {
        assessmentStatus: status,
        auditorObservation: observation.trim() || null
      });
    } catch (err: any) {
      setLocalError(err.message || (isRtl ? 'تعذر حفظ التقييم.' : 'Failed to save assessment.'));
    } finally {
      setSaving(false);
    }
  };

  const handleLogFinding = async () => {
    if (findingDesc.trim().length < 10) {
      setLocalError(isRtl ? 'وصف الملاحظة يجب ألا يقل عن 10 أحرف.' : 'Description must be at least 10 characters.');
      return;
    }
    setSavingFinding(true);
    setLocalError(null);
    try {
      await onCreateFinding(question.questionId, {
        findingType,
        description: findingDesc.trim(),
        responseDueDate: dueDate || null
      });
      setFindingDesc('');
      setDueDate('');
      setShowFindingForm(false);
    } catch (err: any) {
      setLocalError(err.message || (isRtl ? 'تعذر تسجيل الملاحظة.' : 'Failed to create finding.'));
    } finally {
      setSavingFinding(false);
    }
  };

  const statusBadgeClass =
    question.assessmentStatus === 'مطابق'
      ? 'bg-emerald-100 text-emerald-800 border-emerald-300'
      : question.assessmentStatus === 'غير مطابق'
        ? 'bg-rose-100 text-rose-800 border-rose-300'
        : 'bg-slate-100 text-slate-700 border-slate-300';

  return (
    <div
      data-testid={`checklist-question-${question.questionCode}`}
      className="p-3.5 rounded-xl border border-zu-border bg-white space-y-2.5"
    >
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div className="space-y-1 flex-1 min-w-[220px]">
          <div className="flex flex-wrap items-center gap-1.5">
            <span className="px-2 py-0.5 rounded bg-slate-900 text-white text-[10px] font-mono" dir="ltr">
              #{question.sequenceGlobal} · {question.questionCode}
            </span>
            <span className={`px-2 py-0.5 rounded border text-[10px] font-bold ${statusBadgeClass}`}>
              {question.assessmentStatus}
            </span>
            {question.isoClauseHint && (
              <span
                className="px-2 py-0.5 rounded bg-amber-50 border border-amber-200 text-amber-900 text-[10px]"
                title={isRtl ? 'إشارة استرشادية اختيارية للأيزو وليست معياراً ملزماً لقائمة التحقق' : 'Advisory ISO hint only — separate from ISO normative clauses'}
              >
                {isRtl ? 'إشارة أيزو استشارية (غير ملزمة):' : 'Advisory ISO hint (Non-normative):'}{' '}
                <span className="font-mono" dir="ltr">{question.isoClauseHint}</span>
              </span>
            )}
          </div>
          <p className="text-xs font-semibold text-zu-text leading-relaxed">{question.questionTextAr}</p>
          {question.questionTextEn && (
            <p dir="ltr" className="text-[11px] text-zu-text-muted leading-relaxed">
              {question.questionTextEn}
            </p>
          )}
        </div>

        {canMutate && (
          <div className="flex items-center gap-1 shrink-0" role="group" aria-label={`Status for ${question.questionCode}`}>
            {(['مطابق', 'غير مطابق', 'NotAssessed'] as ChecklistAssessmentStatus[]).map(opt => {
              const active = status === opt;
              const style =
                opt === 'مطابق'
                  ? active
                    ? 'bg-emerald-600 text-white border-emerald-600'
                    : 'bg-white text-emerald-700 border-emerald-300 hover:bg-emerald-50'
                  : opt === 'غير مطابق'
                    ? active
                      ? 'bg-rose-600 text-white border-rose-600'
                      : 'bg-white text-rose-700 border-rose-300 hover:bg-rose-50'
                    : active
                      ? 'bg-slate-700 text-white border-slate-700'
                      : 'bg-white text-slate-700 border-slate-300 hover:bg-slate-50';
              return (
                <button
                  key={opt}
                  type="button"
                  onClick={() => setStatus(opt)}
                  className={`px-2 py-1 rounded-lg border text-[11px] font-bold flex items-center gap-1 transition-colors ${style}`}
                >
                  {opt === 'مطابق' && <CheckCircle2 className="w-3 h-3" />}
                  {opt === 'غير مطابق' && <XCircle className="w-3 h-3" />}
                  {opt === 'NotAssessed' && <HelpCircle className="w-3 h-3" />}
                  <span>{opt}</span>
                </button>
              );
            })}
          </div>
        )}
      </div>

      {/* Required Evidence Pills */}
      {question.requiredEvidenceCodes.length > 0 && (
        <div className="flex flex-wrap items-center gap-1 text-[10px]">
          <span className="text-zu-text-muted font-semibold">
            {isRtl ? 'الأدلة المرتبطة:' : 'Required Evidence:'}
          </span>
          {question.requiredEvidenceCodes.map(code => (
            <span key={code} dir="ltr" className="px-1.5 py-0.5 rounded bg-blue-50 border border-blue-200 text-blue-800 font-mono">
              {code}
            </span>
          ))}
        </div>
      )}

      {/* Auditor Observation + Save */}
      <div className="flex flex-col sm:flex-row gap-2">
        <input
          value={observation}
          onChange={e => setObservation(e.target.value)}
          disabled={!canMutate || saving}
          placeholder={isRtl ? 'ملاحظات المدقق / التوثيق الميداني...' : 'Auditor observation notes...'}
          className="flex-1 p-1.5 border border-zu-border rounded-lg text-[11px] bg-slate-50 focus:bg-white disabled:opacity-60"
        />
        {canMutate && (
          <div className="flex items-center gap-1.5 shrink-0">
            <button
              type="button"
              onClick={handleSave}
              disabled={saving}
              data-testid={`save-question-${question.questionCode}`}
              className="px-3 py-1.5 rounded-lg bg-zu-primary hover:bg-zu-primary-dark text-white text-[11px] font-bold flex items-center gap-1 disabled:opacity-50"
            >
              <Save className="w-3.5 h-3.5" />
              <span>{saving ? '...' : (isRtl ? 'حفظ التقييم' : 'Save')}</span>
            </button>
            <button
              type="button"
              onClick={() => setShowFindingForm(!showFindingForm)}
              className="px-2.5 py-1.5 rounded-lg border border-rose-300 bg-rose-50 hover:bg-rose-100 text-rose-800 text-[11px] font-bold flex items-center gap-1"
            >
              <Plus className="w-3.5 h-3.5" />
              <span>{isRtl ? 'ملاحظة / CAP' : 'Log Finding'}</span>
            </button>
          </div>
        )}
      </div>

      {localError && (
        <div className="p-2 rounded bg-rose-50 border border-rose-200 text-rose-800 text-[11px] flex items-center gap-1.5">
          <AlertTriangle className="w-3.5 h-3.5 shrink-0" />
          <span>{localError}</span>
        </div>
      )}

      {/* Inline Log Finding Drawer */}
      {showFindingForm && canMutate && (
        <div className="p-2.5 rounded-lg border border-rose-200 bg-rose-50/40 space-y-2 text-[11px]">
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
            <select
              value={findingType}
              onChange={e => setFindingType(e.target.value as AuditFindingType)}
              className="p-1.5 border border-zu-border rounded bg-white"
            >
              {FINDING_TYPES.map(ft => (
                <option key={ft.value} value={ft.value}>
                  {isRtl ? ft.ar : ft.en}
                </option>
              ))}
            </select>
            <input
              type="date"
              value={dueDate}
              onChange={e => setDueDate(e.target.value)}
              dir="ltr"
              className="p-1.5 border border-zu-border rounded bg-white"
            />
          </div>
          <textarea
            rows={2}
            value={findingDesc}
            onChange={e => setFindingDesc(e.target.value)}
            placeholder={isRtl ? 'وصف حالة عدم المطابقة أو الملاحظة (≥ 10 أحرف)...' : 'Finding description (>= 10 chars)...'}
            className="w-full p-1.5 border border-zu-border rounded bg-white"
          />
          <div className="flex justify-end gap-2">
            <button
              type="button"
              onClick={() => setShowFindingForm(false)}
              className="px-2.5 py-1 rounded border border-zu-border bg-white"
            >
              {isRtl ? 'إلغاء' : 'Cancel'}
            </button>
            <button
              type="button"
              onClick={handleLogFinding}
              disabled={savingFinding}
              className="px-3 py-1 rounded bg-rose-600 hover:bg-rose-700 text-white font-bold disabled:opacity-50"
            >
              {savingFinding ? '...' : (isRtl ? 'تسجيل وربط بالسؤال' : 'Create Finding')}
            </button>
          </div>
        </div>
      )}

      {/* Linked Findings List */}
      {question.linkedFindings.length > 0 && (
        <div className="pt-1 space-y-1">
          {question.linkedFindings.map(lf => (
            <div key={lf.findingId} className="p-2 rounded bg-rose-50/60 border border-rose-200 text-[11px] flex flex-wrap items-center justify-between gap-2">
              <span className="font-semibold text-rose-900">
                [{lf.findingType}] {lf.description}
              </span>
              <span className="px-1.5 py-0.5 rounded bg-white border border-rose-200 font-mono text-[10px]">
                {lf.findingStatus}{lf.capActionState ? ` · CAP: ${lf.capActionState}` : ''}
              </span>
            </div>
          ))}
        </div>
      )}
    </div>
  );
};

