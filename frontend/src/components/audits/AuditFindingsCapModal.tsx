import React, { useEffect, useState } from 'react';
import { isOperationalEntityUnit } from '../../entities/entityExperiences';
import {
  X,
  AlertOctagon,
  Plus,
  CheckCircle2,
  AlertTriangle,
  RefreshCw,
  ChevronDown,
  ChevronUp,
  History,
  Lock,
  Send
} from 'lucide-react';
import type {
  AuditItem,
  AuditFindingItemDto,
  AuditFindingType,
  CandidateUser,
  IsoStandardCatalogDto,
  CapProjectionDto,
  CapEventItemDto,
  EvidenceVersionDto,
  AuditChecklistWorkspaceDto
} from '../../types/api';
import {
  fetchAuditFindings,
  logAuditFinding,
  fetchStandardCatalog,
  fetchCapProjection,
  rebuildCapProjection,
  fetchCapEvents,
  submitCapEvent,
  fetchAuditEvidenceVersions,
  fetchAuditChecklistWorkspace
} from '../../services/api';

export interface AuditFindingsCapModalProps {
  isOpen: boolean;
  onClose: () => void;
  audit: AuditItem | null;
  isRtl: boolean;
  isQualityManager: boolean;
  candidateUsers: CandidateUser[];
  onUpdated?: () => Promise<void> | void;
}

const FINDING_TYPE_OPTIONS: { value: AuditFindingType; ar: string; en: string }[] = [
  { value: 'MajorNonConformance', ar: 'عدم مطابقة جسيم (Major NC)', en: 'Major Non-Conformance' },
  { value: 'MinorNonConformance', ar: 'عدم مطابقة بسيط (Minor NC)', en: 'Minor Non-Conformance' },
  { value: 'NonConformance', ar: 'عدم مطابقة (Non-Conformance)', en: 'Non-Conformance' },
  { value: 'Observation', ar: 'ملاحظة تدقيق (Observation)', en: 'Observation' },
  { value: 'OpportunityForImprovement', ar: 'فرصة للتحسين (OFI)', en: 'Opportunity for Improvement' }
];

function getNextCapEventChoices(state: string): string[] {
  switch (state) {
    case 'NotAssigned':
      return ['ActionAssigned'];
    case 'Assigned':
      return ['ActionPlanSubmitted'];
    case 'PlanSubmitted':
      return ['ActionPlanApproved', 'ActionPlanRejected'];
    case 'PlanRejected':
      return ['ActionPlanSubmitted'];
    case 'PlanApproved':
      return ['VerificationEvidenceSubmitted'];
    case 'EvidenceSubmitted':
      return ['ActionVerifiedAndClosed', 'VerificationEvidenceRejected'];
    case 'EvidenceRejected':
      return ['VerificationEvidenceSubmitted'];
    default:
      return [];
  }
}

