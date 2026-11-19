using System;
using Microsoft.Extensions.Options;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Services.Compliance
{
    /// <summary>
    /// Isolated institutional policy configuration for compliance levels and risk classification.
    /// Keeps institutional scoring rules explicitly separated from fixed domain invariants so
    /// unapproved university thresholds are never hardcoded as fixed institutional truth.
    /// </summary>
    public sealed class InstitutionalCompliancePolicyOptions
    {
        /// <summary>
        /// When true (default), T-10 audit closure requires an explicit Quality Manager
        /// FinalComplianceRating selection rather than silently defaulting to Compliant.
        /// </summary>
        public bool RequireExplicitQmFinalComplianceRating { get; set; } = true;

        /// <summary>
        /// Optional advisory indicator thresholds used only when explicitly configured.
        /// University internal audit manual p.9 lists rating options without numerical cutoffs,
        /// so automated numeric-to-grade derivation stays opt-in and transparent.
        /// </summary>
        public bool EnableAdvisoryThresholdHints { get; set; } = false;
        public double ExcellentMinPercentage { get; set; } = 90.0;
        public double VeryGoodMinPercentage { get; set; } = 80.0;
        public double GoodMinPercentage { get; set; } = 70.0;
    }

    public sealed record InstitutionalAssessmentEvaluation(
        string ComplianceLevelAr,
        string ComplianceLevelEn,
        string RiskLevelAr,
        string RiskLevelEn,
        string ThresholdPolicyNoteAr,
        string ThresholdPolicyNoteEn);

    public interface IInstitutionalCompliancePolicy
    {
        InstitutionalCompliancePolicyOptions Options { get; }
        string ValidateOrResolveClosureRating(string? rawRating);
        (string RatingAr, string RatingEn) ResolveOfficialInstitutionalRating(string? rawRating, string? fallbackClosureRating = null);
        InstitutionalAssessmentEvaluation EvaluateAssessmentLabels(
            string? explicitComplianceRating,
            string? explicitRiskLevel,
            double? evidenceCoveragePct,
            int majorNonConformancesCount,
            int minorOrObservationCount,
            int unclassifiedRequirementsCount,
            int pendingSecurityScansCount);
    }

    public sealed class InstitutionalCompliancePolicy : IInstitutionalCompliancePolicy
    {
        public InstitutionalCompliancePolicyOptions Options { get; }

        public InstitutionalCompliancePolicy(IOptions<InstitutionalCompliancePolicyOptions>? options = null)
        {
            Options = options?.Value ?? new InstitutionalCompliancePolicyOptions();
        }

        public string ValidateOrResolveClosureRating(string? rawRating)
        {
            var trimmed = (rawRating ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.TransitionBlockedPendingInstitutionalDecision,
                    "تصنيف الامتثال النهائي (FinalComplianceRating) إلزامي عند الإغلاق ولا يتم افتراضه تلقائياً؛ القيم المعتمدة: Compliant أو PartiallyCompliant أو NonCompliant.");
            }

            return trimmed switch
            {
                "Compliant" => "Compliant",
                "PartiallyCompliant" => "PartiallyCompliant",
                "NonCompliant" => "NonCompliant",
                _ => throw new TransitionValidationException(
                    AuditTransitionErrorCodes.TransitionBlockedPendingInstitutionalDecision,
                    $"تصنيف الامتثال النهائي '{trimmed}' غير مدعوم؛ القيم المعتمدة: Compliant أو PartiallyCompliant أو NonCompliant.")
            };
        }

        public InstitutionalAssessmentEvaluation EvaluateAssessmentLabels(
            string? explicitComplianceRating,
            string? explicitRiskLevel,
            double? evidenceCoveragePct,
            int majorNonConformancesCount,
            int minorOrObservationCount,
            int unclassifiedRequirementsCount,
            int pendingSecurityScansCount)
        {
            string levelAr;
            string levelEn;

            var normalizedExplicit = (explicitComplianceRating ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(normalizedExplicit))
            {
                (levelAr, levelEn) = normalizedExplicit switch
                {
                    "Compliant" or "Excellent" or "ممتاز" => ("ممتاز (ممتثل)", "Excellent (Compliant)"),
                    "VeryGood" or "Very Good" or "جيد جداً" => ("جيد جداً", "Very Good"),
                    "PartiallyCompliant" or "Good" or "جيد" => ("جيد (امتثال جزئي)", "Good (Partially Compliant)"),
                    "Acceptable" or "مقبول" => ("مقبول", "Acceptable"),
                    "NonCompliant" or "Weak" or "ضعيف" => ("ضعيف (غير ممتثل)", "Weak (Non-Compliant)"),
                    _ => (normalizedExplicit, normalizedExplicit)
                };
            }
            else if (Options.EnableAdvisoryThresholdHints && evidenceCoveragePct.HasValue && unclassifiedRequirementsCount == 0 && pendingSecurityScansCount == 0)
            {
                if (majorNonConformancesCount == 0 && evidenceCoveragePct.Value >= Options.ExcellentMinPercentage)
                {
                    (levelAr, levelEn) = ("ممتاز", "Excellent");
                }
                else if (majorNonConformancesCount == 0 && evidenceCoveragePct.Value >= Options.VeryGoodMinPercentage)
                {
                    (levelAr, levelEn) = ("جيد جداً", "Very Good");
                }
                else if (evidenceCoveragePct.Value >= Options.GoodMinPercentage)
                {
                    (levelAr, levelEn) = ("جيد", "Good");
                }
                else
                {
                    (levelAr, levelEn) = ("ضعيف", "Weak");
                }
            }
            else
            {
                (levelAr, levelEn) = (
                    "غير محدد (بانتظار اعتماد مدير الجودة وفق سياسة الجامعة)",
                    "Unspecified (Pending Quality Manager Decision per Institutional Policy)");
            }

            string riskAr;
            string riskEn;
            var normalizedRisk = (explicitRiskLevel ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(normalizedRisk))
            {
                (riskAr, riskEn) = normalizedRisk switch
                {
                    "High" or "عالي" => ("عالي", "High"),
                    "Medium" or "متوسط" => ("متوسط", "Medium"),
                    "Low" or "منخفض" => ("منخفض", "Low"),
                    _ => (normalizedRisk, normalizedRisk)
                };
            }
            else if (Options.EnableAdvisoryThresholdHints && unclassifiedRequirementsCount == 0)
            {
                (riskAr, riskEn) = majorNonConformancesCount > 0
                    ? ("عالي", "High")
                    : (minorOrObservationCount > 0 || pendingSecurityScansCount > 0 ? ("متوسط", "Medium") : ("منخفض", "Low"));
            }
            else
            {
                (riskAr, riskEn) = (
                    "غير محدد (بانتظار تقييم المخاطر المعتمد)",
                    "Unspecified (Pending Formal Risk Assessment)");
            }

            var noteAr = Options.EnableAdvisoryThresholdHints
                ? $"تستند التقديرات الاستشارية إلى نسب التكوين المؤسسي القابلة للتعديل ({Options.ExcellentMinPercentage}% / {Options.VeryGoodMinPercentage}% / {Options.GoodMinPercentage}%)."
                : "دليل التدقيق الداخلي بالجامعة يحدد خيارات التصنيف دون نسب قطعية ثابتة؛ لذا يظل تحديد مستوى الالتزام والمخاطر النهائي قراراً صريحاً لمدير الجودة.";

            var noteEn = Options.EnableAdvisoryThresholdHints
                ? $"Advisory rating hints apply configurable institutional cutoffs ({Options.ExcellentMinPercentage}% / {Options.VeryGoodMinPercentage}% / {Options.GoodMinPercentage}%)."
                : "The university internal audit manual specifies qualitative categories without numeric cutoffs; final compliance & risk levels remain explicit Quality Manager decisions.";

            return new InstitutionalAssessmentEvaluation(levelAr, levelEn, riskAr, riskEn, noteAr, noteEn);
        }

        public (string RatingAr, string RatingEn) ResolveOfficialInstitutionalRating(string? rawRating, string? fallbackClosureRating = null)
        {
            var trimmed = (rawRating ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(trimmed))
            {
                return trimmed switch
                {
                    "Excellent" or "ممتاز" => ("ممتاز", "Excellent"),
                    "VeryGood" or "Very Good" or "جيد جداً" or "جيد جدا" => ("جيد جداً", "Very Good"),
                    "Good" or "جيد" => ("جيد", "Good"),
                    "Acceptable" or "مقبول" => ("مقبول", "Acceptable"),
                    "Weak" or "ضعيف" => ("ضعيف", "Weak"),
                    _ => throw new ArgumentException(
                        $"التقدير المؤسسي '{trimmed}' غير مطابق لسلم كتاب التدقيق الداخلي الرسمي (ممتاز / جيد جداً / جيد / مقبول / ضعيف).")
                };
            }

            if (!string.IsNullOrWhiteSpace(fallbackClosureRating))
            {
                return fallbackClosureRating.Trim() switch
                {
                    "Compliant" => ("غير محدد (إغلاق ممتثل — يرجى تحديد التقدير الخماسي صراحة)", "Unspecified (Closure: Compliant — select 5-tier rating)"),
                    "PartiallyCompliant" => ("غير محدد (إغلاق جزئي — يرجى تحديد التقدير الخماسي صراحة)", "Unspecified (Closure: Partially Compliant — select 5-tier rating)"),
                    "NonCompliant" => ("غير محدد (إغلاق غير ممتثل — يرجى تحديد التقدير الخماسي صراحة)", "Unspecified (Closure: Non-Compliant — select 5-tier rating)"),
                    _ => ("غير محدد", "Unspecified")
                };
            }

            return ("غير محدد", "Unspecified");
        }
    }
}

