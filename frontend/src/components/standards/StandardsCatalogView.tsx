import React, { useEffect, useMemo, useState } from 'react';
import {
  BookOpen,
  ShieldCheck,
  AlertTriangle,
  ChevronDown,
  ChevronRight,
  Search,
  CheckCircle2,
  FileWarning,
  Lock,
  Sparkles,
  Copy,
  Check
} from 'lucide-react';
import type { IsoStandard, IsoStandardCatalogDto, InstitutionalChecklistCatalogDto } from '../../types/api';
import { fetchStandardCatalog, ratifyStandardCatalog, fetchOfficialChecklistCatalog } from '../../services/api';

export interface StandardsCatalogViewProps {
  standards: IsoStandard[];
  isRtl: boolean;
  isQualityManager: boolean;
  onRefreshStandards?: () => Promise<void> | void;
}

export const StandardsCatalogView: React.FC<StandardsCatalogViewProps> = ({
  standards,
  isRtl,
  isQualityManager,
  onRefreshStandards
}) => {
  const [selectedStandardId, setSelectedStandardId] = useState<string>('');
  const [catalog, setCatalog] = useState<IsoStandardCatalogDto | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [searchTerm, setSearchTerm] = useState('');
  const [expandedClauses, setExpandedClauses] = useState<Record<string, boolean>>({});
  const [decreeRef, setDecreeRef] = useState('');
  const [ratifying, setRatifying] = useState(false);
  const [ratifySuccess, setRatifySuccess] = useState<string | null>(null);
  const [copiedSha, setCopiedSha] = useState(false);
  const [bookCatalog, setBookCatalog] = useState<InstitutionalChecklistCatalogDto | null>(null);
  const [showBookCatalog, setShowBookCatalog] = useState(false);

  useEffect(() => {
    fetchOfficialChecklistCatalog('HEALTH_CENTER')
      .then(setBookCatalog)
      .catch(() => setBookCatalog(null));
  }, []);

  useEffect(() => {
    if (!selectedStandardId && standards.length > 0) {
      const preferred = standards.find(s => s.requirementsCount > 0) || standards[0];
      setSelectedStandardId(preferred.id);
    }
  }, [standards, selectedStandardId]);

  const loadCatalog = async (standardId: string) => {
    if (!standardId) return;
    setLoading(true);
    setError(null);
    setRatifySuccess(null);
    try {
      const data = await fetchStandardCatalog(standardId);
      setCatalog(data);
      const nextExpanded: Record<string, boolean> = {};
      data.clauses.slice(0, 5).forEach(c => {
        nextExpanded[c.clauseId] = true;
      });
      setExpandedClauses(nextExpanded);
    } catch (err: any) {
      setError(err.message || (isRtl ? 'تعذر تحميل كتالوج المعيار.' : 'Failed to load standard catalog.'));
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (selectedStandardId) {
      void loadCatalog(selectedStandardId);
    }
  }, [selectedStandardId]);

  const filteredClauses = useMemo(() => {
    if (!catalog) return [];
    const q = searchTerm.trim().toLowerCase();
    if (!q) return catalog.clauses;
    return catalog.clauses
      .map(clause => {
        const clauseMatches =
          clause.clauseNumber.toLowerCase().includes(q) ||
          clause.titleAr.toLowerCase().includes(q) ||
          clause.titleEn.toLowerCase().includes(q);
        const matchingReqs = clause.requirements.filter(
          r =>
            r.requirementCode.toLowerCase().includes(q) ||
            r.descriptionAr.toLowerCase().includes(q) ||
            r.descriptionEn.toLowerCase().includes(q) ||
            (r.defaultEvidenceGuidance || '').toLowerCase().includes(q)
        );
        if (clauseMatches) return clause;
        if (matchingReqs.length > 0) {
          return { ...clause, requirements: matchingReqs };
        }
        return null;
      })
      .filter((c): c is NonNullable<typeof c> => c !== null);
  }, [catalog, searchTerm]);

  const handleToggleClause = (clauseId: string) => {
    setExpandedClauses(prev => ({ ...prev, [clauseId]: !prev[clauseId] }));
  };

  const handleCopySha = async (sha: string) => {
    try {
      if (navigator.clipboard) {
        await navigator.clipboard.writeText(sha);
      }
      setCopiedSha(true);
      setTimeout(() => setCopiedSha(false), 1800);
    } catch {
      // Clipboard blocked in non-HTTPS test context; ignore safely
    }
  };

  const handleRatify = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!catalog) return;
    if (decreeRef.trim().length < 3) {
      setError(isRtl ? 'يرجى إدخال مرجع قرار الاعتماد الرسمي (3 أحرف على الأقل).' : 'Please enter a valid ratification decree reference.');
      return;
    }

    setRatifying(true);
    setError(null);
    setRatifySuccess(null);
    try {
      await ratifyStandardCatalog(catalog.standardId, { ratificationDecreeRef: decreeRef.trim() });
      setDecreeRef('');
      setRatifySuccess(
        isRtl
          ? 'تم اعتماد كتالوج المعيار وتوثيق بصمة SHA-256 الرسمية بنجاح.'
          : 'Standard catalog ratified and SHA-256 fingerprint anchored successfully.'
      );
      await loadCatalog(catalog.standardId);
      if (onRefreshStandards) {
        await onRefreshStandards();
      }
    } catch (err: any) {
      setError(err.message || (isRtl ? 'فشل اعتماد كتالوج المعيار.' : 'Failed to ratify standard catalog.'));
    } finally {
      setRatifying(false);
    }
  };

  const isRatifiedValid =
    catalog?.ratification?.ratificationStatus === 'Ratified' && catalog?.ratification?.matchesCurrentCatalog;

  return (
    <div className="space-y-6 animate-fade-in">
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 bg-white border border-zu-border rounded-xl p-5 shadow-sm">
        <div>
          <h2 className="text-lg font-bold text-zu-text-main flex items-center gap-2">
            <BookOpen className="w-5 h-5 text-zu-primary" />
            <span>{isRtl ? 'كتالوج المعايير المرجعية (ISO) والاعتماد الرسمي' : 'ISO Reference Standards Catalog & Ratification'}</span>
          </h2>
          <p className="text-xs text-zu-text-muted mt-1">
            {isRtl
              ? 'استعراض البنود والمتطلبات المرجعية الفعلية من قاعدة البيانات والتحقق من البصمة الرقمية والاعتماد المؤسسي.'
              : 'Browse database-seeded ISO clauses & requirements, verify SHA-256 fingerprints, and manage Quality Manager ratification.'}
          </p>
        </div>

        <div className="flex flex-wrap gap-2">
          {standards.map(std => {
            const active = std.id === selectedStandardId;
            return (
              <button
                key={std.id}
                type="button"
                onClick={() => setSelectedStandardId(std.id)}
                className={`px-3.5 py-2 rounded-lg text-xs font-bold border transition-all flex items-center gap-2 ${
                  active
                    ? 'bg-zu-primary text-white border-zu-primary shadow-sm'
                    : 'bg-zu-surface text-zu-text-main border-zu-border hover:bg-gray-100'
                }`}
              >
                <span dir="ltr">{std.code}</span>
                <span className={`px-1.5 py-0.5 rounded text-[10px] ${active ? 'bg-white/20 text-white' : 'bg-gray-200 text-gray-700'}`}>
                  {std.requirementsCount} {isRtl ? 'متطلب' : 'reqs'}
                </span>
              </button>
            );
          })}
        </div>
      </div>

      {error && (
        <div className="p-3.5 rounded-lg bg-red-50 border border-red-200 text-red-700 text-sm flex items-center gap-2">
          <AlertTriangle className="w-4 h-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}

      {ratifySuccess && (
        <div className="p-3.5 rounded-lg bg-emerald-50 border border-emerald-200 text-emerald-800 text-sm flex items-center gap-2">
          <CheckCircle2 className="w-4 h-4 shrink-0" />
          <span>{ratifySuccess}</span>
        </div>
      )}

      {loading ? (
        <div className="bg-white border border-zu-border rounded-xl p-10 text-center text-sm text-zu-text-muted">
          {isRtl ? 'جاري تحميل كتالوج المعيار المرجعي...' : 'Loading standard catalog...'}
        </div>
      ) : catalog ? (
        <div className="space-y-5">
          {/* Catalog Metadata & Ratification Status */}
          <div className="bg-white border border-zu-border rounded-xl p-5 shadow-sm grid grid-cols-1 lg:grid-cols-3 gap-5">
            <div className="lg:col-span-2 space-y-3">
              <div className="flex flex-wrap items-center gap-2">
                <span className="px-2.5 py-1 rounded bg-blue-50 text-blue-800 border border-blue-200 text-xs font-mono font-bold" dir="ltr">
                  {catalog.code} ({catalog.versionYear})
                </span>
                {isRatifiedValid ? (
                  <span className="px-2.5 py-1 rounded-full bg-emerald-100 text-emerald-800 text-xs font-bold flex items-center gap-1">
                    <ShieldCheck className="w-3.5 h-3.5" />
                    <span>{isRtl ? 'معتمد رسمياً' : 'Officially Ratified'}</span>
                  </span>
                ) : (
                  <span className="px-2.5 py-1 rounded-full bg-amber-100 text-amber-800 text-xs font-bold flex items-center gap-1">
                    <Lock className="w-3.5 h-3.5" />
                    <span>{isRtl ? 'بانتظار الاعتماد الرسمي' : 'Pending Official Ratification'}</span>
                  </span>
                )}
              </div>

              <div>
                <h3 className="font-bold text-base text-zu-text-main">{isRtl ? catalog.titleAr : catalog.titleEn}</h3>
                <p className="text-xs text-zu-text-muted">{isRtl ? catalog.titleEn : catalog.titleAr}</p>
              </div>

              <div className="flex flex-wrap items-center gap-4 text-xs text-zu-text-muted pt-1">
                <span>
                  {isRtl ? 'البنود:' : 'Clauses:'}{' '}
                  <strong className="text-zu-text-main">{catalog.clausesCount}</strong>
                </span>
                <span>
                  {isRtl ? 'المتطلبات:' : 'Requirements:'}{' '}
                  <strong className="text-zu-text-main">{catalog.requirementsCount}</strong>
                </span>
                {catalog.ratification && (
                  <span>
                    {isRtl ? 'مرجع الاعتماد:' : 'Decree Ref:'}{' '}
                    <strong className="text-zu-text-main" dir="ltr">{catalog.ratification.ratificationDecreeRef}</strong>
                    {' · '}
                    {catalog.ratification.ratifiedByNameAr}
                  </span>
                )}
              </div>

              <div className="flex items-center gap-2 bg-zu-surface border border-zu-border rounded-lg px-3 py-2 text-[11px]">
                <span className="font-bold text-zu-text-muted">SHA-256:</span>
                <code className="font-mono text-zu-text-main truncate flex-1" dir="ltr">
                  {catalog.catalogSha256Fingerprint}
                </code>
                <button
                  type="button"
                  onClick={() => handleCopySha(catalog.catalogSha256Fingerprint)}
                  className="text-zu-primary hover:underline flex items-center gap-1 shrink-0"
                >
                  {copiedSha ? <Check className="w-3.5 h-3.5" /> : <Copy className="w-3.5 h-3.5" />}
                  <span>{copiedSha ? (isRtl ? 'تم' : 'Copied') : (isRtl ? 'نسخ' : 'Copy')}</span>
                </button>
              </div>
            </div>

            {/* Quality Manager Ratification Action */}
            <div className="bg-zu-surface border border-zu-border rounded-xl p-4 flex flex-col justify-between">
              <div>
                <h4 className="font-bold text-xs text-zu-text-main flex items-center gap-1.5 mb-2">
                  <Sparkles className="w-4 h-4 text-zu-primary" />
                  <span>{isRtl ? 'اعتماد كتالوج المعيار (مدير الجودة)' : 'Ratify Standard Catalog (QM)'}</span>
                </h4>
                <p className="text-[11px] text-zu-text-muted leading-relaxed mb-3">
                  {isRtl
                    ? 'يلزم اعتماد الكتالوج المرجعي قبل التمكن من تجميد نطاق التدقيق أو الانتقال للمراجعة النهائية (T-04).'
                    : 'Official catalog ratification is required before audit scope snapshot ratification or T-04 transition.'}
                </p>
              </div>

              {isQualityManager ? (
                catalog.ratification?.ratificationStatus === 'Ratified' ||
                catalog.ratification?.ratificationStatus === 'Revoked' ? (
                  <div
                    className={`rounded-lg border p-3 text-[11px] flex items-start gap-2 ${
                      catalog.ratification.ratificationStatus === 'Revoked'
                        ? 'bg-red-50 border-red-200 text-red-800'
                        : 'bg-emerald-50 border-emerald-200 text-emerald-900'
                    }`}
                  >
                    <Lock className="w-4 h-4 shrink-0 mt-0.5" />
                    <div className="space-y-1">
                      <div className="font-bold">
                        {catalog.ratification.ratificationStatus === 'Revoked'
                          ? isRtl
                            ? 'سجل اعتماد الكتالوج ملغى ومقفل'
                            : 'Catalog Ratification Revoked & Locked'
                          : isRtl
                          ? 'الكتالوج معتمد رسمياً ومجمّد (غير قابل للتعديل)'
                          : 'Catalog Officially Ratified & Immutable'}
                      </div>
                      <div className="text-[10px] opacity-90">
                        {isRtl
                          ? `مرجع الاعتماد: ${catalog.ratification.ratificationDecreeRef} — محمي على مستوى قاعدة البيانات.`
                          : `Decree Ref: ${catalog.ratification.ratificationDecreeRef} — Sealed and protected by database immutability constraints.`}
                      </div>
                    </div>
                  </div>
                ) : (
                  <form onSubmit={handleRatify} className="space-y-2.5">
                    <input
                      type="text"
                      value={decreeRef}
                      onChange={e => setDecreeRef(e.target.value)}
                      placeholder={isRtl ? 'رقم قرار الاعتماد (مثال: DEC-QM-2026-01)' : 'Decree reference (e.g. DEC-QM-2026-01)'}
                      disabled={catalog.requirementsCount === 0 || ratifying}
                      className="w-full px-3 py-2 text-xs border border-zu-border rounded-lg bg-white disabled:opacity-50"
                      dir="ltr"
                    />
                    <button
                      type="submit"
                      disabled={catalog.requirementsCount === 0 || ratifying}
                      className="w-full py-2 px-3 rounded-lg bg-zu-primary text-white text-xs font-bold hover:bg-zu-primary-dark disabled:opacity-50 flex items-center justify-center gap-1.5"
                    >
                      <ShieldCheck className="w-4 h-4" />
                      <span>
                        {ratifying
                          ? isRtl ? 'جاري الاعتماد...' : 'Ratifying...'
                          : isRtl ? 'اعتماد الكتالوج رسمياً' : 'Ratify Standard Catalog'}
                      </span>
                    </button>
                  </form>
                )
              ) : (
                <div className="text-[11px] text-amber-700 bg-amber-50 border border-amber-200 rounded p-2">
                  {isRtl ? 'الاعتماد مقصور على مدير الجودة.' : 'Ratification restricted to Quality Manager.'}
                </div>
              )}
            </div>
          </div>

          {/* Honest Empty Catalog State OR Clauses/Requirements Tree */}
          {catalog.requirementsCount === 0 ? (
            <div className="bg-amber-50 border border-amber-200 rounded-xl p-6 flex items-start gap-3">
              <FileWarning className="w-6 h-6 text-amber-600 shrink-0 mt-0.5" />
              <div className="space-y-1">
                <h4 className="font-bold text-sm text-amber-900">
                  {isRtl
                    ? 'كتالوج بنود ومتطلبات هذا المعيار غير مُدرج في قاعدة البيانات بعد'
                    : 'This Standard Catalog Has No Seeded Clauses or Requirements Yet'}
                </h4>
                <p className="text-xs text-amber-800 leading-relaxed">
                  {isRtl
                    ? 'لا يقوم النظام بتوليد أو افتراض بنود أيزو غير معتمدة. يجب استيراد البنود الرسمية لهذا المعيار إلى قاعدة البيانات قبل اعتماده أو استخدامه في تصنيف نطاق تدقيق.'
                    : 'The system never fabricates unseeded ISO clauses. Official clauses and requirements must be imported into the database before ratification or audit scope classification.'}
                </p>
              </div>
            </div>
          ) : (
            <div className="bg-white border border-zu-border rounded-xl shadow-sm overflow-hidden">
              <div className="p-4 border-b border-zu-border bg-gray-50 flex flex-col sm:flex-row sm:items-center justify-between gap-3">
                <div className="text-xs font-bold text-zu-text-main">
                  {isRtl ? 'شجرة البنود والمتطلبات المعيارية' : 'Clauses & Requirements Hierarchy'} ({filteredClauses.length})
                </div>
                <div className="relative w-full sm:w-72">
                  <Search className="w-4 h-4 text-gray-400 absolute top-1/2 -translate-y-1/2 start-3" />
                  <input
                    type="text"
                    value={searchTerm}
                    onChange={e => setSearchTerm(e.target.value)}
                    placeholder={isRtl ? 'بحث برمز البند أو وصف المتطلب...' : 'Filter by clause or requirement...'}
                    className="w-full ps-9 pe-3 py-1.5 text-xs bg-white border border-zu-border rounded-lg"
                  />
                </div>
              </div>

              <div className="divide-y divide-zu-border">
                {filteredClauses.map(clause => {
                  const isExpanded = !!expandedClauses[clause.clauseId] || searchTerm.trim().length > 0;
                  return (
                    <div key={clause.clauseId}>
                      <button
                        type="button"
                        onClick={() => handleToggleClause(clause.clauseId)}
                        className="w-full px-4 py-3 flex items-center justify-between text-start hover:bg-gray-50 transition-colors"
                      >
                        <div className="flex items-center gap-2.5">
                          {isExpanded ? (
                            <ChevronDown className="w-4 h-4 text-zu-primary shrink-0" />
                          ) : (
                            <ChevronRight className="w-4 h-4 text-gray-400 shrink-0" />
                          )}
                          <span className="px-2 py-0.5 rounded bg-zu-primary/10 text-zu-primary font-mono text-xs font-bold" dir="ltr">
                            {clause.clauseNumber}
                          </span>
                          <div>
                            <div className="font-bold text-xs text-zu-text-main">
                              {isRtl ? clause.titleAr : clause.titleEn}
                            </div>
                            <div className="text-[11px] text-zu-text-muted">
                              {isRtl ? clause.titleEn : clause.titleAr}
                            </div>
                          </div>
                        </div>
                        <span className="text-xs font-bold text-zu-text-muted bg-gray-100 px-2 py-0.5 rounded-full">
                          {clause.requirements.length} {isRtl ? 'متطلب' : 'reqs'}
                        </span>
                      </button>

                      {isExpanded && (
                        <div className="bg-zu-surface/50 px-4 pb-3 pt-1 space-y-2">
                          {clause.requirements.map(req => (
                            <div
                              key={req.requirementId}
                              className="bg-white border border-zu-border rounded-lg p-3 text-xs space-y-1.5"
                            >
                              <div className="flex flex-wrap items-center justify-between gap-2">
                                <span className="font-mono font-bold text-zu-primary bg-zu-primary/5 px-2 py-0.5 rounded" dir="ltr">
                                  {req.requirementCode}
                                </span>
                                <span
                                  className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                                    req.isMandatory ? 'bg-blue-100 text-blue-800' : 'bg-gray-100 text-gray-700'
                                  }`}
                                >
                                  {req.isMandatory
                                    ? isRtl ? 'إلزامي' : 'Mandatory'
                                    : isRtl ? 'اختياري' : 'Optional'}
                                </span>
                              </div>
                              <p className="font-semibold text-zu-text-main leading-relaxed">
                                {isRtl ? req.descriptionAr : req.descriptionEn}
                              </p>
                              <p className="text-[11px] text-zu-text-muted leading-relaxed">
                                {isRtl ? req.descriptionEn : req.descriptionAr}
                              </p>
                              {req.defaultEvidenceGuidance && (
                                <div className="text-[11px] text-emerald-800 bg-emerald-50 border border-emerald-200 rounded px-2.5 py-1.5">
                                  <strong>{isRtl ? 'إرشاد الدليل المرجعي:' : 'Evidence Guidance:'}</strong>{' '}
                                  {req.defaultEvidenceGuidance}
                                </div>
                              )}
                            </div>
                          ))}
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            </div>
          )}
        </div>
      ) : null}

      {/* Separate Official University Checklist Catalog (Read-Only Reference) */}
      {bookCatalog && (
        <div className="bg-white border-2 border-violet-200 rounded-xl p-5 shadow-sm space-y-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h3 className="text-sm font-bold text-violet-950">
                {isRtl
                  ? `قائمة التحقق المؤسسية المعتمدة (${bookCatalog.checklistCode} v${bookCatalog.version}) — منفصلة عن معايير الأيزو`
                  : `Approved University Audit Checklist (${bookCatalog.checklistCode} v${bookCatalog.version}) — Separate from ISO`}
              </h3>
              <p className="text-xs text-zu-text-muted">
                {bookCatalog.totalDomains} {isRtl ? 'مجالات' : 'Domains'} ({bookCatalog.sharedDomainsCount}{' '}
                {isRtl ? 'مشتركة' : 'Shared'} + {bookCatalog.unitSpecificDomainsCount}{' '}
                {isRtl ? 'خاصة بالمركز الصحي' : 'Unit-Specific'}) · {bookCatalog.totalQuestions}{' '}
                {isRtl ? 'سؤالاً' : 'Questions'} · {bookCatalog.totalRequiredEvidenceItems}{' '}
                {isRtl ? 'دليلاً مطلوباً' : 'Evidence Items'}
              </p>
            </div>
            <button
              type="button"
              onClick={() => setShowBookCatalog(!showBookCatalog)}
              className="px-3 py-1.5 rounded-lg border border-violet-300 bg-violet-50 hover:bg-violet-100 text-violet-900 text-xs font-bold"
            >
              {showBookCatalog
                ? (isRtl ? 'إخفاء المجالات والأسئلة' : 'Hide Domains & Questions')
                : (isRtl ? 'عرض المجالات والأسئلة (13/31/36)' : 'Browse Domains & Questions (13/31/36)')}
            </button>
          </div>
          {showBookCatalog && (
            <div className="grid grid-cols-1 md:grid-cols-2 gap-3 pt-2">
              {bookCatalog.domains.map(d => (
                <div key={d.id} className="p-3 rounded-lg border border-violet-200 bg-violet-50/20 text-xs space-y-1.5">
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-mono font-bold text-violet-900" dir="ltr">{d.domainCode}</span>
                    <span className={`px-1.5 py-0.5 rounded text-[10px] font-bold ${d.domainScope === 'Shared' ? 'bg-blue-100 text-blue-800' : 'bg-teal-100 text-teal-900'}`}>
                      {d.domainScope}
                    </span>
                  </div>
                  <div className="font-bold text-zu-text-main">{isRtl ? d.titleAr : d.titleEn}</div>
                  <div className="text-[11px] text-zu-text-muted">
                    {d.questions.length} {isRtl ? 'أسئلة' : 'Questions'} · {d.requiredEvidenceItems.length} {isRtl ? 'أدلة' : 'Evidence'}
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>
      )}
    </div>
  );
};

