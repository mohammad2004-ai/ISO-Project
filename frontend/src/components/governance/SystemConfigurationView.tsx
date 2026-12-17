import React, { useEffect, useState } from 'react';
import { ShieldCheck, CheckCircle2, AlertTriangle, Languages, Database, Cpu } from 'lucide-react';
import {
  fetchDetailedHealth,
  runV2CatalogueImportDryRun,
  runLegacyBackfillDryRun,
  type DetailedHealthStatus
} from '../../services/api';
import type {
  AuditChecklistBackfillDryRunReport,
  V2CatalogueImportDryRunReport
} from '../../types/api';

interface SystemConfigurationViewProps {
  isRtl: boolean;
  isQualityManager: boolean;
}

export const SystemConfigurationView: React.FC<SystemConfigurationViewProps> = ({
  isRtl,
  isQualityManager
}) => {
  const [importDryRun, setImportDryRun] = useState<V2CatalogueImportDryRunReport | null>(null);
  const [backfillDryRun, setBackfillDryRun] = useState<AuditChecklistBackfillDryRunReport | null>(null);
  const [healthDetails, setHealthDetails] = useState<DetailedHealthStatus | null>(null);
  const [loading, setLoading] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!isQualityManager || typeof fetchDetailedHealth !== 'function') return;
    let active = true;
    fetchDetailedHealth()
      .then((res) => {
        if (active) setHealthDetails(res);
      })
      .catch(() => {
        // Non-blocking: readiness card degrades silently if unavailable in unit tests
      });
    return () => {
      active = false;
    };
  }, [isQualityManager]);

  if (!isQualityManager) {
    return (
      <div className="bg-white rounded-xl border border-amber-200 p-6 text-xs text-amber-900">
        {isRtl
          ? 'هذا القسم مقصور على مدير الجودة المخول فقط.'
          : 'This technical configuration area is restricted to authorized Quality Manager users.'}
      </div>
    );
  }

  const handleRunImportDryRun = async () => {
    setLoading(true);
    setError(null);
    try {
      const report = await runV2CatalogueImportDryRun();
      setImportDryRun(report);
    } catch (err) {
      setError(err instanceof Error ? err.message : (isRtl ? 'فشل فحص استيراد V2' : 'V2 import dry-run failed'));
    } finally {
      setLoading(false);
    }
  };

  const handleRunBackfillDryRun = async () => {
    setLoading(true);
    setError(null);
    try {
      const report = await runLegacyBackfillDryRun();
      setBackfillDryRun(report);
    } catch (err) {
      setError(err instanceof Error ? err.message : (isRtl ? 'فشل فحص التدقيقات السابقة' : 'Legacy backfill dry-run failed'));
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="space-y-6" dir={isRtl ? 'rtl' : 'ltr'} data-testid="system-configuration-view">
      {healthDetails && (
        <div className="bg-white border border-slate-200 rounded-xl p-4 shadow-xs grid grid-cols-2 sm:grid-cols-4 gap-3 text-xs" data-testid="system-readiness-summary">
          <div className="flex items-center gap-2.5 p-2.5 rounded-lg bg-slate-50 border border-slate-200/80">
            <Cpu className={`w-4 h-4 shrink-0 ${healthDetails.aiEnabled ? 'text-emerald-600' : 'text-slate-400'}`} />
            <div>
              <div className="text-[11px] text-slate-500">{isRtl ? 'وكلاء الذكاء الاصطناعي' : 'AI Advisory Agents'}</div>
              <div className={`font-semibold ${healthDetails.aiEnabled ? 'text-emerald-700' : 'text-slate-700'}`}>
                {healthDetails.aiEnabled ? (isRtl ? 'مفعّل ومتاح' : 'Enabled') : (isRtl ? 'معطّل' : 'Disabled')}
              </div>
            </div>
          </div>
          <div className="flex items-center gap-2.5 p-2.5 rounded-lg bg-slate-50 border border-slate-200/80">
            <Database className="w-4 h-4 shrink-0 text-slate-600" />
            <div>
              <div className="text-[11px] text-slate-500">{isRtl ? 'محرك التخزين' : 'Storage Engine'}</div>
              <div className="font-semibold text-slate-800">{healthDetails.database}</div>
            </div>
          </div>
          <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-200/80">
            <div className="text-[11px] text-slate-500">{isRtl ? 'الدورة الأكاديمية' : 'Academic Cycle'}</div>
            <div className="font-semibold text-slate-800">{healthDetails.activeAcademicCycle || '—'}</div>
          </div>
          <div className="p-2.5 rounded-lg bg-slate-50 border border-slate-200/80">
            <div className="text-[11px] text-slate-500">{isRtl ? 'بيئة التشغيل' : 'Environment'}</div>
            <div className="font-semibold text-slate-800">{healthDetails.environment}</div>
          </div>
        </div>
      )}

      <div className="bg-white border border-slate-200 rounded-xl p-6 shadow-xs space-y-4">
        <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
          <div>
            <div className="flex items-center gap-2 text-base font-bold text-slate-900">
              <ShieldCheck className="w-5 h-5 text-emerald-600" />
              <span>{isRtl ? 'حوكمة دليل التدقيق V2 والربط التاريخي (فحص فقط)' : 'QM V2 Catalogue & Legacy Backfill Governance (Read-Only Inspection)'}</span>
            </div>
            <p className="text-xs text-slate-600 mt-1">
              {isRtl
                ? 'تشخيصات تقنية للقراءة فقط (Dry-Run) قبل أي تفعيل أو ترحيل. لا تعدّل هذه الفحوصات أي سجلات تدقيق أو أدلة.'
                : 'Read-only pre-activation diagnostics (Dry-Run). These inspections do not modify audit records, checklists, or evidence.'}
            </p>
          </div>
          <div className="flex flex-wrap gap-2">
            <button
              type="button"
              data-testid="btn-v2-import-dry-run"
              onClick={handleRunImportDryRun}
              disabled={loading}
              className="px-3.5 py-2 rounded-lg bg-indigo-600 hover:bg-indigo-700 text-white text-xs font-semibold disabled:opacity-50"
            >
              {isRtl ? 'فحص استيراد الدليل V2 (Dry-Run)' : 'Run V2 Import Dry-Run'}
            </button>
            <button
              type="button"
              data-testid="btn-v2-backfill-dry-run"
              onClick={handleRunBackfillDryRun}
              disabled={loading}
              className="px-3.5 py-2 rounded-lg bg-slate-800 hover:bg-slate-900 text-white text-xs font-semibold disabled:opacity-50"
            >
              {isRtl ? 'فحص التدقيقات التاريخية (Backfill)' : 'Run Backfill Dry-Run'}
            </button>
          </div>
        </div>

        {error && (
          <div className="p-3 rounded-lg bg-rose-50 border border-rose-200 text-rose-800 text-xs flex items-center gap-2">
            <AlertTriangle className="w-4 h-4 shrink-0" />
            <span>{error}</span>
          </div>
        )}

        {importDryRun && (
          <div data-testid="v2-import-dry-run-result" className="grid grid-cols-1 md:grid-cols-2 gap-4 pt-2">
            {/* 1. Structural / Source Validation */}
            <div className="p-4 rounded-xl bg-indigo-50/50 border border-indigo-200 text-xs space-y-2">
              <div className="font-bold text-indigo-950 flex items-center gap-1.5">
                <Database className="w-4 h-4 text-indigo-600" />
                <span>{isRtl ? 'التحقق البنيوي وسلامة المصدر (Dry-Run)' : 'Structural & Source Validation (Inspection Only)'}</span>
              </div>
              <div className="text-slate-700">
                <span className="font-semibold">{isRtl ? 'الدليل المستهدف: ' : 'Target Catalogue: '}</span>
                <span className="font-mono">{importDryRun.targetChecklistCode} v{importDryRun.targetVersion}</span>
              </div>
              <div className="text-slate-700">
                {isRtl
                  ? `المجالات: ${importDryRun.uniqueDomainsCount} · الأسئلة: ${importDryRun.uniqueQuestionsCount} · الأدلة: ${importDryRun.uniqueEvidenceItemsCount}`
                  : `Domains: ${importDryRun.uniqueDomainsCount} · Questions: ${importDryRun.uniqueQuestionsCount} · Evidence: ${importDryRun.uniqueEvidenceItemsCount}`}
              </div>
              <div className="flex items-center gap-1.5 pt-1">
                <CheckCircle2 className={`w-4 h-4 ${importDryRun.activationGatePassed ? 'text-emerald-600' : 'text-amber-600'}`} />
                <span className="font-semibold">{isRtl ? 'بوابة التفعيل البنيوية: ' : 'Structural Activation Gate: '}</span>
                <span className={importDryRun.activationGatePassed ? 'text-emerald-700 font-bold' : 'text-amber-800 font-bold'}>
                  {importDryRun.activationGatePassed ? 'PASSED' : 'BLOCKED'}
                </span>
              </div>
            </div>

            {/* 2. Bilingual Content Readiness */}
            <div className="p-4 rounded-xl bg-amber-50/60 border border-amber-200 text-xs space-y-2">
              <div className="font-bold text-amber-950 flex items-center gap-1.5">
                <Languages className="w-4 h-4 text-amber-700" />
                <span>{isRtl ? 'جاهزية المحتوى ثنائي اللغة (العربية / الإنجليزية)' : 'Bilingual Content Readiness (Arabic / English)'}</span>
              </div>
              <div className="text-slate-800">
                {isRtl
                  ? `أسئلة بانتظار الترجمة الإنجليزية: ${importDryRun.questionsWithMissingEnTranslation} من ${importDryRun.uniqueQuestionsCount}`
                  : `Questions pending English translation: ${importDryRun.questionsWithMissingEnTranslation} of ${importDryRun.uniqueQuestionsCount}`}
              </div>
              <div className="text-slate-800">
                {isRtl
                  ? `أدلة بانتظار الترجمة الإنجليزية: ${importDryRun.evidenceItemsWithMissingEnTranslation} من ${importDryRun.uniqueEvidenceItemsCount}`
                  : `Evidence items pending English translation: ${importDryRun.evidenceItemsWithMissingEnTranslation} of ${importDryRun.uniqueEvidenceItemsCount}`}
              </div>
              <p className="text-[11px] text-amber-900 pt-1">
                {isRtl
                  ? 'ملاحظة: اجتياز التحقق البنيوي لا يعني اكتمال الترجمة الإنجليزية؛ النص العربي الأصلي محفوظ والنصوص الإنجليزية الناقصة تبقى بانتظار المراجعة المعتمدة.'
                  : 'Note: A structural pass does not mean full bilingual translation readiness; original Arabic wording is preserved and missing English text remains pending review.'}
              </p>
            </div>
          </div>
        )}

        {backfillDryRun && (
          <div className="p-4 rounded-xl bg-slate-50 border border-slate-200 text-xs space-y-1">
            <div className="font-bold text-slate-900">
              {isRtl ? 'نتيجة فحص التدقيقات التاريخية (للقراءة فقط):' : 'Legacy Audit Backfill Dry-Run (Read-Only):'}
            </div>
            <div className="text-slate-700">
              {isRtl
                ? `الإجمالي: ${backfillDryRun.totalAudits} · مرتبطة مسبقاً: ${backfillDryRun.alreadyBound} · قابلة للربط: ${backfillDryRun.resolvableBySoleV1Rule} · عوائق: ${(backfillDryRun.conflictingReferences > 0 || backfillDryRun.missingChild > 0 || backfillDryRun.manualReviewRequired > 0) ? 'نعم' : 'لا'}`
                : `Total: ${backfillDryRun.totalAudits} · Already Bound: ${backfillDryRun.alreadyBound} · Resolvable: ${backfillDryRun.resolvableBySoleV1Rule} · Blocking: ${(backfillDryRun.conflictingReferences > 0 || backfillDryRun.missingChild > 0 || backfillDryRun.manualReviewRequired > 0) ? 'YES' : 'NO'}`}
            </div>
          </div>
        )}
      </div>
    </div>
  );
};
