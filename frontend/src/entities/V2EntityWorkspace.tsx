import { useEffect, useState } from 'react';
import {
  Building2,
  CheckCircle2,
  AlertTriangle,
  FileCheck2,
  Layers,
  ShieldCheck,
  RefreshCw,
  Search,
  BookOpen,
  ClipboardCheck
} from 'lucide-react';
import {
  fetchV2EntityProfiles,
  fetchEntityRequirementsGuide,
  runV2CatalogueImportDryRun,
  runLegacyBackfillDryRun
} from '../services/api';
import type {
  V2EntityProfileDescriptor,
  InstitutionalChecklistCatalogDto,
  V2CatalogueImportDryRunReport,
  AuditChecklistBackfillDryRunReport
} from '../types/api';
import { V2_ENTITY_EXPERIENCES, type V2EntityCode } from './entityExperiences';

interface V2EntityWorkspaceProps {
  lang: 'ar' | 'en';
  isQualityManager: boolean;
}

const ORDERED_ENTITY_CODES: V2EntityCode[] = [
  'HEALTH_CENTER',
  'COLLEGES',
  'LIBRARY',
  'COMPUTER_CENTER',
  'ADMISSIONS_REGISTRATION',
  'PROCUREMENT',
  'SCIENTIFIC_RESEARCH',
  'PRESIDENCY_DIWAN'
];

