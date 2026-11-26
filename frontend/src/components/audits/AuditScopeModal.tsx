import React, { useEffect, useState } from 'react';
import { isOperationalEntityUnit } from '../../entities/entityExperiences';
import {
  X,
  ListChecks,
  ShieldCheck,
  Lock,
  AlertTriangle,
  CheckCircle2,
  FileWarning,
  Save
} from 'lucide-react';
import type { AuditItem, AuditScopeDto } from '../../types/api';
import {
  fetchAuditScope,
  upsertAuditScopeClassifications,
  authorizeScopeExemption,
  ratifyAuditScope
} from '../../services/api';

export interface AuditScopeModalProps {
  isOpen: boolean;
  onClose: () => void;
  audit: AuditItem | null;
  isRtl: boolean;
  isQualityManager: boolean;
  onUpdated?: () => Promise<void> | void;
}

interface DraftScopeRow {
  isoRequirementId: string;
  applicabilityStatus: 'Applicable' | 'NotApplicable' | 'NotClassified';
  nonApplicabilityJustification: string;
}

export const AuditScopeModal: React.FC<AuditScopeModalProps> = ({
  isOpen,
  onClose,
  audit,
  isRtl,
  isQualityManager,
  onUpdated
}) => {
  const [scope, setScope] = useState<AuditScopeDto | null>(null);
  const [drafts, setDrafts] = useState<Record<string, DraftScopeRow>>({});
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [ratifying, setRatifying] = useState(false);
  const [exempting, setExempting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const [ratificationNotes, setRatificationNotes] = useState('');
  const [decreeReference, setDecreeReference] = useState('');
  const [exemptionJustification, setExemptionJustification] = useState('');

  const isHealthCenter = isOperationalEntityUnit(audit?.organizationalUnitCode);
  const canEdit =
    Boolean(audit) &&
    isHealthCenter &&
    isQualityManager &&
    !scope?.isScopeLocked &&
    !scope?.isScopeRatified &&
    audit?.currentStatus !== 'Closed' &&
    audit?.currentStatus !== 'QualityReview' &&
    audit?.currentStatus !== 'ReadyForClosure';

  const loadScope = async (auditId: string) => {
    setLoading(true);
    setError(null);
    try {
      const data = await fetchAuditScope(auditId);
      setScope(data);
      const map: Record<string, DraftScopeRow> = {};
      data.classifications.forEach(item => {
        const normalizedStatus: DraftScopeRow['applicabilityStatus'] =
          item.applicabilityStatus === 'Applicable' || item.applicabilityStatus === 'NotApplicable'
            ? item.applicabilityStatus
            : 'NotClassified';
        map[item.isoRequirementId] = {
          isoRequirementId: item.isoRequirementId,
          applicabilityStatus: normalizedStatus,
          nonApplicabilityJustification: item.nonApplicabilityJustification || ''
        };
      });
      setDrafts(map);
      if (data.exemption) {
        setDecreeReference(data.exemption.decreeReference);
        setExemptionJustification(data.exemption.justification);
      }
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر تحميل نطاق التدقيق.' : 'Failed to load audit scope.'));
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (isOpen && audit) {
      setSuccess(null);
      setRatificationNotes('');
      void loadScope(audit.id);
    }
  }, [isOpen, audit?.id]);

  if (!isOpen || !audit) return null;

  const setStatus = (reqId: string, status: 'Applicable' | 'NotApplicable') => {
    setDrafts(prev => ({
      ...prev,
      [reqId]: {
        isoRequirementId: reqId,
        applicabilityStatus: status,
        nonApplicabilityJustification: prev[reqId]?.nonApplicabilityJustification || ''
      }
    }));
  };

  const setJustification = (reqId: string, text: string) => {
    setDrafts(prev => ({
      ...prev,
      [reqId]: {
        ...(prev[reqId] || { isoRequirementId: reqId, applicabilityStatus: 'NotApplicable' }),
        nonApplicabilityJustification: text
      }
    }));
  };

  const handleMarkAllApplicable = () => {
    setDrafts(prev => {
      const next = { ...prev };
      Object.keys(next).forEach(k => {
        next[k] = { ...next[k], applicabilityStatus: 'Applicable' };
      });
      return next;
    });
  };

  const handleSaveClassifications = async () => {
    if (!scope) return;
    setError(null);
    setSuccess(null);

    const classifiedEntries = Object.values(drafts)
      .filter(d => d.applicabilityStatus === 'Applicable' || d.applicabilityStatus === 'NotApplicable')
      .map(d => ({
        isoRequirementId: d.isoRequirementId,
        applicabilityStatus: d.applicabilityStatus as 'Applicable' | 'NotApplicable',
        nonApplicabilityJustification:
          d.applicabilityStatus === 'NotApplicable' ? d.nonApplicabilityJustification.trim() : undefined
      }));

    if (classifiedEntries.length === 0) {
      setError(
        isRtl
          ? 'يرجى تصنيف متطلب واحد على الأقل (ينطبق أو لا ينطبق) قبل الحفظ.'
          : 'Please classify at least one requirement (Applicable or Not Applicable) before saving.'
      );
      return;
    }

    const invalidNa = classifiedEntries.find(
      e => e.applicabilityStatus === 'NotApplicable' && (!e.nonApplicabilityJustification || e.nonApplicabilityJustification.length < 5)
    );
    if (invalidNa) {
      setError(
        isRtl
          ? 'كل متطلب مصنف كـ "لا ينطبق" يتطلب مبرراً موضوعياً لا يقل عن 5 أحرف.'
          : 'Every Not Applicable requirement requires an objective justification of at least 5 characters.'
      );
      return;
    }

    setSaving(true);
    try {
      const updated = await upsertAuditScopeClassifications(audit.id, { classifications: classifiedEntries });
      setScope(updated);
      setSuccess(isRtl ? 'تم حفظ تصنيفات نطاق التدقيق بنجاح.' : 'Audit scope classifications saved successfully.');
      if (onUpdated) await onUpdated();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'فشل حفظ تصنيفات النطاق.' : 'Failed to save scope classifications.'));
    } finally {
      setSaving(false);
    }
  };

  const handleAuthorizeExemption = async (e: React.FormEvent) => {
    e.preventDefault();
    if (decreeReference.trim().length < 3 || exemptionJustification.trim().length < 10) {
      setError(
        isRtl
          ? 'يرجى إدخال مرجع القرار ومبرر مفصل (10 أحرف على الأقل) لاعتماد الاستثناء الكلي.'
          : 'Please enter decree reference and a detailed justification (at least 10 characters).'
      );
      return;
    }

    setExempting(true);
    setError(null);
    setSuccess(null);
    try {
      await authorizeScopeExemption(audit.id, {
        decreeReference: decreeReference.trim(),
        justification: exemptionJustification.trim()
      });
      setSuccess(isRtl ? 'تم توثيق قرار استثناء النطاق بنجاح.' : 'Zero-applicability scope exemption authorized.');
      await loadScope(audit.id);
      if (onUpdated) await onUpdated();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'فشل توثيق قرار الاستثناء.' : 'Failed to authorize scope exemption.'));
    } finally {
      setExempting(false);
    }
  };

  const handleRatifyScope = async () => {
    setRatifying(true);
    setError(null);
    setSuccess(null);
    try {
      const snap = await ratifyAuditScope(audit.id, {
        ratificationNotes: ratificationNotes.trim() || undefined
      });
      setSuccess(
        isRtl
          ? `تم اعتماد وتجميد لقطة النطاق بنجاح (SHA-256: ${snap.scopeSnapshotSha256.slice(0, 16)}...)`
          : `Scope snapshot ratified & frozen (SHA-256: ${snap.scopeSnapshotSha256.slice(0, 16)}...)`
      );
      await loadScope(audit.id);
      if (onUpdated) await onUpdated();
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر اعتماد وتجميد النطاق.' : 'Failed to ratify audit scope.'));
    } finally {
      setRatifying(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 bg-black/50 backdrop-blur-sm flex items-center justify-center p-4 overflow-y-auto" dir={isRtl ? 'rtl' : 'ltr'}>
      <div className="bg-white border border-zu-border rounded-2xl shadow-2xl w-full max-w-5xl max-h-[92vh] flex flex-col overflow-hidden">
        {/* Header */}
        <div className="px-6 py-4 bg-gradient-to-l from-zu-primary/10 to-white border-b border-zu-border flex items-center justify-between">
          <div>
            <h3 className="text-lg font-bold text-zu-text-main flex items-center gap-2">
              <ListChecks className="w-5 h-5 text-zu-primary" />
              <span>{isRtl ? 'تصنيف واعتماد نطاق التدقيق (ISO Scope)' : 'Audit Scope Classification & Snapshot Ratification'}</span>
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

        {/* Body */}
        <div className="p-6 overflow-y-auto space-y-5 flex-1">
          {!isHealthCenter && (
            <div className="p-3.5 rounded-xl bg-amber-50 border border-amber-200 text-amber-800 text-xs flex items-center gap-2">
              <Lock className="w-4 h-4 shrink-0" />
              <span>
                {isRtl
                  ? 'وضع القراءة فقط: العمليات التشغيلية لتعديل نطاق التدقيق في V1 مقصورة على المركز الصحي (HEALTH_CENTER).'
                  : 'Read-only mode: V1 scope edits are restricted exclusively to HEALTH_CENTER.'}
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

          {loading ? (
            <div className="p-10 text-center text-sm text-zu-text-muted">
              {isRtl ? 'جاري تحميل متطلبات النطاق...' : 'Loading scope classifications...'}
            </div>
          ) : scope ? (
            <>
              {/* Metrics Summary */}
              <div className="grid grid-cols-2 sm:grid-cols-5 gap-3">
                <div className="bg-zu-surface border border-zu-border rounded-xl p-3 text-center">
                  <div className="text-[11px] text-zu-text-muted">{isRtl ? 'الإجمالي' : 'Total'}</div>
                  <div className="text-lg font-extrabold text-zu-text-main">{scope.totalRequirementsCount}</div>
                </div>
                <div className="bg-blue-50 border border-blue-200 rounded-xl p-3 text-center">
                  <div className="text-[11px] text-blue-700">{isRtl ? 'المصنّف' : 'Classified'}</div>
                  <div className="text-lg font-extrabold text-blue-900">{scope.classifiedCount}</div>
                </div>
                <div className="bg-emerald-50 border border-emerald-200 rounded-xl p-3 text-center">
                  <div className="text-[11px] text-emerald-700">{isRtl ? 'ينطبق' : 'Applicable'}</div>
                  <div className="text-lg font-extrabold text-emerald-900">{scope.applicableCount}</div>
                </div>
                <div className="bg-amber-50 border border-amber-200 rounded-xl p-3 text-center">
                  <div className="text-[11px] text-amber-700">{isRtl ? 'لا ينطبق' : 'N/A'}</div>
                  <div className="text-lg font-extrabold text-amber-900">{scope.notApplicableCount}</div>
                </div>
                <div className="bg-red-50 border border-red-200 rounded-xl p-3 text-center">
                  <div className="text-[11px] text-red-700">{isRtl ? 'غير مصنّف' : 'Unclassified'}</div>
                  <div className="text-lg font-extrabold text-red-900">{scope.unclassifiedCount}</div>
                </div>
              </div>

              {/* Snapshot Banner if Ratified */}
              {scope.snapshot && (
                <div className="p-4 rounded-xl bg-emerald-50 border border-emerald-300 space-y-1.5 text-xs">
                  <div className="font-bold text-emerald-900 flex items-center gap-1.5">
                    <ShieldCheck className="w-4 h-4" />
                    <span>{isRtl ? 'النطاق معتمد ومجمّد (Immutable Scope Snapshot)' : 'Scope Ratified & Frozen'}</span>
                  </div>
                  <div className="text-emerald-800">
                    {isRtl ? 'اعتمده:' : 'Ratified by:'} <strong>{scope.snapshot.ratifiedByNameAr}</strong> ·{' '}
                    <span dir="ltr">{new Date(scope.snapshot.ratifiedAtUtc).toISOString().slice(0, 16).replace('T', ' ')} UTC</span>
                  </div>
                  <div className="font-mono text-[11px] text-emerald-900 break-all" dir="ltr">
                    Scope SHA-256: {scope.snapshot.scopeSnapshotSha256}
                  </div>
                </div>
              )}

              {/* Catalog Warning if Empty or Unratified */}
              {scope.totalRequirementsCount === 0 ? (
                <div className="p-4 rounded-xl bg-amber-50 border border-amber-200 text-xs text-amber-800 flex items-center gap-2">
                  <FileWarning className="w-5 h-5 shrink-0" />
                  <span>
                    {isRtl
                      ? 'لا يحتوي هذا المعيار على متطلبات مُدرجة في قاعدة البيانات بعد، وبالتالي لا توجد متطلبات للتصنيف.'
                      : 'This standard currently has zero requirements seeded in the database.'}
                  </span>
                </div>
              ) : (
                <>
                  {(!scope.catalogRatification ||
                    scope.catalogRatification.ratificationStatus !== 'Ratified' ||
                    !scope.catalogRatification.matchesCurrentCatalog) && (
                    <div className="p-3 rounded-xl bg-amber-50 border border-amber-200 text-xs text-amber-800 flex items-center gap-2">
                      <AlertTriangle className="w-4 h-4 shrink-0" />
                      <span>
                        {isRtl
                          ? 'ملاحظة: كتالوج المعيار غير معتمد رسمياً بعد؛ يرجى اعتماده من تبويب "المعايير المرجعية" قبل تجميد لقطة النطاق.'
                          : 'Note: The standard catalog is not officially ratified yet; ratify it in Standards Catalog before freezing scope.'}
                      </span>
                    </div>
                  )}

                  {/* Toolbar */}
                  {canEdit && (
                    <div className="flex flex-wrap items-center justify-between gap-2 bg-gray-50 border border-zu-border rounded-xl px-4 py-2.5">
                      <button
                        type="button"
                        onClick={handleMarkAllApplicable}
                        className="px-3 py-1.5 rounded-lg border border-zu-border bg-white text-xs font-bold text-zu-text-main hover:bg-gray-100"
                      >
                        {isRtl ? 'تحديد جميع المتطلبات كـ "ينطبق"' : 'Mark All Applicable'}
                      </button>
                      <button
                        type="button"
                        disabled={saving}
                        onClick={handleSaveClassifications}
                        className="px-4 py-1.5 rounded-lg bg-zu-primary text-white text-xs font-bold hover:bg-zu-primary-dark disabled:opacity-50 flex items-center gap-1.5"
                      >
                        <Save className="w-4 h-4" />
                        <span>{saving ? (isRtl ? 'جاري الحفظ...' : 'Saving...') : (isRtl ? 'حفظ تصنيفات النطاق' : 'Save Classifications')}</span>
                      </button>
                    </div>
                  )}

                  {/* Classifications Table */}
                  <div className="space-y-2.5">
                    {scope.classifications.map(item => {
                      const draft = drafts[item.isoRequirementId] || {
                        isoRequirementId: item.isoRequirementId,
                        applicabilityStatus: item.applicabilityStatus as any,
                        nonApplicabilityJustification: item.nonApplicabilityJustification || ''
                      };
                      return (
                        <div
                          key={item.isoRequirementId}
                          className="border border-zu-border rounded-xl p-3.5 bg-white space-y-2.5"
                        >
                          <div className="flex flex-col md:flex-row md:items-start justify-between gap-3">
                            <div className="space-y-1 flex-1">
                              <div className="flex flex-wrap items-center gap-2">
                                <span className="font-mono text-xs font-bold bg-zu-primary/10 text-zu-primary px-2 py-0.5 rounded" dir="ltr">
                                  {item.requirementCode}
                                </span>
                                <span className="text-[11px] font-semibold text-zu-text-muted">
                                  {item.clauseNumber} — {item.clauseTitleAr}
                                </span>
                                {item.isMandatory && (
                                  <span className="text-[10px] px-1.5 py-0.5 rounded bg-blue-100 text-blue-800 font-bold">
                                    {isRtl ? 'إلزامي' : 'Mandatory'}
                                  </span>
                                )}
                              </div>
                              <p className="text-xs font-semibold text-zu-text-main">
                                {isRtl ? item.descriptionAr : item.descriptionEn}
                              </p>
                            </div>

                            <div className="flex items-center gap-2 shrink-0">
                              <button
                                type="button"
                                disabled={!canEdit}
                                onClick={() => setStatus(item.isoRequirementId, 'Applicable')}
                                className={`px-3 py-1.5 rounded-lg text-xs font-bold border transition-all disabled:opacity-60 ${
                                  draft.applicabilityStatus === 'Applicable'
                                    ? 'bg-emerald-600 text-white border-emerald-600'
                                    : 'bg-white text-gray-700 border-zu-border hover:bg-emerald-50'
                                }`}
                              >
                                {isRtl ? 'ينطبق' : 'Applicable'}
                              </button>
                              <button
                                type="button"
                                disabled={!canEdit}
                                onClick={() => setStatus(item.isoRequirementId, 'NotApplicable')}
                                className={`px-3 py-1.5 rounded-lg text-xs font-bold border transition-all disabled:opacity-60 ${
                                  draft.applicabilityStatus === 'NotApplicable'
                                    ? 'bg-amber-600 text-white border-amber-600'
                                    : 'bg-white text-gray-700 border-zu-border hover:bg-amber-50'
                                }`}
                              >
                                {isRtl ? 'لا ينطبق' : 'Not Applicable'}
                              </button>
                            </div>
                          </div>

                          {draft.applicabilityStatus === 'NotApplicable' && (
                            <div>
                              <label className="block text-[11px] font-bold text-amber-800 mb-1">
                                {isRtl ? 'مبرر عدم الانطباق (إلزامي، ≥ 5 أحرف):' : 'Non-applicability Justification (required, >= 5 chars):'}
                              </label>
                              <input
                                type="text"
                                disabled={!canEdit}
                                value={draft.nonApplicabilityJustification}
                                onChange={e => setJustification(item.isoRequirementId, e.target.value)}
                                placeholder={
                                  isRtl
                                    ? 'أدخل مبرراً موضوعياً يفسر عدم انطباق المتطلب على المركز الصحي...'
                                    : 'Enter objective justification for non-applicability...'
                                }
                                className="w-full px-3 py-1.5 text-xs border border-amber-300 rounded-lg bg-amber-50/40 disabled:bg-gray-100"
                              />
                            </div>
                          )}
                        </div>
                      );
                    })}
                  </div>

                  {/* Zero-Applicability Exemption Panel */}
                  {(scope.applicableCount === 0 && scope.classifiedCount === scope.totalRequirementsCount) || scope.exemption ? (
                    <form onSubmit={handleAuthorizeExemption} className="bg-amber-50 border border-amber-200 rounded-xl p-4 space-y-3">
                      <h4 className="font-bold text-xs text-amber-900">
                        {isRtl ? 'قرار استثناء النطاق الصفري (Zero-Applicability Exemption)' : 'Zero-Applicability Scope Exemption'}
                      </h4>
                      <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                        <input
                          type="text"
                          disabled={!canEdit || exempting}
                          value={decreeReference}
                          onChange={e => setDecreeReference(e.target.value)}
                          placeholder={isRtl ? 'مرجع القرار الإداري' : 'Administrative Decree Reference'}
                          className="px-3 py-2 text-xs border border-amber-300 rounded-lg bg-white"
                          dir="ltr"
                        />
                        <input
                          type="text"
                          disabled={!canEdit || exempting}
                          value={exemptionJustification}
                          onChange={e => setExemptionJustification(e.target.value)}
                          placeholder={isRtl ? 'مبرر الاستثناء الكلي (10 أحرف على الأقل)' : 'Detailed justification (>= 10 chars)'}
                          className="px-3 py-2 text-xs border border-amber-300 rounded-lg bg-white"
                        />
                      </div>
                      {canEdit && (
                        <button
                          type="submit"
                          disabled={exempting}
                          className="px-4 py-1.5 rounded-lg bg-amber-700 text-white text-xs font-bold hover:bg-amber-800 disabled:opacity-50"
                        >
                          {exempting ? (isRtl ? 'جاري التوثيق...' : 'Authorizing...') : (isRtl ? 'اعتماد قرار الاستثناء' : 'Authorize Exemption')}
                        </button>
                      )}
                    </form>
                  ) : null}

                  {/* Ratify & Freeze Scope Snapshot */}
                  {canEdit && (
                    <div className="bg-zu-surface border border-zu-border rounded-xl p-4 flex flex-col md:flex-row items-stretch md:items-center justify-between gap-3">
                      <input
                        type="text"
                        value={ratificationNotes}
                        onChange={e => setRatificationNotes(e.target.value)}
                        placeholder={isRtl ? 'ملاحظات اعتماد وتجميد لقطة النطاق (اختياري)...' : 'Scope ratification notes (optional)...'}
                        className="flex-1 px-3 py-2 text-xs border border-zu-border rounded-lg bg-white"
                      />
                      <button
                        type="button"
                        disabled={ratifying || !scope.isComplete}
                        onClick={handleRatifyScope}
                        className="px-4 py-2 rounded-lg bg-emerald-600 text-white text-xs font-bold hover:bg-emerald-700 disabled:opacity-50 flex items-center justify-center gap-1.5 shrink-0"
                      >
                        <ShieldCheck className="w-4 h-4" />
                        <span>
                          {ratifying
                            ? isRtl ? 'جاري التجميد...' : 'Ratifying...'
                            : isRtl ? 'اعتماد وتجميد لقطة النطاق' : 'Ratify & Freeze Scope Snapshot'}
                        </span>
                      </button>
                    </div>
                  )}
                </>
              )}
            </>
          ) : null}
        </div>
      </div>
    </div>
  );
};