export const AuditFindingsCapModal: React.FC<AuditFindingsCapModalProps> = ({
  isOpen,
  onClose,
  audit,
  isRtl,
  isQualityManager,
  candidateUsers,
  onUpdated
}) => {
  const [findings, setFindings] = useState<AuditFindingItemDto[]>([]);
  const [catalog, setCatalog] = useState<IsoStandardCatalogDto | null>(null);
  const [checklistWorkspace, setChecklistWorkspace] = useState<AuditChecklistWorkspaceDto | null>(null);
  const [checklistQuestionId, setChecklistQuestionId] = useState('');
  const [auditVersions, setAuditVersions] = useState<EvidenceVersionDto[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  // New finding form
  const [reqId, setReqId] = useState('');
  const [findingType, setFindingType] = useState<AuditFindingType>('MinorNonConformance');
  const [description, setDescription] = useState('');
  const [dueDate, setDueDate] = useState('');
  const [initialResponse, setInitialResponse] = useState('');
  const [submittingFinding, setSubmittingFinding] = useState(false);

  // Expanded finding CAP drawer
  const [expandedFindingId, setExpandedFindingId] = useState<string | null>(null);
  const [capProjection, setCapProjection] = useState<CapProjectionDto | null>(null);
  const [capEvents, setCapEvents] = useState<CapEventItemDto[]>([]);
  const [loadingCap, setLoadingCap] = useState(false);

  // CAP submit event form
  const [eventType, setEventType] = useState('ActionAssigned');
  const [assignedToUserId, setAssignedToUserId] = useState('');
  const [actionPlanDetails, setActionPlanDetails] = useState('');
  const [evidenceVersionId, setEvidenceVersionId] = useState('');
  const [reviewNotes, setReviewNotes] = useState('');
  const [submittingCap, setSubmittingCap] = useState(false);

  const isHealthCenter = isOperationalEntityUnit(audit?.organizationalUnitCode);
  const canMutate = Boolean(audit) && isHealthCenter && isQualityManager && audit?.currentStatus !== 'Closed';

  const loadFindingsData = async () => {
    if (!audit) return;
    setLoading(true);
    setError(null);
    try {
      const [findingsList, stdCatalog, versionsList, checklistWs] = await Promise.all([
        fetchAuditFindings(audit.id),
        fetchStandardCatalog(audit.isoStandardId).catch(() => null),
        fetchAuditEvidenceVersions(audit.id).catch(() => []),
        fetchAuditChecklistWorkspace(audit.id).catch(() => null)
      ]);
      setFindings(findingsList);
      setCatalog(stdCatalog);
      setAuditVersions(versionsList);
      setChecklistWorkspace(checklistWs);

      const firstReq = stdCatalog?.clauses.flatMap(c => c.requirements)[0];
      if (firstReq && !reqId) {
        setReqId(firstReq.requirementId);
      }
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر تحميل المخالفات.' : 'Failed to load findings.'));
    } finally {
      setLoading(false);
    }
  };

  const loadFindingCap = async (findingId: string) => {
    if (!audit) return;
    setLoadingCap(true);
    setError(null);
    try {
      const [proj, evts] = await Promise.all([
        fetchCapProjection(findingId, audit.id),
        fetchCapEvents(findingId, audit.id)
      ]);
      setCapProjection(proj);
      setCapEvents(evts);
      const currentState = proj?.currentActionState || 'NotAssigned';
      const choices = getNextCapEventChoices(currentState);
      if (choices.length > 0) {
        setEventType(choices[0]);
      }
      if (!assignedToUserId && candidateUsers.length > 0) {
        setAssignedToUserId(candidateUsers[0].id);
      }
      const eligibleVer = auditVersions.find(v => v.lifecycleStatus === 'Active');
      if (eligibleVer && !evidenceVersionId) {
        setEvidenceVersionId(eligibleVer.id);
      }
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر تحميل سجل CAP.' : 'Failed to load CAP details.'));
    } finally {
      setLoadingCap(false);
    }
  };

  useEffect(() => {
    if (isOpen && audit) {
      setSuccess(null);
      setExpandedFindingId(null);
      void loadFindingsData();
    }
  }, [isOpen, audit?.id]);

  if (!isOpen || !audit) return null;

  const allCatalogReqs = catalog?.clauses.flatMap(c => c.requirements) || [];
  const allChecklistQuestions = checklistWorkspace?.domains.flatMap(d => d.questions) || [];

  const handleCreateFinding = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!reqId && !checklistQuestionId) {
      setError(isRtl ? 'يرجى اختيار متطلب الأيزو أو سؤال قائمة التحقق المرتبط بالملاحظة.' : 'Please select either an ISO requirement or an institutional checklist question.');
      return;
    }
    if (reqId && checklistQuestionId) {
      setError(isRtl ? 'لا يمكن إسناد الملاحظة لبند أيزو وسؤال قائمة التحقق معاً؛ يرجى اختيار مصدر واحد فقط.' : 'Select either an ISO requirement OR an institutional checklist question, not both.');
      return;
    }
    if (description.trim().length < 10) {
      setError(isRtl ? 'وصف الملاحظة يجب ألا يقل عن 10 أحرف.' : 'Description must be at least 10 characters.');
      return;
    }

    setSubmittingFinding(true);
    setError(null);
    setSuccess(null);
    try {
      const created = await logAuditFinding(audit.id, {
        isoRequirementId: reqId || null,
        checklistQuestionId: checklistQuestionId || null,
        findingType,
        description: description.trim(),
        responseDueDate: dueDate || undefined,
        correctiveActionResponse: initialResponse.trim() || undefined
      });
      setDescription('');
      setInitialResponse('');
      setChecklistQuestionId('');
      setSuccess(isRtl ? 'تم تسجيل الملاحظة بنجاح.' : 'Audit finding logged successfully.');
      await loadFindingsData();
      setExpandedFindingId(created.id);
      await loadFindingCap(created.id);
      if (onUpdated) await onUpdated();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'فشل تسجيل الملاحظة.' : 'Failed to log finding.'));
    } finally {
      setSubmittingFinding(false);
    }
  };

  const handleToggleFindingCap = async (findingId: string) => {
    if (expandedFindingId === findingId) {
      setExpandedFindingId(null);
      return;
    }
    setExpandedFindingId(findingId);
    await loadFindingCap(findingId);
  };

  const handleRebuildProjection = async (findingId: string) => {
    setLoadingCap(true);
    setError(null);
    try {
      const rebuilt = await rebuildCapProjection(findingId, audit.id);
      setCapProjection(rebuilt);
      setSuccess(isRtl ? 'تمت إعادة بناء مسقط CAP بنجاح.' : 'CAP projection rebuilt successfully.');
    } catch (err: any) {
      setError(err.message || (isRtl ? 'فشل إعادة بناء المسقط.' : 'Failed to rebuild projection.'));
    } finally {
      setLoadingCap(false);
    }
  };

  const handleSubmitCapEvent = async (e: React.FormEvent, findingId: string) => {
    e.preventDefault();
    setSubmittingCap(true);
    setError(null);
    setSuccess(null);
    try {
      const idempotencyKey = `CAP_${findingId.slice(0, 8)}_${eventType}_${Date.now()}`;
      await submitCapEvent({
        findingId,
        auditId: audit.id,
        eventType,
        idempotencyKey,
        assignedToUserId: eventType === 'ActionAssigned' ? assignedToUserId || undefined : undefined,
        actionPlanDetails: eventType === 'ActionPlanSubmitted' ? actionPlanDetails.trim() || undefined : undefined,
        evidenceVersionId: eventType === 'VerificationEvidenceSubmitted' ? evidenceVersionId || undefined : undefined,
        reviewNotes: reviewNotes.trim() || undefined
      });
      setActionPlanDetails('');
      setReviewNotes('');
      setSuccess(isRtl ? `تم تسجيل حدث (${eventType}) في سجل الإجراءات التصحيحية.` : `Recorded CAP event ${eventType}.`);
      await loadFindingCap(findingId);
      await loadFindingsData();
      if (onUpdated) await onUpdated();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر تنفيذ حدث الإجراء التصحيحي.' : 'Failed to submit CAP event.'));
    } finally {
      setSubmittingCap(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 bg-black/50 backdrop-blur-sm flex items-center justify-center p-4 overflow-y-auto" dir={isRtl ? 'rtl' : 'ltr'}>
      <div className="bg-white border border-zu-border rounded-2xl shadow-2xl w-full max-w-5xl max-h-[92vh] flex flex-col overflow-hidden">
        <div className="px-6 py-4 bg-gradient-to-l from-amber-50 to-white border-b border-zu-border flex items-center justify-between">
          <div>
            <h3 className="text-lg font-bold text-zu-text-main flex items-center gap-2">
              <AlertOctagon className="w-5 h-5 text-amber-600" />
              <span>{isRtl ? 'ملاحظات التدقيق والإجراءات التصحيحية (Findings & CAP)' : 'Audit Findings & Corrective Action Plans (CAP)'}</span>
            </h3>
            <p className="text-xs text-zu-text-muted mt-0.5">
              {audit.organizationalUnitNameAr} (<span dir="ltr">{audit.organizationalUnitCode}</span>) —{' '}
              <span dir="ltr" className="font-mono font-bold">{audit.standardCode}</span> ({audit.currentStatus})
            </p>
          </div>
          <button type="button" onClick={onClose} className="p-1.5 rounded-lg hover:bg-gray-100 text-gray-500">
            <X className="w-5 h-5" />
          </button>
        </div>

        <div className="p-6 overflow-y-auto space-y-5 flex-1">
          {!isHealthCenter && (
            <div className="p-3 rounded-xl bg-amber-50 border border-amber-200 text-amber-800 text-xs flex items-center gap-2">
              <Lock className="w-4 h-4 shrink-0" />
              <span>
                {isRtl
                  ? 'وضع القراءة فقط: العمليات التشغيلية للمخالفات والإجراءات التصحيحية في V1 مقصورة على المركز الصحي.'
                  : 'Read-only mode: V1 findings and CAP operations are restricted to HEALTH_CENTER.'}
              </span>
            </div>
          )}

          {error && (
            <div className="p-3 rounded-lg bg-red-50 border border-red-200 text-red-700 text-xs flex items-center gap-2">
              <AlertTriangle className="w-4 h-4 shrink-0" />
              <span>{error}</span>
            </div>
          )}

          {success && (
            <div className="p-3 rounded-lg bg-emerald-50 border border-emerald-200 text-emerald-800 text-xs flex items-center gap-2">
              <CheckCircle2 className="w-4 h-4 shrink-0" />
              <span>{success}</span>
            </div>
          )}

          {/* Log New Finding Form */}
          {canMutate && (
            <form onSubmit={handleCreateFinding} className="bg-zu-surface border border-zu-border rounded-xl p-4 space-y-3">
              <h4 className="font-bold text-xs text-zu-text-main flex items-center gap-1.5">
                <Plus className="w-4 h-4 text-zu-primary" />
                <span>{isRtl ? 'تسجيل ملاحظة أو حالة عدم مطابقة جديدة' : 'Log New Audit Finding / Non-Conformance'}</span>
              </h4>
              <div className="grid grid-cols-1 md:grid-cols-2 gap-3 text-xs">
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'متطلب الأيزو (حصري — أو سؤال قائمة التحقق أدناه)' : 'ISO Requirement (exclusive with checklist question)'}</label>
                  <select
                    value={reqId}
                    onChange={e => {
                      const nextVal = e.target.value;
                      setReqId(nextVal);
                      if (nextVal) setChecklistQuestionId('');
                    }}
                    disabled={allCatalogReqs.length === 0}
                    className="w-full p-2 border border-zu-border rounded-lg bg-white"
                  >
                    <option value="">{isRtl ? '— بدون ربط ببند أيزو مباشر —' : '— No direct ISO requirement —'}</option>
                    {allCatalogReqs.map(r => (
                      <option key={r.requirementId} value={r.requirementId}>
                        {r.requirementCode} — {isRtl ? r.descriptionAr.slice(0, 60) : r.descriptionEn.slice(0, 60)}
                      </option>
                    ))}
                  </select>
                </div>

                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'نوع الملاحظة *' : 'Finding Type *'}</label>
                  <select
                    value={findingType}
                    onChange={e => setFindingType(e.target.value as AuditFindingType)}
                    className="w-full p-2 border border-zu-border rounded-lg bg-white"
                  >
                    {FINDING_TYPE_OPTIONS.map(opt => (
                      <option key={opt.value} value={opt.value}>
                        {isRtl ? opt.ar : opt.en}
                      </option>
                    ))}
                  </select>
                </div>

                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'تاريخ الاستحقاق' : 'Response Due Date'}</label>
                  <input
                    type="date"
                    value={dueDate}
                    onChange={e => setDueDate(e.target.value)}
                    className="w-full p-2 border border-zu-border rounded-lg bg-white"
                    dir="ltr"
                  />
                </div>

                <div className="md:col-span-2">
                  <label className="block font-semibold mb-1">{isRtl ? 'سؤال قائمة التحقق المؤسسية (حصري — يلغي ربط بند الأيزو تلقائياً)' : 'Institutional Checklist Question (exclusive — clears ISO requirement)'}</label>
                  <select
                    value={checklistQuestionId}
                    onChange={e => {
                      const nextVal = e.target.value;
                      setChecklistQuestionId(nextVal);
                      if (nextVal) setReqId('');
                    }}
                    disabled={allChecklistQuestions.length === 0}
                    className="w-full p-2 border border-zu-border rounded-lg bg-white"
                  >
                    <option value="">{isRtl ? '— ربط بسؤال قائمة التحقق (1..31) —' : '— Link to checklist question (1..31) —'}</option>
                    {allChecklistQuestions.map(q => (
                      <option key={q.questionId} value={q.questionId}>
                        [{q.questionCode}] {isRtl ? q.questionTextAr.slice(0, 65) : q.questionTextEn.slice(0, 65)}
                      </option>
                    ))}
                  </select>
                </div>
              </div>

              <div className="grid grid-cols-1 md:grid-cols-2 gap-3 text-xs">
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'وصف الملاحظة * (≥ 10 أحرف)' : 'Description * (>= 10 chars)'}</label>
                  <textarea
                    rows={2}
                    required
                    value={description}
                    onChange={e => setDescription(e.target.value)}
                    placeholder={isRtl ? 'اكتب وصفاً موثقاً للملاحظة والأثر الملاحظ...' : 'Document observed non-conformance or finding...'}
                    className="w-full p-2 border border-zu-border rounded-lg bg-white"
                  />
                </div>
                <div>
                  <label className="block font-semibold mb-1">{isRtl ? 'الاستجابة المبدئية (اختياري)' : 'Initial CAP Response (Optional)'}</label>
                  <textarea
                    rows={2}
                    value={initialResponse}
                    onChange={e => setInitialResponse(e.target.value)}
                    placeholder={isRtl ? 'ملاحظات أو استجابة أولية مقترحة...' : 'Optional proposed corrective action notes...'}
                    className="w-full p-2 border border-zu-border rounded-lg bg-white"
                  />
                </div>
              </div>

              <div className="flex justify-end">
                <button
                  type="submit"
                  disabled={submittingFinding || (!reqId && !checklistQuestionId)}
                  className="px-4 py-2 rounded-lg bg-zu-primary text-white text-xs font-bold hover:bg-zu-primary-dark disabled:opacity-50"
                >
                  {submittingFinding ? (isRtl ? 'جاري التسجيل...' : 'Logging...') : (isRtl ? 'تسجيل الملاحظة' : 'Log Finding')}
                </button>
              </div>
            </form>
          )}

          {/* Findings List + Per-Finding CAP Drawer */}
          {loading ? (
            <div className="p-8 text-center text-sm text-zu-text-muted">{isRtl ? 'جاري تحميل الملاحظات...' : 'Loading findings...'}</div>
          ) : findings.length === 0 ? (
            <div className="p-8 text-center text-sm text-zu-text-muted border border-dashed border-zu-border rounded-xl">
              {isRtl ? 'لا توجد ملاحظات مسجلة لهذا التدقيق حتى الآن.' : 'No audit findings logged for this audit yet.'}
            </div>
          ) : (
            <div className="space-y-3">
              {findings.map(f => {
                const isExpanded = expandedFindingId === f.id;
                const currentState = isExpanded ? capProjection?.currentActionState || 'NotAssigned' : null;
                const nextEvents = currentState ? getNextCapEventChoices(currentState) : [];

                return (
                  <div key={f.id} className="border border-zu-border rounded-xl bg-white overflow-hidden">
                    <div className="p-4 flex flex-col md:flex-row md:items-center justify-between gap-3">
                      <div className="space-y-1">
                        <div className="flex flex-wrap items-center gap-2 text-xs">
                          <span className="font-mono font-bold px-2 py-0.5 rounded bg-gray-100 text-gray-800" dir="ltr">
                            {f.requirementCode || f.checklistQuestionCode || 'CHECKLIST'}
                          </span>
                          {f.checklistQuestionCode && f.requirementCode && f.checklistQuestionCode !== f.requirementCode && (
                            <span className="font-mono font-semibold px-2 py-0.5 rounded bg-indigo-50 text-indigo-800 border border-indigo-200" dir="ltr">
                              {f.checklistQuestionCode}
                            </span>
                          )}
                          <span className="px-2 py-0.5 rounded bg-amber-100 text-amber-800 font-bold">{f.findingType}</span>
                          <span className="px-2 py-0.5 rounded-full bg-blue-100 text-blue-800 font-bold">{f.status}</span>
                          <span className="text-[11px] text-zu-text-muted" dir="ltr">
                            {isRtl ? 'الاستحقاق:' : 'Due:'} {f.responseDueDate?.slice(0, 10)}
                          </span>
                        </div>
                        <p className="text-xs font-semibold text-zu-text-main">{f.description}</p>
                        <div className="text-[11px] text-zu-text-muted">
                          {isRtl ? 'سجلها:' : 'Logged by:'} {f.loggedByNameAr}
                        </div>
                      </div>

                      <button
                        type="button"
                        onClick={() => handleToggleFindingCap(f.id)}
                        className="px-3 py-1.5 rounded-lg border border-zu-border bg-zu-surface hover:bg-gray-100 text-xs font-bold flex items-center gap-1.5 shrink-0"
                      >
                        <History className="w-3.5 h-3.5 text-zu-primary" />
                        <span>{isRtl ? 'إدارة الإجراء التصحيحي (CAP)' : 'Manage CAP'}</span>
                        {isExpanded ? <ChevronUp className="w-3.5 h-3.5" /> : <ChevronDown className="w-3.5 h-3.5" />}
                      </button>
                    </div>

                    {isExpanded && (
                      <div className="border-t border-zu-border bg-zu-surface/50 p-4 space-y-4">
                        {loadingCap ? (
                          <div className="text-xs text-zu-text-muted">{isRtl ? 'جاري تحميل حالة وأحداث CAP...' : 'Loading CAP state & events...'}</div>
                        ) : (
                          <>
                            <div className="flex flex-wrap items-center justify-between gap-2 bg-white border border-zu-border rounded-lg px-3 py-2 text-xs">
                              <div className="flex flex-wrap items-center gap-3">
                                <span>
                                  {isRtl ? 'حالة الإجراء التصحيحي:' : 'CAP State:'}{' '}
                                  <strong className="px-2 py-0.5 rounded bg-zu-primary/10 text-zu-primary" dir="ltr">
                                    {capProjection?.currentActionState || 'NotAssigned'}
                                  </strong>
                                </span>
                                <span>
                                  {isRtl ? 'عدد الأحداث المتسلسلة:' : 'Sequence:'}{' '}
                                  <strong>{capProjection?.latestSequenceNumber ?? capEvents.length}</strong>
                                </span>
                              </div>

                              {canMutate && (
                                <button
                                  type="button"
                                  onClick={() => handleRebuildProjection(f.id)}
                                  className="px-2.5 py-1 rounded border border-zu-border hover:bg-gray-100 text-[11px] font-bold flex items-center gap-1"
                                >
                                  <RefreshCw className="w-3 h-3" />
                                  <span>{isRtl ? 'إعادة بناء المسقط' : 'Rebuild Projection'}</span>
                                </button>
                              )}
                            </div>

                            {canMutate && nextEvents.length > 0 && (
                              <form onSubmit={e => handleSubmitCapEvent(e, f.id)} className="bg-white border border-zu-border rounded-xl p-3.5 space-y-3 text-xs">
                                <div className="font-bold text-zu-text-main">
                                  {isRtl ? 'تسجيل خطوة CAP جديدة' : 'Submit Next CAP Event'}
                                </div>
                                <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                                  <div>
                                    <label className="block font-semibold mb-1">{isRtl ? 'نوع الحدث *' : 'Event Type *'}</label>
                                    <select
                                      value={eventType}
                                      onChange={e => setEventType(e.target.value)}
                                      className="w-full p-2 border border-zu-border rounded-lg bg-white"
                                      dir="ltr"
                                    >
                                      {nextEvents.map(ev => (
                                        <option key={ev} value={ev}>{ev}</option>
                                      ))}
                                    </select>
                                  </div>

                                  {eventType === 'ActionAssigned' && (
                                    <div>
                                      <label className="block font-semibold mb-1">{isRtl ? 'المكلف بالتنفيذ *' : 'Assignee *'}</label>
                                      <select
                                        value={assignedToUserId}
                                        onChange={e => setAssignedToUserId(e.target.value)}
                                        className="w-full p-2 border border-zu-border rounded-lg bg-white"
                                      >
                                        {candidateUsers.map(u => (
                                          <option key={u.id} value={u.id}>
                                            {u.fullNameAr} ({u.email})
                                          </option>
                                        ))}
                                      </select>
                                    </div>
                                  )}

                                  {eventType === 'VerificationEvidenceSubmitted' && (
                                    <div>
                                      <label className="block font-semibold mb-1">{isRtl ? 'نسخة دليل التحقق *' : 'Verification Evidence Version *'}</label>
                                      <select
                                        value={evidenceVersionId}
                                        onChange={e => setEvidenceVersionId(e.target.value)}
                                        className="w-full p-2 border border-zu-border rounded-lg bg-white"
                                      >
                                        <option value="">{isRtl ? '-- اختر نسخة الدليل --' : '-- Select Evidence Version --'}</option>
                                        {auditVersions.map(v => (
                                          <option key={v.id} value={v.id}>
                                            {v.documentCode} v{v.versionNumber} ({v.fileSecurityScanStatus})
                                          </option>
                                        ))}
                                      </select>
                                    </div>
                                  )}
                                </div>

                                {eventType === 'ActionPlanSubmitted' && (
                                  <div>
                                    <label className="block font-semibold mb-1">{isRtl ? 'تفاصيل خطة العمل التصحيحية *' : 'Corrective Action Plan Details *'}</label>
                                    <textarea
                                      rows={2}
                                      required
                                      value={actionPlanDetails}
                                      onChange={e => setActionPlanDetails(e.target.value)}
                                      className="w-full p-2 border border-zu-border rounded-lg bg-white"
                                    />
                                  </div>
                                )}

                                <div>
                                  <label className="block font-semibold mb-1">{isRtl ? 'ملاحظات المراجعة / التكليف' : 'Review / Assignment Notes'}</label>
                                  <input
                                    type="text"
                                    value={reviewNotes}
                                    onChange={e => setReviewNotes(e.target.value)}
                                    className="w-full p-2 border border-zu-border rounded-lg bg-white"
                                  />
                                </div>

                                <div className="flex justify-end">
                                  <button
                                    type="submit"
                                    disabled={submittingCap}
                                    className="px-4 py-1.5 rounded-lg bg-zu-primary text-white font-bold hover:bg-zu-primary-dark disabled:opacity-50 flex items-center gap-1.5"
                                  >
                                    <Send className="w-3.5 h-3.5" />
                                    <span>{submittingCap ? (isRtl ? 'جاري التنفيذ...' : 'Submitting...') : (isRtl ? 'اعتماد الحدث' : 'Submit CAP Event')}</span>
                                  </button>
                                </div>
                              </form>
                            )}

                            {/* Append-Only Event Ledger */}
                            <div className="space-y-1.5">
                              <div className="text-[11px] font-bold text-zu-text-muted">
                                {isRtl ? 'سجل الأحداث المتسلسل غير القابل للتعديل (CAP Event Ledger):' : 'Append-Only CAP Event Ledger:'}
                              </div>
                              {capEvents.length === 0 ? (
                                <div className="text-[11px] text-zu-text-muted italic">
                                  {isRtl ? 'لا توجد أحداث CAP مسجلة بعد.' : 'No CAP events recorded yet.'}
                                </div>
                              ) : (
                                capEvents.map(ev => (
                                  <div key={ev.eventId} className="bg-white border border-zu-border rounded-lg p-2.5 text-[11px] space-y-1">
                                    <div className="flex flex-wrap items-center justify-between gap-2">
                                      <span className="font-bold text-zu-primary" dir="ltr">
                                        #{ev.sequenceNumber} · {ev.eventType}
                                      </span>
                                      <span className="text-zu-text-muted" dir="ltr">
                                        {new Date(ev.occurredAtUtc).toISOString().slice(0, 16).replace('T', ' ')} UTC
                                      </span>
                                    </div>
                                    <div className="text-zu-text-muted">
                                      {isRtl ? 'المنفذ:' : 'Actor:'} {ev.actorNameAr}
                                      {ev.assignedToNameAr ? ` · ${isRtl ? 'المكلف:' : 'Assignee:'} ${ev.assignedToNameAr}` : ''}
                                    </div>
                                    {ev.actionPlanDetails && (
                                      <div className="bg-gray-50 p-1.5 rounded text-zu-text-main">{ev.actionPlanDetails}</div>
                                    )}
                                    {ev.reviewNotes && (
                                      <div className="text-zu-text-muted italic">{ev.reviewNotes}</div>
                                    )}
                                  </div>
                                ))
                              )}
                            </div>
                          </>
                        )}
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