export function V2EntityWorkspace({ lang, isQualityManager }: V2EntityWorkspaceProps) {
  const isAr = lang === 'ar';
  const [profiles, setProfiles] = useState<V2EntityProfileDescriptor[]>([]);
  const [profilesLoading, setProfilesLoading] = useState<boolean>(true);
  const [profilesError, setProfilesError] = useState<string | null>(null);

  const [selectedCode, setSelectedCode] = useState<V2EntityCode>('COLLEGES');
  const [catalog, setCatalog] = useState<InstitutionalChecklistCatalogDto | null>(null);
  const [catalogLoading, setCatalogLoading] = useState<boolean>(false);
  const [catalogError, setCatalogError] = useState<string | null>(null);
  const [searchTerm, setSearchTerm] = useState<string>('');

  const [importDryRun, setImportDryRun] = useState<V2CatalogueImportDryRunReport | null>(null);
  const [backfillDryRun, setBackfillDryRun] = useState<AuditChecklistBackfillDryRunReport | null>(null);
  const [govLoading, setGovLoading] = useState<boolean>(false);
  const [govError, setGovError] = useState<string | null>(null);

  useEffect(() => {
    let active = true;
    setProfilesLoading(true);
    setProfilesError(null);
    fetchV2EntityProfiles()
      .then((data) => {
        if (!active) return;
        setProfiles(data);
      })
      .catch((err) => {
        if (!active) return;
        setProfilesError(err instanceof Error ? err.message : 'Failed to load V2 entity profiles');
      })
      .finally(() => {
        if (active) setProfilesLoading(false);
      });
    return () => {
      active = false;
    };
  }, []);

  useEffect(() => {
    let active = true;
    setCatalogLoading(true);
    setCatalogError(null);
    fetchEntityRequirementsGuide(selectedCode)
      .then((data) => {
        if (!active) return;
        setCatalog(data);
      })
      .catch((err) => {
        if (!active) return;
        setCatalog(null);
        setCatalogError(err instanceof Error ? err.message : `Failed to load guide for ${selectedCode}`);
      })
      .finally(() => {
        if (active) setCatalogLoading(false);
      });
    return () => {
      active = false;
    };
  }, [selectedCode]);

  const handleRunV2ImportDryRun = async () => {
    setGovLoading(true);
    setGovError(null);
    try {
      const report = await runV2CatalogueImportDryRun();
      setImportDryRun(report);
    } catch (err) {
      setGovError(err instanceof Error ? err.message : 'V2 import dry-run failed');
    } finally {
      setGovLoading(false);
    }
  };

  const handleRunBackfillDryRun = async () => {
    setGovLoading(true);
    setGovError(null);
    try {
      const report = await runLegacyBackfillDryRun();
      setBackfillDryRun(report);
    } catch (err) {
      setGovError(err instanceof Error ? err.message : 'Legacy backfill dry-run failed');
    } finally {
      setGovLoading(false);
    }
  };

  const exp = V2_ENTITY_EXPERIENCES[selectedCode];
  const activeProfile = profiles.find((p) => p.unitCode === selectedCode);

  const normalizedSearch = searchTerm.trim().toLowerCase();
  const filteredDomains = (catalog?.domains ?? []).filter((d) => {
    if (!normalizedSearch) return true;
    const domainHit =
      d.domainCode.toLowerCase().includes(normalizedSearch) ||
      d.titleAr.toLowerCase().includes(normalizedSearch) ||
      d.titleEn.toLowerCase().includes(normalizedSearch);
    const questionHit = d.questions.some(
      (q) =>
        q.questionCode.toLowerCase().includes(normalizedSearch) ||
        q.questionTextAr.toLowerCase().includes(normalizedSearch) ||
        q.questionTextEn.toLowerCase().includes(normalizedSearch)
    );
    return domainHit || questionHit;
  });

  return (
    <div className="space-y-6" dir={isAr ? 'rtl' : 'ltr'} data-testid="v2-entity-workspace">
      {/* Header */}
      <div className="bg-white border border-slate-200 rounded-xl p-6 shadow-sm">
        <div className="flex flex-col md:flex-row md:items-center md:justify-between gap-4">
          <div>
            <div className="flex items-center gap-2 text-indigo-700 font-semibold text-sm mb-1">
              <Layers className="w-4 h-4" />
              <span>{isAr ? 'بوابة كيانات الجامعة المعتمدة — الإصدار الثاني (V2)' : 'Approved University Entities Portal — V2'}</span>
            </div>
            <h2 className="text-xl font-bold text-slate-900">
              {isAr ? 'تجارب التدقيق المؤسسي المخصصة لـ 8 جهات جامعية' : 'Entity-Specific Audit Experiences Across 8 University Profiles'}
            </h2>
            <p className="text-sm text-slate-600 mt-1">
              {isAr
                ? 'كل جهة تمتلك مسار تدقيق ومجالات وأسئلة وأدلة مخصصة وفق دليل التدقيق الداخلي المعتمد (ISO 21001:2025).'
                : 'Each entity presents its dedicated workflow, domains, questions, and evidence catalogue from the approved internal audit guide (ISO 21001:2025).'}
            </p>
          </div>
          <div className="flex flex-wrap gap-2 text-xs">
            <span className="px-3 py-1.5 rounded-lg bg-slate-100 text-slate-700 font-medium">
              {isAr ? `الجهات المفعّلة: ${profiles.length || 8}` : `Active Profiles: ${profiles.length || 8}`}
            </span>
          </div>
        </div>

        {profilesError && (
          <div className="mt-4 p-3 rounded-lg bg-rose-50 border border-rose-200 text-rose-800 text-sm flex items-center gap-2">
            <AlertTriangle className="w-4 h-4 shrink-0" />
            <span>{profilesError}</span>
          </div>
        )}

        {/* Entity Selector Grid */}
        <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 mt-5" role="tablist" aria-label={isAr ? 'اختيار الكيان الجامعي' : 'Select University Entity'}>
          {ORDERED_ENTITY_CODES.map((code) => {
            const cfg = V2_ENTITY_EXPERIENCES[code];
            const prof = profiles.find((p) => p.unitCode === code);
            const isSelected = selectedCode === code;
            return (
              <button
                key={code}
                type="button"
                role="tab"
                aria-selected={isSelected}
                data-testid={`v2-entity-tab-${code}`}
                onClick={() => setSelectedCode(code)}
                className={`text-start p-3 rounded-xl border transition-all ${
                  isSelected
                    ? `${cfg.accentClass} ring-2 ring-indigo-500 shadow-sm`
                    : 'border-slate-200 bg-white hover:bg-slate-50'
                }`}
              >
                <div className="flex items-center justify-between gap-2">
                  <span className="font-bold text-sm text-slate-900">
                    {isAr ? (prof?.nameAr ?? cfg.defaultNameAr) : (prof?.nameEn ?? cfg.defaultNameEn)}
                  </span>
                  <Building2 className="w-4 h-4 text-slate-500 shrink-0" />
                </div>
                <div className="text-xs text-slate-600 mt-1">
                  {prof
                    ? isAr
                      ? `${prof.expectedTotalDomains} مجال • ${prof.expectedTotalQuestions} سؤال • ${prof.expectedTotalEvidenceItems} دليل`
                      : `${prof.expectedTotalDomains} domains • ${prof.expectedTotalQuestions} Qs • ${prof.expectedTotalEvidenceItems} ev.`
                    : profilesLoading
                      ? isAr ? 'جاري التحميل...' : 'Loading...'
                      : code}
                </div>
              </button>
            );
          })}
        </div>
      </div>

      {/* Distinct Entity Workspace Card */}
      <div className={`rounded-xl border p-6 shadow-sm ${exp.accentClass}`} data-testid={`v2-entity-detail-${selectedCode}`}>
        <div className="flex flex-col md:flex-row md:items-start md:justify-between gap-4">
          <div>
            <div className="flex flex-wrap items-center gap-2 mb-2">
              <span className={`px-2.5 py-0.5 text-xs font-semibold rounded-full border ${exp.badgeClass}`}>
                {selectedCode}
              </span>
              {activeProfile && (
                <span className="px-2.5 py-0.5 text-xs rounded-full bg-white/80 border border-slate-200 text-slate-700">
                  {isAr ? `المرجع: دليل التدقيق ص ${activeProfile.sourcePagePdf}` : `Source: Guide PDF p.${activeProfile.sourcePagePdf}`}
                </span>
              )}
              {activeProfile?.uxActivationStatus === 'REQUIRED_PER_SUPERVISOR_DIRECTION' && (
                <span className="px-2.5 py-0.5 text-xs font-semibold rounded-full bg-indigo-600 text-white">
                  {isAr ? 'توجيه المشرف: تجربة كليات مخصصة' : 'Supervisor Direction: Dedicated College UX'}
                </span>
              )}
            </div>
            <h3 className="text-lg font-bold text-slate-900">
              {isAr ? (activeProfile?.nameAr ?? exp.defaultNameAr) : (activeProfile?.nameEn ?? exp.defaultNameEn)}
            </h3>
            <p className="text-sm text-slate-700 mt-1">
              {isAr ? exp.workspaceSubtitleAr : exp.workspaceSubtitleEn}
            </p>
          </div>
          <div className="bg-white/90 border border-slate-200 rounded-lg p-3 text-xs space-y-1 min-w-[230px]">
            <div className="text-slate-500">{isAr ? 'الجهة المسؤولة عن التشغيل:' : 'Entity Operational Owner:'}</div>
            <div className="font-semibold text-slate-900">{isAr ? exp.governanceOwnerAr : exp.governanceOwnerEn}</div>
            {activeProfile && (
              <div className="text-slate-600 pt-1 border-t border-slate-100">
                {isAr
                  ? `المشترك: ${activeProfile.sharedDomainsCount} | الخاص: ${activeProfile.unitSpecificDomainsCount}`
                  : `Shared: ${activeProfile.sharedDomainsCount} | Specific: ${activeProfile.unitSpecificDomainsCount}`}
              </div>
            )}
          </div>
        </div>

        {(exp.specialNoticeAr || exp.specialNoticeEn) && (
          <div className="mt-4 p-3 rounded-lg bg-white/90 border border-amber-300 text-amber-900 text-xs flex items-start gap-2">
            <AlertTriangle className="w-4 h-4 shrink-0 mt-0.5 text-amber-600" />
            <span>{isAr ? exp.specialNoticeAr : exp.specialNoticeEn}</span>
          </div>
        )}

        {/* Entity-Specific Guidance & Workflow */}
        <div className="grid grid-cols-1 lg:grid-cols-2 gap-4 mt-5">
          <div className="bg-white rounded-lg border border-slate-200 p-4 space-y-2">
            <div className="flex items-center gap-2 text-sm font-bold text-slate-900">
              <FileCheck2 className="w-4 h-4 text-indigo-600" />
              <span>{isAr ? 'تركيز الأدلة والتحقق الخاص بالجهة' : 'Entity Evidence & Verification Focus'}</span>
            </div>
            <p className="text-xs text-slate-700 leading-relaxed">
              {isAr ? exp.evidenceFocusAr : exp.evidenceFocusEn}
            </p>
            <div className="pt-2 border-t border-slate-100 text-xs text-slate-600">
              <span className="font-semibold">{isAr ? 'محور التقرير الرسمي: ' : 'Official Report Emphasis: '}</span>
              {isAr ? exp.reportSectionEmphasisAr : exp.reportSectionEmphasisEn}
            </div>
          </div>

          <div className="bg-white rounded-lg border border-slate-200 p-4">
            <div className="flex items-center gap-2 text-sm font-bold text-slate-900 mb-3">
              <ClipboardCheck className="w-4 h-4 text-emerald-600" />
              <span>{isAr ? 'مراحل مسار العمل المؤسسي للجهة' : 'Entity Workflow Stages'}</span>
            </div>
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
              {exp.workflowSteps.map((step) => (
                <div key={step.code} className="p-2.5 rounded-lg bg-slate-50 border border-slate-200 text-xs">
                  <div className="font-bold text-slate-800">
                    {step.code}: {isAr ? step.titleAr : step.titleEn}
                  </div>
                  <div className="text-slate-500 mt-0.5">{isAr ? step.ownerAr : step.ownerEn}</div>
                </div>
              ))}
            </div>
          </div>
        </div>
      </div>

      {/* Live Entity Catalogue Domains & Evidence */}
      <div className="bg-white border border-slate-200 rounded-xl p-6 shadow-sm">
        <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3 mb-4">
          <div className="flex items-center gap-2">
            <BookOpen className="w-5 h-5 text-indigo-600" />
            <h4 className="text-base font-bold text-slate-900">
              {isAr ? 'قائمة المجالات والأسئلة والأدلة المطلوبة من الخادم' : 'Server-Loaded Applicable Domains, Questions & Required Evidence'}
            </h4>
          </div>
          <div className="relative w-full sm:w-72">
            <Search className={`w-4 h-4 text-slate-400 absolute top-2.5 ${isAr ? 'right-3' : 'left-3'}`} />
            <input
              type="text"
              value={searchTerm}
              onChange={(e) => setSearchTerm(e.target.value)}
              placeholder={isAr ? 'بحث في المجالات والأسئلة...' : 'Search domains or questions...'}
              aria-label={isAr ? 'بحث في المجالات والأسئلة' : 'Search domains or questions'}
              className={`w-full py-2 text-sm border border-slate-300 rounded-lg focus:ring-2 focus:ring-indigo-500 ${isAr ? 'pr-9 pl-3' : 'pl-9 pr-3'}`}
            />
          </div>
        </div>

        {catalogLoading ? (
          <div className="py-8 text-center text-sm text-slate-500">
            {isAr ? 'جاري تحميل متطلبات الجهة من الخادم...' : 'Loading entity requirements from backend...'}
          </div>
        ) : catalogError ? (
          <div className="p-4 rounded-lg bg-amber-50 border border-amber-200 text-amber-900 text-sm">
            {catalogError}
          </div>
        ) : !catalog || filteredDomains.length === 0 ? (
          <div className="py-8 text-center text-sm text-slate-500">
            {isAr ? 'لا توجد مجالات مطابقة.' : 'No matching domains found.'}
          </div>
        ) : (
          <div className="space-y-3">
            <div className="flex flex-wrap gap-2 text-xs text-slate-600 mb-2">
              <span className="px-2.5 py-1 rounded bg-slate-100">
                {isAr ? `الإصدار النشط: ${catalog.checklistCode} v${catalog.version}` : `Active Catalogue: ${catalog.checklistCode} v${catalog.version}`}
              </span>
              <span className="px-2.5 py-1 rounded bg-slate-100">
                {isAr ? `المجالات: ${catalog.totalDomains} | الأسئلة: ${catalog.totalQuestions} | الأدلة: ${catalog.totalRequiredEvidenceItems}` : `Domains: ${catalog.totalDomains} | Questions: ${catalog.totalQuestions} | Evidence: ${catalog.totalRequiredEvidenceItems}`}
              </span>
            </div>

            {filteredDomains.map((dom) => (
              <div key={dom.id} className="border border-slate-200 rounded-lg p-4">
                <div className="flex flex-wrap items-center justify-between gap-2 mb-2">
                  <div className="font-bold text-sm text-slate-900">
                    {dom.domainCode} — {isAr ? dom.titleAr : dom.titleEn || dom.titleAr}
                  </div>
                  <span
                    className={`px-2 py-0.5 text-xs rounded-full font-medium ${
                      dom.domainScope === 'Shared'
                        ? 'bg-slate-100 text-slate-700'
                        : 'bg-indigo-100 text-indigo-800'
                    }`}
                  >
                    {dom.domainScope === 'Shared'
                      ? (isAr ? 'مجال مشترك' : 'Shared')
                      : `${isAr ? 'خاص بالجهة' : 'UnitSpecific'} (${dom.applicableUnitCode})`}
                  </span>
                </div>
                <div className="grid grid-cols-1 md:grid-cols-2 gap-3 text-xs mt-2">
                  <div>
                    <div className="font-semibold text-slate-700 mb-1">
                      {isAr ? `الأسئلة (${dom.questions.length})` : `Questions (${dom.questions.length})`}
                    </div>
                    <ul className="space-y-1 text-slate-600 list-disc list-inside">
                      {dom.questions.map((q) => (
                        <li key={q.id}>
                          <span className="font-mono text-slate-800">{q.questionCode}</span>: {isAr ? q.questionTextAr : q.questionTextEn || q.questionTextAr}
                        </li>
                      ))}
                    </ul>
                  </div>
                  <div>
                    <div className="font-semibold text-slate-700 mb-1">
                      {isAr ? `الأدلة المطلوبة (${dom.requiredEvidenceItems.length})` : `Required Evidence (${dom.requiredEvidenceItems.length})`}
                    </div>
                    <ul className="space-y-1 text-slate-600 list-disc list-inside">
                      {dom.requiredEvidenceItems.map((ev) => (
                        <li key={ev.id}>
                          <span className="font-mono text-slate-800">{ev.evidenceCode}</span>: {isAr ? ev.evidenceNameAr : ev.evidenceNameEn || ev.evidenceNameAr}
                        </li>
                      ))}
                    </ul>
                  </div>
                </div>
              </div>
            ))}
          </div>
        )}
      </div>

      {/* Quality Manager V2 Catalogue Import & Backfill Governance */}
      {isQualityManager && (
        <div className="bg-white border border-slate-200 rounded-xl p-6 shadow-sm" data-testid="v2-governance-panel">
          <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3 mb-4">
            <div className="flex items-center gap-2">
              <ShieldCheck className="w-5 h-5 text-emerald-700" />
              <h4 className="text-base font-bold text-slate-900">
                {isAr ? 'حوكمة استيراد دليل V2 وبوابة التفعيل (للقراءة فقط Dry-Run)' : 'V2 Catalogue Import & Legacy Backfill Governance (Read-Only Dry-Run)'}
              </h4>
            </div>
            <div className="flex flex-wrap gap-2">
              <button
                type="button"
                disabled={govLoading}
                onClick={handleRunV2ImportDryRun}
                data-testid="btn-v2-import-dry-run"
                className="px-3 py-1.5 text-xs font-semibold rounded-lg bg-indigo-600 text-white hover:bg-indigo-700 disabled:opacity-50 inline-flex items-center gap-1.5"
              >
                <RefreshCw className={`w-3.5 h-3.5 ${govLoading ? 'animate-spin' : ''}`} />
                <span>{isAr ? 'فحص استيراد دليل V2' : 'Run V2 Import Dry-Run'}</span>
              </button>
              <button
                type="button"
                disabled={govLoading}
                onClick={handleRunBackfillDryRun}
                data-testid="btn-v2-backfill-dry-run"
                className="px-3 py-1.5 text-xs font-semibold rounded-lg bg-slate-800 text-white hover:bg-slate-900 disabled:opacity-50 inline-flex items-center gap-1.5"
              >
                <CheckCircle2 className="w-3.5 h-3.5" />
                <span>{isAr ? 'فحص ربط التدقيق التاريخي' : 'Run Backfill Dry-Run'}</span>
              </button>
            </div>
          </div>

          {govError && (
            <div className="p-3 rounded-lg bg-rose-50 border border-rose-200 text-rose-800 text-xs mb-3">
              {govError}
            </div>
          )}

          <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
            {importDryRun && (
              <div className="p-4 rounded-lg bg-slate-50 border border-slate-200 text-xs space-y-1.5" data-testid="v2-import-dry-run-result">
                <div className="font-bold text-slate-900">
                  {isAr ? 'نتيجة فحص استيراد V2' : 'V2 Import Dry-Run Result'}
                </div>
                <div>SHA-256: <span className="font-mono">{importDryRun.sourceJsonSha256.slice(0, 16)}...</span></div>
                <div>
                  {isAr
                    ? `المجالات: ${importDryRun.uniqueDomainsCount} | الأسئلة: ${importDryRun.uniqueQuestionsCount} | الأدلة: ${importDryRun.uniqueEvidenceItemsCount}`
                    : `Domains: ${importDryRun.uniqueDomainsCount} | Questions: ${importDryRun.uniqueQuestionsCount} | Evidence: ${importDryRun.uniqueEvidenceItemsCount}`}
                </div>
                <div>
                  {isAr
                    ? `نقص الترجمة الإنجليزية — الأسئلة: ${importDryRun.questionsWithMissingEnTranslation} | الأدلة: ${importDryRun.evidenceItemsWithMissingEnTranslation}`
                    : `Missing EN — Questions: ${importDryRun.questionsWithMissingEnTranslation} | Evidence: ${importDryRun.evidenceItemsWithMissingEnTranslation}`}
                </div>
                <div>
                  {isAr ? 'بوابة التفعيل: ' : 'Activation Gate: '}
                  <span className={importDryRun.activationGatePassed ? 'text-emerald-700 font-bold' : 'text-amber-700 font-bold'}>
                    {importDryRun.activationGatePassed ? 'PASSED' : 'BLOCKED'}
                  </span>
                </div>
              </div>
            )}

            {backfillDryRun && (
              <div className="p-4 rounded-lg bg-slate-50 border border-slate-200 text-xs space-y-1.5" data-testid="v2-backfill-dry-run-result">
                <div className="font-bold text-slate-900">
                  {isAr ? 'نتيجة فحص الربط التاريخي' : 'Legacy Backfill Dry-Run Result'}
                </div>
                <div>
                  {isAr
                    ? `الإجمالي: ${backfillDryRun.totalAudits} | مرتبط مسبقاً: ${backfillDryRun.alreadyBound} | قابل للاستنتاج: ${backfillDryRun.resolvableFromArtifacts + backfillDryRun.resolvableBySoleV1Rule}`
                    : `Total: ${backfillDryRun.totalAudits} | Bound: ${backfillDryRun.alreadyBound} | Resolvable: ${backfillDryRun.resolvableFromArtifacts + backfillDryRun.resolvableBySoleV1Rule}`}
                </div>
                <div>
                  {isAr
                    ? `تعارضات: ${backfillDryRun.conflictingReferences} | مراجعة يدوية: ${backfillDryRun.manualReviewRequired}`
                    : `Conflicts: ${backfillDryRun.conflictingReferences} | Manual Review: ${backfillDryRun.manualReviewRequired}`}
                </div>
                <div>Fingerprint: <span className="font-mono">{backfillDryRun.dryRunFingerprint.slice(0, 16)}...</span></div>
              </div>
            )}
          </div>
        </div>
      )}
    </div>
  );
}
