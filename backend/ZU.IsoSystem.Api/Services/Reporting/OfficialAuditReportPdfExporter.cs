using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Services.Reporting
{
    /// <summary>
    /// Pure .NET 10 PDF 1.4 generator for Zarqa University Official 10-Section ISO Audit Reports.
    /// Embeds a system TrueType Unicode font (Tahoma/Arial) as Type0/CIDFontType2 with /ToUnicode CMap
    /// and Arabic Presentation Forms-B contextual shaping + RTL/LTR bidirectional line ordering.
    /// Zero external PDF NuGet dependencies required.
    /// </summary>
    public static class OfficialAuditReportPdfExporter
    {
        private const double PageWidth = 595.28;   // A4 width in points
        private const double PageHeight = 841.89;  // A4 height in points
        private const double MarginLeft = 42.0;
        private const double MarginRight = 42.0;
        private const double MarginTop = 48.0;
        private const double MarginBottom = 46.0;
        private static readonly double ContentWidth = PageWidth - MarginLeft - MarginRight;

        public static byte[] Generate(OfficialAuditReportDto report, ReportExportLanguage language)
        {
            ArgumentNullException.ThrowIfNull(report);

            var font = TrueTypeFontLoader.TryLoadSystemUnicodeFont();
            var builder = new PdfDocumentBuilder(font);

            BuildBanner(builder, report, language);
            BuildSection1(builder, report.Section1GeneralInfo, language);
            BuildSection2(builder, report.Section2AuditScope, language);
            BuildSection3(builder, report.Section3Methodology, language);
            BuildSection4(builder, report.Section4Strengths, language);
            BuildSection5(builder, report.Section5NonConformities, language);
            BuildSection6(builder, report.Section6OpportunitiesForImprovement, language);
            BuildSection7(builder, report.Section7Recommendations, language);
            BuildSection8(builder, report.Section8OverallAssessment, language);
            BuildSection9(builder, report.Section9Conclusion, language);
            BuildSection10(builder, report.Section10Approvals, language);
            BuildChecklistAppendix(builder, report.ChecklistAppendix, language);

            return builder.BuildPdfBytes(report.ReportNumber);
        }

        private static bool IsRtlPrimary(ReportExportLanguage lang) => lang != ReportExportLanguage.En;

        private static string Pick(ReportExportLanguage lang, string ar, string en) => lang switch
        {
            ReportExportLanguage.Ar => string.IsNullOrWhiteSpace(ar) ? en : ar,
            ReportExportLanguage.En => string.IsNullOrWhiteSpace(en) ? ar : en,
            _ => string.IsNullOrWhiteSpace(ar) ? en : (string.IsNullOrWhiteSpace(en) || ar == en ? ar : $"{ar} | {en}")
        };

        private static void AddBilingualAwareParagraph(PdfDocumentBuilder b, ReportExportLanguage lang, string ar, string en, double fontSize, bool bold, double indent, double extraSpacingAfter)
        {
            if (lang == ReportExportLanguage.Bilingual && !string.IsNullOrWhiteSpace(ar) && !string.IsNullOrWhiteSpace(en) && !string.Equals(ar, en, StringComparison.Ordinal))
            {
                b.AddParagraph(ar, fontSize, bold, rtl: true, indent: indent, extraSpacingAfter: 1);
                b.AddParagraph(en, fontSize, bold, rtl: false, indent: indent, extraSpacingAfter: extraSpacingAfter);
                return;
            }
            b.AddParagraph(Pick(lang, ar, en), fontSize, bold, IsRtlPrimary(lang), indent, extraSpacingAfter);
        }

        private static void AddBilingualAwareBullet(PdfDocumentBuilder b, ReportExportLanguage lang, string ar, string en)
        {
            if (lang == ReportExportLanguage.Bilingual && !string.IsNullOrWhiteSpace(ar) && !string.IsNullOrWhiteSpace(en) && !string.Equals(ar, en, StringComparison.Ordinal))
            {
                b.AddBullet(ar, rtl: true);
                b.AddParagraph($"  {en}", 8.5, bold: false, rtl: false, indent: 16, extraSpacingAfter: 3);
                return;
            }
            b.AddBullet(Pick(lang, ar, en), IsRtlPrimary(lang));
        }

        private static void AddBilingualAwareKeyValue(PdfDocumentBuilder b, ReportExportLanguage lang, string labelAr, string labelEn, string valAr, string valEn)
        {
            if (lang == ReportExportLanguage.Bilingual && !string.IsNullOrWhiteSpace(valAr) && !string.IsNullOrWhiteSpace(valEn) && !string.Equals(valAr, valEn, StringComparison.Ordinal) && (valAr.Length > 32 || valEn.Length > 32))
            {
                b.AddKeyValue(labelAr, valAr, rtl: true);
                b.AddKeyValue(labelEn, valEn, rtl: false);
                return;
            }
            b.AddKeyValue(Pick(lang, labelAr, labelEn), Pick(lang, valAr, valEn), IsRtlPrimary(lang));
        }

        private static void BuildBanner(PdfDocumentBuilder b, OfficialAuditReportDto report, ReportExportLanguage lang)
        {
            bool rtl = IsRtlPrimary(lang);
            b.DrawHeadingBox(
                Pick(lang, "جامعة الزرقاء — تقرير التدقيق الداخلي الرسمي", "Zarqa University — Official Internal Audit Report"),
                Pick(lang,
                    $"رقم التقرير: {report.ReportNumber} | حالة التقرير: {report.ReportStatus} | تاريخ الإصدار: {report.GeneratedAtUtc:yyyy-MM-dd HH:mm} UTC",
                    $"Report No: {report.ReportNumber} | Status: {report.ReportStatus} | Generated: {report.GeneratedAtUtc:yyyy-MM-dd HH:mm} UTC"),
                rtl);

            AddBilingualAwareParagraph(b, lang, report.OverallStatementAr, report.OverallStatementEn, 9.5, bold: false, indent: 4, extraSpacingAfter: 6);
        }

        private static void BuildSection1(PdfDocumentBuilder b, ReportSection1GeneralInfoDto s1, ReportExportLanguage lang)
        {
            bool rtl = IsRtlPrimary(lang);
            b.AddSectionHeader(1, Pick(lang, "أولاً: البيانات العامة", "1. General Information"), rtl);
            b.AddKeyValue(Pick(lang, "الجهة الخاضعة للتدقيق", "Audited Entity"), Pick(lang, s1.AuditedEntityAr, s1.AuditedEntityEn) + $" ({s1.AuditedEntityCode})", rtl);
            b.AddKeyValue(Pick(lang, "نوع التدقيق", "Audit Type"), Pick(lang, s1.AuditTypeAr, s1.AuditTypeEn), rtl);
            b.AddKeyValue(Pick(lang, "فترة التدقيق", "Audit Period"), $"{s1.AuditStartDate:yyyy-MM-dd} -> {s1.AuditEndDate:yyyy-MM-dd}", rtl);
            b.AddKeyValue(Pick(lang, "المدقق / فريق التدقيق", "Lead Auditor / Team"), Pick(lang, s1.AuditorNameAr, s1.AuditorNameEn), rtl);
            b.AddKeyValue(Pick(lang, "المعيار المرجعي", "Reference Standard"), Pick(lang, s1.ReferenceStandardAr, s1.ReferenceStandardEn), rtl);
            b.AddKeyValue(Pick(lang, "رمز الدورة والحالة", "Cycle & Status"), $"{s1.AuditCycleCode} | {s1.CurrentAuditStatus}", rtl);
            b.AddKeyValue(
                Pick(lang, "حالة التفويض والمصدر المؤسسي", "Authorization & Provenance"),
                $"{s1.AuthorizationGateStatus} | {s1.AuthorizationProvenanceStatus ?? "Unverified"} | {(string.IsNullOrWhiteSpace(s1.AuthorizationProgrammeRef) ? "-" : s1.AuthorizationProgrammeRef)} ({s1.AuthorizationCycleLabel ?? "-"})",
                rtl);
            if (!string.IsNullOrWhiteSpace(s1.AuthorizationSourceDocumentId) || !string.IsNullOrWhiteSpace(s1.AuthorizationIssuingAuthority))
            {
                b.AddKeyValue(
                    Pick(lang, "مرجع الوثيقة المُقرّ من مدير الجودة والجهة المُصدرة", "QM-Attested Document Reference & Authority"),
                    $"{s1.AuthorizationSourceDocumentId ?? "-"} | {s1.AuthorizationIssuingAuthority ?? "-"}",
                    rtl);
            }
            b.AddKeyValue(
                Pick(lang, "عنوان وثيقة التفويض", "Authorization Document Title"),
                string.IsNullOrWhiteSpace(s1.AuthorizationDocumentTitle) ? "-" : s1.AuthorizationDocumentTitle,
                rtl);
            b.AddParagraph(Pick(lang, s1.ManualReferenceNoteAr, s1.ManualReferenceNoteEn), 8.5, false, rtl, 6, 4);
        }

        private static void BuildSection2(PdfDocumentBuilder b, ReportSection2AuditScopeDto s2, ReportExportLanguage lang)
        {
            bool rtl = IsRtlPrimary(lang);
            b.AddSectionHeader(2, Pick(lang, "ثانياً: نطاق التدقيق", "2. Audit Scope"), rtl);
            AddBilingualAwareParagraph(b, lang, s2.ScopeNarrativeAr, s2.ScopeNarrativeEn, 9.5, false, 4, 4);
            AddBilingualAwareKeyValue(
                b, lang,
                "ملخص المتطلبات", "Requirements Summary",
                $"إجمالي: {s2.TotalRequirementsCount} | مصنف: {s2.ClassifiedRequirementsCount} | منطبق: {s2.ApplicableRequirementsCount} | غير منطبق: {s2.NotApplicableRequirementsCount} | غير مصنف: {s2.UnclassifiedRequirementsCount}",
                $"Total: {s2.TotalRequirementsCount} | Classified: {s2.ClassifiedRequirementsCount} | Applicable: {s2.ApplicableRequirementsCount} | Not Applicable: {s2.NotApplicableRequirementsCount} | Unclassified: {s2.UnclassifiedRequirementsCount}");

            b.AddKeyValue(
                Pick(lang, "اعتماد وتثبيت النطاق", "Scope Ratification & Snapshot"),
                s2.IsScopeRatified
                    ? $"{s2.ScopeRatifiedAtUtc:yyyy-MM-dd HH:mm} UTC | SHA256: {ShortHash(s2.ScopeSnapshotSha256)}"
                    : Pick(lang, "غير معتمد / غير مثبت بعد", "Not Yet Ratified / Frozen"),
                rtl);

            if (!string.IsNullOrWhiteSpace(s2.ExemptionDecreeReference) || !string.IsNullOrWhiteSpace(s2.ExemptionJustification))
            {
                b.AddKeyValue(
                    Pick(lang, "إعفاء الصلاحية الصفرية", "Zero-Applicability Exemption"),
                    $"{s2.ExemptionDecreeReference} — {s2.ExemptionJustification}",
                    rtl);
            }

            foreach (var req in s2.Requirements)
            {
                var lineAr = $"[{req.ClauseNumber} | {req.RequirementCode}] {req.DescriptionAr} — {req.ApplicabilityStatus} ({req.EvidenceStateAr})" +
                             (string.IsNullOrWhiteSpace(req.NonApplicabilityJustification) ? "" : $" | {req.NonApplicabilityJustification}");
                var lineEn = $"[{req.ClauseNumber} | {req.RequirementCode}] {req.DescriptionEn} — {req.ApplicabilityStatus} ({req.EvidenceStateEn})" +
                             (string.IsNullOrWhiteSpace(req.NonApplicabilityJustification) ? "" : $" | {req.NonApplicabilityJustification}");
                AddBilingualAwareBullet(b, lang, lineAr, lineEn);
            }

            if (s2.LinkedPolicies.Count > 0)
            {
                b.AddParagraph(Pick(lang, "السياسات والإجراءات المرتبطة بالنطاق:", "Linked Policies & Procedures:"), 9.0, true, rtl, 4, 2);
                foreach (var p in s2.LinkedPolicies)
                {
                    AddBilingualAwareBullet(
                        b, lang,
                        $"{p.PolicyCode} v{p.Version} ({p.Status}) — {p.TitleAr} [SHA256: {ShortHash(p.Sha256Hash)}]",
                        $"{p.PolicyCode} v{p.Version} ({p.Status}) — {p.TitleEn} [SHA256: {ShortHash(p.Sha256Hash)}]");
                }
            }
        }

        private static void BuildSection3(PdfDocumentBuilder b, ReportSection3MethodologyDto s3, ReportExportLanguage lang)
        {
            bool rtl = IsRtlPrimary(lang);
            b.AddSectionHeader(3, Pick(lang, "ثالثاً: منهجية التدقيق", "3. Audit Methodology"), rtl);
            AddBilingualAwareParagraph(b, lang, s3.StandardMethodologyAr, s3.StandardMethodologyEn, 9.5, true, 4, 3);
            AddBilingualAwareParagraph(b, lang, s3.ExecutionTraceSummaryAr, s3.ExecutionTraceSummaryEn, 9.0, false, 4, 3);
            AddBilingualAwareKeyValue(
                b, lang,
                "حالة الأدلة المرفوعة", "Evidence Security & Volume",
                $"وثائق: {s3.EvidenceDocumentsCount} | نسخ مقبولة (Passed): {s3.ActivePassedVersionsCount} | قيد الفحص: {s3.PendingScanVersionsCount} | مرفوضة/محجورة: {s3.FailedOrQuarantinedVersionsCount}",
                $"Documents: {s3.EvidenceDocumentsCount} | Active Passed: {s3.ActivePassedVersionsCount} | Pending Scan: {s3.PendingScanVersionsCount} | Failed/Quarantined: {s3.FailedOrQuarantinedVersionsCount}");

            foreach (var tr in s3.WorkflowHistory)
            {
                b.AddBullet($"{tr.TransitionedAtUtc:yyyy-MM-dd HH:mm} UTC | {tr.FromStatus} -> {tr.ToStatus} | {tr.TriggeredByNameAr} | {tr.Reason}", rtl);
            }
        }

        private static void BuildSection4(PdfDocumentBuilder b, List<ReportStrengthItemDto> s4, ReportExportLanguage lang)
        {
            bool rtl = IsRtlPrimary(lang);
            b.AddSectionHeader(4, Pick(lang, "رابعاً: نقاط القوة", "4. Strengths"), rtl);
            if (s4.Count == 0)
            {
                b.AddParagraph(Pick(lang, "لا توجد نقاط قوة موثقة بأدلة مكتملة حتى تاريخه.", "No substantiated strengths recorded yet."), 9.0, false, rtl, 6, 4);
                return;
            }
            foreach (var item in s4)
            {
                AddBilingualAwareBullet(
                    b, lang,
                    $"#{item.Index} [{item.ClauseNumber}] {item.DescriptionAr} — {item.EvidenceCitation}",
                    $"#{item.Index} [{item.ClauseNumber}] {item.DescriptionEn} — {item.EvidenceCitation}");
            }
        }

        private static void BuildSection5(PdfDocumentBuilder b, List<ReportNonConformityItemDto> s5, ReportExportLanguage lang)
        {
            bool rtl = IsRtlPrimary(lang);
            b.AddSectionHeader(5, Pick(lang, "خامساً: حالات عدم المطابقة", "5. Non-Conformities"), rtl);
            if (s5.Count == 0)
            {
                b.AddParagraph(Pick(lang, "لم يتم تسجيل حالات عدم مطابقة في السجل الرسمي حتى تاريخه.", "No official non-conformities logged as of report generation."), 9.0, false, rtl, 6, 4);
                return;
            }
            var rows = s5.Select(nc => new[]
            {
                nc.Index.ToString(CultureInfo.InvariantCulture),
                $"{nc.ClauseNumber} ({nc.RequirementCode})",
                $"{nc.Severity} / {nc.Status}",
                nc.Description,
                nc.EvidenceCitation
            }).ToList();

            b.DrawTable(
                new[]
                {
                    "#",
                    Pick(lang, "البند / الرمز", "Clause"),
                    Pick(lang, "الدرجة / الحالة", "Severity / Status"),
                    Pick(lang, "الوصف", "Description"),
                    Pick(lang, "الدليل المرجعي", "Evidence")
                },
                rows,
                new[] { 0.06, 0.16, 0.16, 0.36, 0.26 },
                rtl);
        }

        private static void BuildSection6(PdfDocumentBuilder b, List<ReportOpportunityItemDto> s6, ReportExportLanguage lang)
        {
            bool rtl = IsRtlPrimary(lang);
            b.AddSectionHeader(6, Pick(lang, "سادساً: فرص التحسين", "6. Opportunities for Improvement"), rtl);
            if (s6.Count == 0)
            {
                b.AddParagraph(Pick(lang, "لا توجد فرص تحسين مسجلة حالياً.", "No opportunities for improvement recorded."), 9.0, false, rtl, 6, 4);
                return;
            }
            var rows = s6.Select(op => new[]
            {
                op.Index.ToString(CultureInfo.InvariantCulture),
                Pick(lang, op.AreaAr, op.AreaEn),
                op.Observation,
                Pick(lang, op.ImpactAr, op.ImpactEn)
            }).ToList();

            b.DrawTable(
                new[]
                {
                    "#",
                    Pick(lang, "المجال", "Area"),
                    Pick(lang, "الملاحظة", "Observation"),
                    Pick(lang, "الأثر المتوقع", "Impact")
                },
                rows,
                new[] { 0.06, 0.22, 0.44, 0.28 },
                rtl);
        }

        private static void BuildSection7(PdfDocumentBuilder b, List<ReportRecommendationItemDto> s7, ReportExportLanguage lang)
        {
            bool rtl = IsRtlPrimary(lang);
            b.AddSectionHeader(7, Pick(lang, "سابعاً: التوصيات", "7. Recommendations"), rtl);
            if (s7.Count == 0)
            {
                b.AddParagraph(Pick(lang, "لا توجد توصيات مسجلة حالياً.", "No recommendations recorded."), 9.0, false, rtl, 6, 4);
                return;
            }
            var rows = s7.Select(rec => new[]
            {
                rec.Index.ToString(CultureInfo.InvariantCulture),
                Pick(lang, rec.RecommendationAr, rec.RecommendationEn),
                Pick(lang, rec.ActionTypeAr, rec.ActionTypeEn),
                Pick(lang, rec.ResponsibleAr, rec.ResponsibleEn),
                rec.Timeline
            }).ToList();

            b.DrawTable(
                new[]
                {
                    "#",
                    Pick(lang, "التوصية", "Recommendation"),
                    Pick(lang, "النوع", "Type"),
                    Pick(lang, "الجهة المسؤولة", "Responsible"),
                    Pick(lang, "المدة", "Timeline")
                },
                rows,
                new[] { 0.06, 0.42, 0.16, 0.22, 0.14 },
                rtl);
        }

        private static void BuildSection8(PdfDocumentBuilder b, ReportSection8OverallAssessmentDto s8, ReportExportLanguage lang)
        {
            bool rtl = IsRtlPrimary(lang);
            b.AddSectionHeader(8, Pick(lang, "ثامناً: التقييم العام", "8. Overall Assessment"), rtl);
            var rows = new List<string[]>
            {
                new[] { Pick(lang, "التقدير الرسمي (السلم الخماسي)", "Official 5-Tier Rating"), Pick(lang, s8.InstitutionalRatingAr, s8.InstitutionalRatingEn) },
                new[] { Pick(lang, "حالة إغلاق سير العمل", "Workflow Closure Status"), Pick(lang, s8.WorkflowClosureStatusAr, s8.WorkflowClosureStatusEn) },
                new[] { Pick(lang, "مستوى الامتثال التفصيلي", "Compliance Level"), Pick(lang, s8.ComplianceLevelAr, s8.ComplianceLevelEn) },
                new[] { Pick(lang, "نسبة التغطية بالأدلة", "Evidence Coverage %"), Pick(lang, s8.CompliancePercentageDisplayAr, s8.CompliancePercentageDisplayEn) },
                new[] { Pick(lang, "مستوى المخاطر", "Risk Level"), Pick(lang, s8.RiskLevelAr, s8.RiskLevelEn) }
            };
            b.DrawTable(
                new[] { Pick(lang, "المؤشر", "Indicator"), Pick(lang, "القيمة المعتمدة", "Evaluation") },
                rows,
                new[] { 0.34, 0.66 },
                rtl);

            AddBilingualAwareParagraph(b, lang, s8.ThresholdPolicyNoteAr, s8.ThresholdPolicyNoteEn, 8.5, false, 4, 2);
            if (!string.IsNullOrWhiteSpace(s8.DataCompletenessNoteAr) || !string.IsNullOrWhiteSpace(s8.DataCompletenessNoteEn))
            {
                AddBilingualAwareParagraph(b, lang, s8.DataCompletenessNoteAr, s8.DataCompletenessNoteEn, 8.5, true, 4, 4);
            }
        }

        private static void BuildSection9(PdfDocumentBuilder b, ReportSection9ConclusionDto s9, ReportExportLanguage lang)
        {
            bool rtl = IsRtlPrimary(lang);
            b.AddSectionHeader(9, Pick(lang, "تاسعاً: الخلاصة", "9. Conclusion"), rtl);
            AddBilingualAwareParagraph(b, lang, s9.ConclusionAr, s9.ConclusionEn, 9.5, false, 4, 3);
            if (!string.IsNullOrWhiteSpace(s9.MissingDataNoticeAr) || !string.IsNullOrWhiteSpace(s9.MissingDataNoticeEn))
            {
                AddBilingualAwareParagraph(b, lang, s9.MissingDataNoticeAr, s9.MissingDataNoticeEn, 8.5, true, 4, 4);
            }
        }

        private static void BuildSection10(PdfDocumentBuilder b, ReportSection10ApprovalsDto s10, ReportExportLanguage lang)
        {
            bool rtl = IsRtlPrimary(lang);
            b.AddSectionHeader(10, Pick(lang, "عاشراً: الاعتماد والتوقيعات", "10. Approvals & Sign-Off"), rtl);
            var rows = s10.Signatures.Select(sig => new[]
            {
                Pick(lang, sig.RoleAr, sig.RoleEn),
                Pick(lang, sig.NameAr, sig.NameEn),
                Pick(lang, sig.SignOffStatusAr, sig.SignOffStatusEn),
                sig.SignedAtUtc.HasValue ? sig.SignedAtUtc.Value.ToString("yyyy-MM-dd HH:mm") : "-"
            }).ToList();

            b.DrawTable(
                new[]
                {
                    Pick(lang, "الصفة الرسمية", "Official Title"),
                    Pick(lang, "الاسم", "Name"),
                    Pick(lang, "حالة التوقيع", "Sign-Off Status"),
                    Pick(lang, "التاريخ (UTC)", "Date (UTC)")
                },
                rows,
                new[] { 0.28, 0.28, 0.28, 0.16 },
                rtl);

            if (!string.IsNullOrWhiteSpace(s10.ContentSha256))
            {
                b.AddKeyValue(Pick(lang, "بصمة التقرير المعتمد (SHA-256)", "Finalized Report SHA-256"), s10.ContentSha256, rtl);
            }
            AddBilingualAwareParagraph(b, lang, s10.ExternalVerificationNoticeAr, s10.ExternalVerificationNoticeEn, 8.2, false, 4, 3);
            AddBilingualAwareParagraph(b, lang, s10.AdvisoryBoundaryNoticeAr, s10.AdvisoryBoundaryNoticeEn, 8.5, true, 4, 6);
        }

        private static void BuildChecklistAppendix(PdfDocumentBuilder b, ReportChecklistAppendixDto? appendix, ReportExportLanguage lang)
        {
            if (appendix == null) return;
            bool rtl = IsRtlPrimary(lang);
            b.AddSectionHeader(11, Pick(lang, "ملحق: قائمة التدقيق الداخلي الرسمية (13 مجالاً / 31 سؤالاً)", "Appendix: Official University Checklist (13 Domains / 31 Qs)"), rtl);
            AddBilingualAwareParagraph(b, lang, appendix.CompletenessNoticeAr, appendix.CompletenessNoticeEn, 8.8, true, 4, 3);
            b.AddKeyValue(
                Pick(lang, "حالة التفويض للدورة الحالية", "Current Authorization Gate"),
                $"{appendix.AuthorizationGateStatus} | {appendix.AuthorizationProvenanceStatus ?? "Unverified"} {(string.IsNullOrWhiteSpace(appendix.AuthorizationProgrammeRef) ? "" : $"({appendix.AuthorizationProgrammeRef})")} | Cycle: {appendix.AuthorizationCycleLabel ?? "-"} | Unit: {appendix.AuthorizationUnitCode ?? "-"} | Historical: {appendix.HistoricalReferenceCode}",
                rtl);
            if (!string.IsNullOrWhiteSpace(appendix.AuthorizationSourceDocumentId))
            {
                b.AddKeyValue(
                    Pick(lang, "مرجع الوثيقة المُقرّ من مدير الجودة", "QM-Attested Document Reference"),
                    $"{appendix.AuthorizationSourceDocumentId} | {appendix.AuthorizationDocumentTitle ?? "-"} | {appendix.AuthorizationIssuingAuthority ?? "-"}",
                    rtl);
            }
            AddBilingualAwareParagraph(b, lang, appendix.VerificationDisclosureAr, appendix.VerificationDisclosureEn, 8.0, false, 4, 3);

            var rows = appendix.Items.Select(item => new[]
            {
                item.SequenceGlobal.ToString(CultureInfo.InvariantCulture),
                $"{item.DomainCode} ({(item.DomainScope == "Shared" ? Pick(lang, "مشترك", "Shared") : Pick(lang, "خاص", "Unit"))})",
                item.QuestionCode,
                Pick(lang, item.QuestionTextAr, item.QuestionTextEn),
                item.AssessmentStatus,
                item.EvidenceSummary
            }).ToList();

            b.DrawTable(
                new[]
                {
                    "#",
                    Pick(lang, "المجال", "Domain"),
                    Pick(lang, "السؤال", "Code"),
                    Pick(lang, "نص السؤال المعتمد", "Official Question"),
                    Pick(lang, "الحالة", "Status"),
                    Pick(lang, "ملخص الأدلة", "Evidence")
                },
                rows,
                new[] { 0.05, 0.13, 0.11, 0.34, 0.13, 0.24 },
                rtl);
        }

        private static string ShortHash(string? hash)
        {
            if (string.IsNullOrWhiteSpace(hash)) return "N/A";
            return hash.Length <= 16 ? hash : $"{hash[..16]}...";
        }

        // =====================================================================
        // Low-Level Pure C# PDF 1.4 Document Builder & TrueType Unicode Embedder
        // =====================================================================
        private sealed class PdfDocumentBuilder
        {
            private readonly TrueTypeFontData? _font;
            private readonly List<StringBuilder> _pages = new();
            private readonly SortedDictionary<ushort, string> _usedGlyphToUnicode = new();
            private readonly HashSet<char> _usedChars = new();
            private double _cursorY;
            private int _currentPageIndex = -1;

            public PdfDocumentBuilder(TrueTypeFontData? font)
            {
                _font = font;
                NewPage();
            }

            private void NewPage()
            {
                _pages.Add(new StringBuilder());
                _currentPageIndex = _pages.Count - 1;
                _cursorY = PageHeight - MarginTop;
            }

            private StringBuilder CurrentStream => _pages[_currentPageIndex];

            private void EnsureSpace(double neededHeight)
            {
                if (_cursorY - neededHeight < MarginBottom)
                {
                    NewPage();
                }
            }

            public void DrawHeadingBox(string title, string subtitle, bool rtl)
            {
                double xStart = MarginLeft + 8;
                double xEnd = PageWidth - MarginRight - 8;
                double maxW = xEnd - xStart;

                var titleLines = WrapText(title, 12.5, maxW);
                var subLines = WrapText(subtitle, 8.5, maxW);
                double titleStep = 16.5;
                double subStep = 12.0;
                double boxHeight = Math.Max(46, 10 + (titleLines.Count * titleStep) + 4 + (subLines.Count * subStep) + 8);

                EnsureSpace(boxHeight + 12);
                double boxBottom = _cursorY - boxHeight;

                CurrentStream.AppendLine(CultureInfo.InvariantCulture,
                    $"0.92 0.94 0.98 rg {MarginLeft:F2} {boxBottom:F2} {ContentWidth:F2} {boxHeight:F2} re f");
                CurrentStream.AppendLine(CultureInfo.InvariantCulture,
                    $"0.12 0.25 0.45 RG 1.2 w {MarginLeft:F2} {boxBottom:F2} {ContentWidth:F2} {boxHeight:F2} re S");

                double y = _cursorY - 17;
                foreach (var line in titleLines)
                {
                    DrawSingleLine(line, 12.5, xStart, xEnd, y, rtl, 0.08, 0.18, 0.36);
                    y -= titleStep;
                }
                y -= 2;
                foreach (var line in subLines)
                {
                    DrawSingleLine(line, 8.5, xStart, xEnd, y, rtl, 0.20, 0.22, 0.28);
                    y -= subStep;
                }

                _cursorY = boxBottom - 10;
            }

            public void AddSectionHeader(int sectionNum, string title, bool rtl)
            {
                EnsureSpace(56);
                _cursorY -= 4;
                double barBottom = _cursorY - 18;
                CurrentStream.AppendLine(CultureInfo.InvariantCulture,
                    $"0.11 0.24 0.44 rg {MarginLeft:F2} {barBottom:F2} {ContentWidth:F2} 18.00 re f");
                DrawSingleLine(title, 10.5, MarginLeft + 6, PageWidth - MarginRight - 6, barBottom + 5, rtl, 1.0, 1.0, 1.0);
                _cursorY = barBottom - 8;
            }

            public void AddKeyValue(string label, string value, bool rtl)
            {
                string line = $"{label}: {value}";
                AddParagraph(line, 9.0, bold: false, rtl: rtl, indent: 6, extraSpacingAfter: 2);
            }

            public void AddBullet(string text, bool rtl)
            {
                AddParagraph($"• {text}", 8.8, bold: false, rtl: rtl, indent: 12, extraSpacingAfter: 2);
            }

            public void DrawTable(string[] headers, IReadOnlyList<string[]> rows, double[] columnWeights, bool rtl)
            {
                if (headers.Length == 0 || columnWeights.Length != headers.Length) return;

                double totalWeight = columnWeights.Sum();
                double[] widths = columnWeights.Select(w => ContentWidth * (w / totalWeight)).ToArray();

                // Reverse visual column order when RTL so Column #1 sits on the right edge matching Word w:bidiVisual
                int[] visualToLogical = rtl
                    ? Enumerable.Range(0, headers.Length).Reverse().ToArray()
                    : Enumerable.Range(0, headers.Length).ToArray();

                double fontSize = 8.0;
                double lineHeight = 11.2;
                double padX = 4.0;
                double padY = 4.0;

                void RenderRow(string[] cellTexts, bool isHeader, bool altFill)
                {
                    var wrappedCols = new List<string>[headers.Length];
                    int maxLines = 1;
                    for (int vis = 0; vis < headers.Length; vis++)
                    {
                        int log = visualToLogical[vis];
                        string raw = log < cellTexts.Length ? (cellTexts[log] ?? "-") : "-";
                        double availW = Math.Max(18, widths[log] - (2 * padX));
                        wrappedCols[vis] = WrapText(string.IsNullOrWhiteSpace(raw) ? "-" : raw, fontSize, availW);
                        if (wrappedCols[vis].Count > maxLines) maxLines = wrappedCols[vis].Count;
                    }

                    double rowH = (maxLines * lineHeight) + (2 * padY);
                    if (!isHeader && _cursorY - rowH < MarginBottom)
                    {
                        NewPage();
                        RenderRow(headers, isHeader: true, altFill: false);
                    }
                    else if (isHeader && _cursorY - rowH < MarginBottom)
                    {
                        NewPage();
                    }

                    double rowTop = _cursorY;
                    double rowBottom = rowTop - rowH;
                    double curX = MarginLeft;

                    for (int vis = 0; vis < headers.Length; vis++)
                    {
                        int log = visualToLogical[vis];
                        double w = widths[log];

                        if (isHeader)
                        {
                            CurrentStream.AppendLine(CultureInfo.InvariantCulture,
                                $"0.11 0.24 0.44 rg {curX:F2} {rowBottom:F2} {w:F2} {rowH:F2} re f");
                        }
                        else if (altFill)
                        {
                            CurrentStream.AppendLine(CultureInfo.InvariantCulture,
                                $"0.96 0.97 0.99 rg {curX:F2} {rowBottom:F2} {w:F2} {rowH:F2} re f");
                        }

                        CurrentStream.AppendLine(CultureInfo.InvariantCulture,
                            $"0.65 0.72 0.82 RG 0.6 w {curX:F2} {rowBottom:F2} {w:F2} {rowH:F2} re S");

                        double y = rowTop - padY - (lineHeight * 0.78);
                        foreach (var line in wrappedCols[vis])
                        {
                            double tr = isHeader ? 1.0 : 0.1;
                            double tg = isHeader ? 1.0 : 0.1;
                            double tb = isHeader ? 1.0 : 0.12;
                            DrawSingleLine(line, fontSize, curX + padX, curX + w - padX, y, rtl, tr, tg, tb);
                            y -= lineHeight;
                        }

                        curX += w;
                    }

                    _cursorY = rowBottom;
                }

                RenderRow(headers, isHeader: true, altFill: false);
                for (int rIdx = 0; rIdx < rows.Count; rIdx++)
                {
                    RenderRow(rows[rIdx], isHeader: false, altFill: rIdx % 2 == 1);
                }

                _cursorY -= 6;
            }

            public void AddParagraph(string text, double fontSize, bool bold, bool rtl, double indent, double extraSpacingAfter)
            {
                if (string.IsNullOrWhiteSpace(text)) return;

                double xStart = MarginLeft + indent;
                double xEnd = PageWidth - MarginRight - indent;
                double maxLineWidth = Math.Max(120, xEnd - xStart);
                double lineHeight = fontSize * 1.42;

                var wrappedLines = WrapText(text, fontSize, maxLineWidth);
                foreach (var logicalLine in wrappedLines)
                {
                    EnsureSpace(lineHeight + 2);
                    _cursorY -= lineHeight;
                    DrawSingleLine(logicalLine, fontSize, xStart, xEnd, _cursorY + (lineHeight * 0.25), rtl, 0.1, 0.1, 0.12);
                }
                _cursorY -= extraSpacingAfter;
            }

            private List<string> WrapText(string text, double fontSize, double maxWidth)
            {
                var result = new List<string>();
                foreach (var rawParagraph in text.Replace("\r\n", "\n").Split('\n'))
                {
                    var trimmed = rawParagraph.Trim();
                    if (trimmed.Length == 0) continue;

                    var words = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    var current = new StringBuilder();
                    foreach (var word in words)
                    {
                        string candidate = current.Length == 0 ? word : $"{current} {word}";
                        if (MeasureTextWidth(candidate, fontSize) <= maxWidth)
                        {
                            current.Clear();
                            current.Append(candidate);
                        }
                        else
                        {
                            if (current.Length > 0)
                            {
                                result.Add(current.ToString());
                                current.Clear();
                            }

                            if (MeasureTextWidth(word, fontSize) <= maxWidth)
                            {
                                current.Append(word);
                            }
                            else
                            {
                                // Hard wrap long token (e.g., SHA256 hashes or long URIs)
                                var chunk = new StringBuilder();
                                foreach (char c in word)
                                {
                                    chunk.Append(c);
                                    if (MeasureTextWidth(chunk.ToString(), fontSize) > maxWidth && chunk.Length > 1)
                                    {
                                        char last = chunk[^1];
                                        chunk.Length -= 1;
                                        result.Add(chunk.ToString());
                                        chunk.Clear();
                                        chunk.Append(last);
                                    }
                                }
                                if (chunk.Length > 0) current.Append(chunk);
                            }
                        }
                    }

                    if (current.Length > 0)
                    {
                        result.Add(current.ToString());
                    }
                }
                return result;
            }

            private double MeasureTextWidth(string text, double fontSize)
            {
                if (_font == null)
                {
                    return text.Length * fontSize * 0.52;
                }

                var glyphs = ArabicShaperAndBidi.ToVisualGlyphs(text, _font, rtlParagraph: true);
                double widthUnits = 0;
                foreach (var g in glyphs)
                {
                    widthUnits += _font.GetAdvanceWidthUnits(g.GlyphId);
                }
                return widthUnits * fontSize / 1000.0;
            }

            private void DrawSingleLine(string logicalText, double fontSize, double xStart, double xEnd, double baselineY, bool rtlParagraph, double r, double g, double b)
            {
                if (string.IsNullOrWhiteSpace(logicalText)) return;

                bool hasArabic = logicalText.Any(ArabicShaperAndBidi.IsArabicLetterOrSign);
                bool effectiveRtl = rtlParagraph && (hasArabic || !logicalText.Any(c => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')));

                if (_font != null)
                {
                    var visualGlyphs = ArabicShaperAndBidi.ToVisualGlyphs(logicalText, _font, effectiveRtl);
                    double widthPts = visualGlyphs.Sum(v => _font.GetAdvanceWidthUnits(v.GlyphId)) * fontSize / 1000.0;
                    double drawX = effectiveRtl ? Math.Max(xStart, xEnd - widthPts) : xStart;

                    var hex = new StringBuilder(visualGlyphs.Count * 4);
                    foreach (var vg in visualGlyphs)
                    {
                        _usedGlyphToUnicode.TryAdd(vg.GlyphId, vg.CanonicalUnicode);
                        hex.Append(vg.GlyphId.ToString("X4", CultureInfo.InvariantCulture));
                    }

                    CurrentStream.AppendLine(CultureInfo.InvariantCulture,
                        $"BT {r:F2} {g:F2} {b:F2} rg /F1 {fontSize:F2} Tf {drawX:F2} {baselineY:F2} Td <{hex}> Tj ET");
                }
                else
                {
                    // ASCII Type1 fallback only if system TrueType fonts are absent
                    string safe = ToAsciiFallback(logicalText);
                    foreach (char c in safe) _usedChars.Add(c);
                    CurrentStream.AppendLine(CultureInfo.InvariantCulture,
                        $"BT {r:F2} {g:F2} {b:F2} rg /F1 {fontSize:F2} Tf {xStart:F2} {baselineY:F2} Td ({EscapePdfLiteral(safe)}) Tj ET");
                }
            }

            private static string ToAsciiFallback(string s)
            {
                var sb = new StringBuilder(s.Length);
                foreach (char c in s)
                {
                    sb.Append(c >= 32 && c <= 126 ? c : (c == '•' ? '*' : '?'));
                }
                return sb.ToString();
            }

            private static string EscapePdfLiteral(string s)
                => s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

            public byte[] BuildPdfBytes(string reportNumber)
            {
                var objects = new List<byte[]>();
                int AddObj(byte[] raw) { objects.Add(raw); return objects.Count; }

                // Reserve 1: Catalog, 2: Pages
                int catalogId = AddObj(Array.Empty<byte>());
                int pagesId = AddObj(Array.Empty<byte>());

                int fontObjId;
                if (_font != null)
                {
                    // FontFile2 (compressed TTF)
                    byte[] compressedFont = ZLibCompress(_font.RawBytes);
                    int fontFileId = AddObj(BuildStreamObj(
                        $"<< /Length {compressedFont.Length} /Length1 {_font.RawBytes.Length} /Filter /FlateDecode >>",
                        compressedFont));

                    // FontDescriptor
                    int fontDescId = AddObj(Encoding.ASCII.GetBytes(
                        $"<< /Type /FontDescriptor /FontName /{_font.PdfFontName} /Flags 32 /FontBBox [{_font.XMin} {_font.YMin} {_font.XMax} {_font.YMax}] " +
                        $"/ItalicAngle 0 /Ascent {_font.Ascent} /Descent {_font.Descent} /CapHeight {_font.Ascent} /StemV 80 /FontFile2 {fontFileId} 0 R >>"));

                    // /W width array for all used glyphs
                    var wBuilder = new StringBuilder("[ ");
                    foreach (ushort gid in _usedGlyphToUnicode.Keys)
                    {
                        int w = _font.GetAdvanceWidthUnits(gid);
                        wBuilder.Append(CultureInfo.InvariantCulture, $"{gid} [{w}] ");
                    }
                    wBuilder.Append(']');

                    int cidFontId = AddObj(Encoding.ASCII.GetBytes(
                        $"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{_font.PdfFontName} " +
                        $"/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> " +
                        $"/FontDescriptor {fontDescId} 0 R /DW 500 /W {wBuilder} /CIDToGIDMap /Identity >>"));

                    // /ToUnicode CMap
                    byte[] toUnicodeBytes = Encoding.ASCII.GetBytes(BuildToUnicodeCMap(_usedGlyphToUnicode));
                    int toUnicodeId = AddObj(BuildStreamObj(
                        $"<< /Length {toUnicodeBytes.Length} >>",
                        toUnicodeBytes));

                    fontObjId = AddObj(Encoding.ASCII.GetBytes(
                        $"<< /Type /Font /Subtype /Type0 /BaseFont /{_font.PdfFontName} /Encoding /Identity-H " +
                        $"/DescendantFonts [{cidFontId} 0 R] /ToUnicode {toUnicodeId} 0 R >>"));
                }
                else
                {
                    fontObjId = AddObj(Encoding.ASCII.GetBytes(
                        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));
                }

                var pageObjIds = new List<int>();
                for (int i = 0; i < _pages.Count; i++)
                {
                    // Add subtle page footer with page number
                    var sb = _pages[i];
                    string footerText = $"Zarqa University ISO Audit System | {reportNumber} | Page {i + 1}/{_pages.Count}";
                    DrawFooterOnStream(sb, footerText);

                    byte[] rawContent = Encoding.ASCII.GetBytes(sb.ToString());
                    byte[] compressedContent = ZLibCompress(rawContent);
                    int contentId = AddObj(BuildStreamObj(
                        $"<< /Length {compressedContent.Length} /Filter /FlateDecode >>",
                        compressedContent));

                    int pageId = AddObj(Encoding.ASCII.GetBytes(
                        $"<< /Type /Page /Parent {pagesId} 0 R /MediaBox [0 0 {PageWidth:F2} {PageHeight:F2}] " +
                        $"/Resources << /Font << /F1 {fontObjId} 0 R >> >> /Contents {contentId} 0 R >>"));
                    pageObjIds.Add(pageId);
                }

                string kids = string.Join(" ", pageObjIds.Select(id => $"{id} 0 R"));
                objects[catalogId - 1] = Encoding.ASCII.GetBytes($"<< /Type /Catalog /Pages {pagesId} 0 R >>");
                objects[pagesId - 1] = Encoding.ASCII.GetBytes($"<< /Type /Pages /Kids [{kids}] /Count {pageObjIds.Count} >>");

                return SerializePdfObjects(objects);
            }

            private void DrawFooterOnStream(StringBuilder sb, string footerText)
            {
                if (_font != null)
                {
                    var visualGlyphs = ArabicShaperAndBidi.ToVisualGlyphs(footerText, _font, rtlParagraph: false);
                    var hex = new StringBuilder(visualGlyphs.Count * 4);
                    foreach (var vg in visualGlyphs)
                    {
                        _usedGlyphToUnicode.TryAdd(vg.GlyphId, vg.CanonicalUnicode);
                        hex.Append(vg.GlyphId.ToString("X4", CultureInfo.InvariantCulture));
                    }
                    sb.AppendLine(CultureInfo.InvariantCulture,
                        $"BT 0.45 0.48 0.55 rg /F1 8.00 Tf {MarginLeft:F2} 22.00 Td <{hex}> Tj ET");
                }
                else
                {
                    sb.AppendLine(CultureInfo.InvariantCulture,
                        $"BT 0.45 0.48 0.55 rg /F1 8.00 Tf {MarginLeft:F2} 22.00 Td ({EscapePdfLiteral(ToAsciiFallback(footerText))}) Tj ET");
                }
            }

            private static byte[] BuildStreamObj(string dictAscii, byte[] streamBytes)
            {
                using var ms = new MemoryStream();
                ms.Write(Encoding.ASCII.GetBytes(dictAscii + "\nstream\n"));
                ms.Write(streamBytes);
                ms.Write(Encoding.ASCII.GetBytes("\nendstream"));
                return ms.ToArray();
            }

            private static byte[] ZLibCompress(byte[] data)
            {
                using var ms = new MemoryStream();
                using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                {
                    z.Write(data, 0, data.Length);
                }
                return ms.ToArray();
            }

            private static string BuildToUnicodeCMap(SortedDictionary<ushort, string> map)
            {
                var sb = new StringBuilder();
                sb.AppendLine("/CIDInit /ProcSet findresource begin");
                sb.AppendLine("12 dict begin");
                sb.AppendLine("begincmap");
                sb.AppendLine("/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def");
                sb.AppendLine("/CMapName /Adobe-Identity-UCS def");
                sb.AppendLine("/CMapType 2 def");
                sb.AppendLine("1 begincodespacerange");
                sb.AppendLine("<0000> <FFFF>");
                sb.AppendLine("endcodespacerange");

                var entries = map.ToList();
                for (int i = 0; i < entries.Count; i += 100)
                {
                    int count = Math.Min(100, entries.Count - i);
                    sb.AppendLine(CultureInfo.InvariantCulture, $"{count} beginbfchar");
                    for (int j = 0; j < count; j++)
                    {
                        var (gid, unicodeStr) = entries[i + j];
                        var utf16Hex = string.Concat(unicodeStr.Select(ch => ((ushort)ch).ToString("X4", CultureInfo.InvariantCulture)));
                        sb.AppendLine(CultureInfo.InvariantCulture, $"<{gid:X4}> <{utf16Hex}>");
                    }
                    sb.AppendLine("endbfchar");
                }

                sb.AppendLine("endcmap");
                sb.AppendLine("CMapName currentdict /CMap defineresource pop");
                sb.AppendLine("end");
                sb.AppendLine("end");
                return sb.ToString();
            }

            private static byte[] SerializePdfObjects(List<byte[]> objects)
            {
                using var ms = new MemoryStream();
                // Standard PDF 1.4 binary header comment
                ms.Write(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34, 0x0A, 0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A });

                var offsets = new long[objects.Count + 1];
                for (int i = 0; i < objects.Count; i++)
                {
                    offsets[i + 1] = ms.Position;
                    ms.Write(Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
                    ms.Write(objects[i]);
                    ms.Write(Encoding.ASCII.GetBytes("\nendobj\n"));
                }

                long xrefStart = ms.Position;
                ms.Write(Encoding.ASCII.GetBytes($"xref\n0 {objects.Count + 1}\n"));
                ms.Write(Encoding.ASCII.GetBytes("0000000000 65535 f \n"));
                for (int i = 1; i <= objects.Count; i++)
                {
                    ms.Write(Encoding.ASCII.GetBytes(string.Format(CultureInfo.InvariantCulture, "{0:D10} 00000 n \n", offsets[i])));
                }

                ms.Write(Encoding.ASCII.GetBytes(
                    $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefStart}\n%%EOF\n"));
                return ms.ToArray();
            }
        }

        // =====================================================================
        // TrueType SFNT Parser (cmap Format 4 + hmtx + head + hhea + maxp)
        // =====================================================================
        private sealed class TrueTypeFontData
        {
            public string PdfFontName { get; init; } = "ZUTahomaUnicode";
            public byte[] RawBytes { get; init; } = Array.Empty<byte>();
            public ushort UnitsPerEm { get; init; } = 1000;
            public short Ascent { get; init; } = 800;
            public short Descent { get; init; } = -200;
            public short XMin { get; init; }
            public short YMin { get; init; }
            public short XMax { get; init; } = 1000;
            public short YMax { get; init; } = 1000;
            public int[] AdvanceWidths { get; init; } = Array.Empty<int>();
            public Dictionary<char, ushort> Cmap { get; init; } = new();

            public ushort GetGlyphId(char ch)
            {
                if (Cmap.TryGetValue(ch, out ushort gid)) return gid;
                if (Cmap.TryGetValue(' ', out ushort spaceGid)) return spaceGid;
                return 0;
            }

            public int GetAdvanceWidthUnits(ushort gid)
            {
                if (AdvanceWidths.Length == 0) return 500;
                int raw = gid < AdvanceWidths.Length ? AdvanceWidths[gid] : AdvanceWidths[^1];
                return raw * 1000 / Math.Max(1, (int)UnitsPerEm);
            }
        }

        private static class TrueTypeFontLoader
        {
            private static readonly object Sync = new();
            private static TrueTypeFontData? _cached;
            private static bool _attempted;

            public static TrueTypeFontData? TryLoadSystemUnicodeFont()
            {
                lock (Sync)
                {
                    if (_attempted) return _cached;
                    _attempted = true;

                    var candidates = new[]
                    {
                        ("ZUTahomaUnicode", @"C:\Windows\Fonts\tahoma.ttf"),
                        ("ZUArialUnicode", @"C:\Windows\Fonts\arial.ttf"),
                        ("ZUSegoeUnicode", @"C:\Windows\Fonts\segoeui.ttf"),
                        ("ZUDejaVuSans", "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf")
                    };

                    foreach (var (name, path) in candidates)
                    {
                        if (!File.Exists(path)) continue;
                        try
                        {
                            byte[] bytes = File.ReadAllBytes(path);
                            var parsed = Parse(name, bytes);
                            if (parsed.Cmap.ContainsKey('ا') && parsed.Cmap.ContainsKey('A'))
                            {
                                _cached = parsed;
                                return _cached;
                            }
                        }
                        catch
                        {
                            // Try next candidate
                        }
                    }

                    return null;
                }
            }

            private static TrueTypeFontData Parse(string pdfName, byte[] data)
            {
                ushort numTables = ReadUInt16(data, 4);
                var tables = new Dictionary<string, (int Offset, int Length)>(StringComparer.Ordinal);
                for (int i = 0; i < numTables; i++)
                {
                    int rec = 12 + i * 16;
                    string tag = Encoding.ASCII.GetString(data, rec, 4);
                    int offset = (int)ReadUInt32(data, rec + 8);
                    int length = (int)ReadUInt32(data, rec + 12);
                    tables[tag] = (offset, length);
                }

                int headOff = tables["head"].Offset;
                ushort unitsPerEm = ReadUInt16(data, headOff + 18);
                short xMin = Scale(ReadInt16(data, headOff + 36), unitsPerEm);
                short yMin = Scale(ReadInt16(data, headOff + 38), unitsPerEm);
                short xMax = Scale(ReadInt16(data, headOff + 40), unitsPerEm);
                short yMax = Scale(ReadInt16(data, headOff + 42), unitsPerEm);

                int hheaOff = tables["hhea"].Offset;
                short ascent = Scale(ReadInt16(data, hheaOff + 4), unitsPerEm);
                short descent = Scale(ReadInt16(data, hheaOff + 6), unitsPerEm);
                ushort numberOfHMetrics = ReadUInt16(data, hheaOff + 34);

                int maxpOff = tables["maxp"].Offset;
                ushort numGlyphs = ReadUInt16(data, maxpOff + 4);

                int hmtxOff = tables["hmtx"].Offset;
                var widths = new int[numGlyphs];
                ushort lastWidth = 500;
                for (int g = 0; g < numGlyphs; g++)
                {
                    if (g < numberOfHMetrics)
                    {
                        lastWidth = ReadUInt16(data, hmtxOff + g * 4);
                    }
                    widths[g] = lastWidth;
                }

                var cmap = ParseCmapFormat4(data, tables["cmap"].Offset);

                return new TrueTypeFontData
                {
                    PdfFontName = pdfName,
                    RawBytes = data,
                    UnitsPerEm = unitsPerEm,
                    Ascent = ascent,
                    Descent = descent,
                    XMin = xMin,
                    YMin = yMin,
                    XMax = xMax,
                    YMax = yMax,
                    AdvanceWidths = widths,
                    Cmap = cmap
                };
            }

            private static Dictionary<char, ushort> ParseCmapFormat4(byte[] data, int cmapOff)
            {
                ushort numSubtables = ReadUInt16(data, cmapOff + 2);
                int chosenSubOff = -1;
                for (int i = 0; i < numSubtables; i++)
                {
                    int entry = cmapOff + 4 + i * 8;
                    ushort platformId = ReadUInt16(data, entry);
                    ushort encodingId = ReadUInt16(data, entry + 2);
                    int subOffset = cmapOff + (int)ReadUInt32(data, entry + 4);
                    ushort format = ReadUInt16(data, subOffset);
                    if (format == 4 && ((platformId == 3 && (encodingId == 1 || encodingId == 10)) || platformId == 0))
                    {
                        chosenSubOff = subOffset;
                        if (platformId == 3 && encodingId == 1) break;
                    }
                }

                if (chosenSubOff < 0)
                {
                    throw new InvalidOperationException("No supported cmap format 4 subtable found in TrueType font.");
                }

                ushort segCountX2 = ReadUInt16(data, chosenSubOff + 6);
                int segCount = segCountX2 / 2;
                int endCodeBase = chosenSubOff + 14;
                int startCodeBase = endCodeBase + segCountX2 + 2;
                int idDeltaBase = startCodeBase + segCountX2;
                int idRangeOffsetBase = idDeltaBase + segCountX2;

                var result = new Dictionary<char, ushort>(2048);
                for (int s = 0; s < segCount; s++)
                {
                    ushort endCode = ReadUInt16(data, endCodeBase + s * 2);
                    ushort startCode = ReadUInt16(data, startCodeBase + s * 2);
                    if (startCode == 0xFFFF && endCode == 0xFFFF) break;

                    short idDelta = ReadInt16(data, idDeltaBase + s * 2);
                    int idRangeEntryOff = idRangeOffsetBase + s * 2;
                    ushort idRangeOffset = ReadUInt16(data, idRangeEntryOff);

                    for (int code = startCode; code <= endCode; code++)
                    {
                        ushort glyphId;
                        if (idRangeOffset == 0)
                        {
                            glyphId = (ushort)((code + idDelta) & 0xFFFF);
                        }
                        else
                        {
                            int glyphIdxOff = idRangeEntryOff + idRangeOffset + (code - startCode) * 2;
                            ushort rawGid = ReadUInt16(data, glyphIdxOff);
                            glyphId = rawGid == 0 ? (ushort)0 : (ushort)((rawGid + idDelta) & 0xFFFF);
                        }

                        if (glyphId != 0)
                        {
                            result[(char)code] = glyphId;
                        }
                    }
                }

                return result;
            }

            private static short Scale(short val, ushort unitsPerEm) => (short)(val * 1000 / Math.Max(1, (int)unitsPerEm));
            private static ushort ReadUInt16(byte[] b, int o) => (ushort)((b[o] << 8) | b[o + 1]);
            private static short ReadInt16(byte[] b, int o) => (short)((b[o] << 8) | b[o + 1]);
            private static uint ReadUInt32(byte[] b, int o) => (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);
        }

        // =====================================================================
        // Lightweight Arabic Presentation Forms-B Contextual Shaper & Visual BiDi
        // =====================================================================
        private static class ArabicShaperAndBidi
        {
            private readonly record struct VisualGlyph(ushort GlyphId, string CanonicalUnicode);

            private readonly record struct ArabicForm(ushort Isolated, ushort Final, ushort Initial, ushort Medial, bool ConnectsNext);

            private static readonly Dictionary<char, ArabicForm> Forms = new()
            {
                ['\u0621'] = new(0xFE80, 0xFE80, 0xFE80, 0xFE80, false), // HAMZA
                ['\u0622'] = new(0xFE81, 0xFE82, 0xFE81, 0xFE82, false), // ALEF WITH MADDA
                ['\u0623'] = new(0xFE83, 0xFE84, 0xFE83, 0xFE84, false), // ALEF WITH HAMZA ABOVE
                ['\u0624'] = new(0xFE85, 0xFE86, 0xFE85, 0xFE86, false), // WAW WITH HAMZA
                ['\u0625'] = new(0xFE87, 0xFE88, 0xFE87, 0xFE88, false), // ALEF WITH HAMZA BELOW
                ['\u0626'] = new(0xFE89, 0xFE8A, 0xFE8B, 0xFE8C, true),  // YEH WITH HAMZA
                ['\u0627'] = new(0xFE8D, 0xFE8E, 0xFE8D, 0xFE8E, false), // ALEF
                ['\u0628'] = new(0xFE8F, 0xFE90, 0xFE91, 0xFE92, true),  // BEH
                ['\u0629'] = new(0xFE93, 0xFE94, 0xFE93, 0xFE94, false), // TEH MARBUTA
                ['\u062A'] = new(0xFE95, 0xFE96, 0xFE97, 0xFE98, true),  // TEH
                ['\u062B'] = new(0xFE99, 0xFE9A, 0xFE9B, 0xFE9C, true),  // THEH
                ['\u062C'] = new(0xFE9D, 0xFE9E, 0xFE9F, 0xFEA0, true),  // JEEM
                ['\u062D'] = new(0xFEA1, 0xFEA2, 0xFEA3, 0xFEA4, true),  // HAH
                ['\u062E'] = new(0xFEA5, 0xFEA6, 0xFEA7, 0xFEA8, true),  // KHAH
                ['\u062F'] = new(0xFEA9, 0xFEAA, 0xFEA9, 0xFEAA, false), // DAL
                ['\u0630'] = new(0xFEAB, 0xFEAC, 0xFEAB, 0xFEAC, false), // THAL
                ['\u0631'] = new(0xFEAD, 0xFEAE, 0xFEAD, 0xFEAE, false), // REH
                ['\u0632'] = new(0xFEAF, 0xFEB0, 0xFEAF, 0xFEB0, false), // ZAIN
                ['\u0633'] = new(0xFEB1, 0xFEB2, 0xFEB3, 0xFEB4, true),  // SEEN
                ['\u0634'] = new(0xFEB5, 0xFEB6, 0xFEB7, 0xFEB8, true),  // SHEEN
                ['\u0635'] = new(0xFEB9, 0xFEBA, 0xFEBB, 0xFEBC, true),  // SAD
                ['\u0636'] = new(0xFEBD, 0xFEBE, 0xFEBF, 0xFEC0, true),  // DAD
                ['\u0637'] = new(0xFEC1, 0xFEC2, 0xFEC3, 0xFEC4, true),  // TAH
                ['\u0638'] = new(0xFEC5, 0xFEC6, 0xFEC7, 0xFEC8, true),  // ZAH
                ['\u0639'] = new(0xFEC9, 0xFECA, 0xFECB, 0xFECC, true),  // AIN
                ['\u063A'] = new(0xFECD, 0xFECE, 0xFECF, 0xFED0, true),  // GHAIN
                ['\u0640'] = new(0x0640, 0x0640, 0x0640, 0x0640, true),  // TATWEEL
                ['\u0641'] = new(0xFED1, 0xFED2, 0xFED3, 0xFED4, true),  // FEH
                ['\u0642'] = new(0xFED5, 0xFED6, 0xFED7, 0xFED8, true),  // QAF
                ['\u0643'] = new(0xFED9, 0xFEDA, 0xFEDB, 0xFEDC, true),  // KAF
                ['\u0644'] = new(0xFEDD, 0xFEDE, 0xFEDF, 0xFEE0, true),  // LAM
                ['\u0645'] = new(0xFEE1, 0xFEE2, 0xFEE3, 0xFEE4, true),  // MEEM
                ['\u0646'] = new(0xFEE5, 0xFEE6, 0xFEE7, 0xFEE8, true),  // NOON
                ['\u0647'] = new(0xFEE9, 0xFEEA, 0xFEEB, 0xFEEC, true),  // HEH
                ['\u0648'] = new(0xFEED, 0xFEEE, 0xFEED, 0xFEEE, false), // WAW
                ['\u0649'] = new(0xFEEF, 0xFEF0, 0xFEEF, 0xFEF0, false), // ALEF MAKSURA
                ['\u064A'] = new(0xFEF1, 0xFEF2, 0xFEF3, 0xFEF4, true)   // YEH
            };

            public static bool IsArabicLetterOrSign(char ch)
                => (ch >= '\u0600' && ch <= '\u06FF') || (ch >= '\uFE70' && ch <= '\uFEFF');

            private enum DirClass { Rtl, Ltr, Neutral }

            public static List<(ushort GlyphId, string CanonicalUnicode)> ToVisualGlyphs(
                string logicalLine, TrueTypeFontData font, bool rtlParagraph)
            {
                // Strip non-spacing Arabic diacritics for clean Presentation Forms-B shaping
                var cleaned = new StringBuilder(logicalLine.Length);
                foreach (char ch in logicalLine)
                {
                    if ((ch >= '\u064B' && ch <= '\u065F') || ch == '\u0670') continue;
                    cleaned.Append(ch);
                }

                // Step 1: Shape Arabic characters into Presentation Forms-B (including Lam-Alef ligatures),
                // tagging each output glyph with Strong Rtl / Strong Ltr / Neutral directional class.
                var tokens = new List<(ushort GlyphId, string CanonicalUnicode, char RawChar, DirClass Dir)>(cleaned.Length);
                string s = cleaned.ToString();

                for (int i = 0; i < s.Length; i++)
                {
                    char curr = s[i];
                    if (curr == '\u0644' && i + 1 < s.Length && IsLamAlefPair(s[i + 1], out ushort ligIso, out ushort ligFin))
                    {
                        bool prevConnects = i > 0 && Forms.TryGetValue(s[i - 1], out var pf) && pf.ConnectsNext;
                        ushort ligCode = prevConnects ? ligFin : ligIso;
                        tokens.Add((font.GetGlyphId((char)ligCode), ((char)ligCode).ToString(), curr, DirClass.Rtl));
                        i++; // consumed Alef
                        continue;
                    }

                    if (Forms.TryGetValue(curr, out var currForm))
                    {
                        bool prevConnects = i > 0 && Forms.TryGetValue(s[i - 1], out var pf) && pf.ConnectsNext;
                        bool nextIsArabic = i + 1 < s.Length && Forms.ContainsKey(s[i + 1]);
                        ushort shapedCode = (prevConnects, currForm.ConnectsNext && nextIsArabic) switch
                        {
                            (false, false) => currForm.Isolated,
                            (true, false) => currForm.Final,
                            (false, true) => currForm.Initial,
                            (true, true) => currForm.Medial
                        };
                        tokens.Add((font.GetGlyphId((char)shapedCode), curr.ToString(), curr, DirClass.Rtl));
                        continue;
                    }

                    if (curr >= '\u0660' && curr <= '\u0669')
                    {
                        tokens.Add((font.GetGlyphId(curr), curr.ToString(), curr, DirClass.Ltr));
                        continue;
                    }

                    if (IsArabicLetterOrSign(curr))
                    {
                        tokens.Add((font.GetGlyphId(curr), curr.ToString(), curr, DirClass.Rtl));
                        continue;
                    }

                    if (char.IsLetterOrDigit(curr))
                    {
                        tokens.Add((font.GetGlyphId(curr), curr.ToString(), curr, DirClass.Ltr));
                        continue;
                    }

                    // Punctuation, spaces, hyphens, parens, bullets, symbols -> Neutral initially
                    tokens.Add((font.GetGlyphId(curr), curr.ToString(), curr, DirClass.Neutral));
                }

                // Step 2: Resolve paired delimiters () [] {} and remaining Neutral spans
                var pairedResolved = new bool?[tokens.Count];
                var bracketStack = new Stack<(int Index, char CloseChar)>();
                for (int k = 0; k < tokens.Count; k++)
                {
                    char raw = tokens[k].RawChar;
                    if (raw == '(' || raw == '[' || raw == '{')
                    {
                        char close = raw == '(' ? ')' : (raw == '[' ? ']' : '}');
                        bracketStack.Push((k, close));
                    }
                    else if ((raw == ')' || raw == ']' || raw == '}') && bracketStack.Count > 0 && bracketStack.Peek().CloseChar == raw)
                    {
                        var (openIdx, _) = bracketStack.Pop();
                        bool hasRtlInterior = false;
                        for (int inner = openIdx + 1; inner < k; inner++)
                        {
                            if (tokens[inner].Dir == DirClass.Rtl)
                            {
                                hasRtlInterior = true;
                                break;
                            }
                        }

                        // Paired brackets enclosing purely non-RTL characters (e.g. "(Passed)", "[7.1 | HC-REQ-01]") stay LTR
                        pairedResolved[openIdx] = hasRtlInterior;
                        pairedResolved[k] = hasRtlInterior;
                    }
                }

                var resolved = new bool[tokens.Count]; // true = RTL, false = LTR
                int idx = 0;
                while (idx < tokens.Count)
                {
                    if (pairedResolved[idx].HasValue)
                    {
                        bool bracketRtl = pairedResolved[idx]!.Value;
                        resolved[idx] = bracketRtl;
                        if (bracketRtl && TryMirrorBracket(tokens[idx].RawChar, out char mirroredBracket))
                        {
                            var orig = tokens[idx];
                            tokens[idx] = (font.GetGlyphId(mirroredBracket), orig.CanonicalUnicode, orig.RawChar, orig.Dir);
                        }
                        idx++;
                        continue;
                    }

                    if (tokens[idx].Dir != DirClass.Neutral)
                    {
                        resolved[idx] = tokens[idx].Dir == DirClass.Rtl;
                        idx++;
                        continue;
                    }

                    int spanStart = idx;
                    while (idx < tokens.Count && tokens[idx].Dir == DirClass.Neutral && !pairedResolved[idx].HasValue) idx++;
                    int spanEnd = idx; // exclusive

                    DirClass? left = spanStart > 0 ? (pairedResolved[spanStart - 1] is bool pl ? (pl ? DirClass.Rtl : DirClass.Ltr) : tokens[spanStart - 1].Dir) : null;
                    DirClass? right = spanEnd < tokens.Count ? (pairedResolved[spanEnd] is bool pr ? (pr ? DirClass.Rtl : DirClass.Ltr) : tokens[spanEnd].Dir) : null;

                    bool spanIsRtl;
                    if (left == DirClass.Ltr && right == DirClass.Ltr)
                    {
                        spanIsRtl = false;
                    }
                    else if (left == DirClass.Rtl && right == DirClass.Rtl)
                    {
                        spanIsRtl = true;
                    }
                    else
                    {
                        spanIsRtl = rtlParagraph;
                    }

                    for (int k = spanStart; k < spanEnd; k++)
                    {
                        resolved[k] = spanIsRtl;
                        if (spanIsRtl && TryMirrorBracket(tokens[k].RawChar, out char mirrored))
                        {
                            var orig = tokens[k];
                            tokens[k] = (font.GetGlyphId(mirrored), orig.CanonicalUnicode, orig.RawChar, orig.Dir);
                        }
                    }
                }

                // Step 3: Group consecutive tokens into directional runs
                var runs = new List<(bool IsRtl, List<(ushort GlyphId, string CanonicalUnicode)> Glyphs)>();
                for (int k = 0; k < tokens.Count; k++)
                {
                    bool isRtl = resolved[k];
                    if (runs.Count == 0 || runs[^1].IsRtl != isRtl)
                    {
                        runs.Add((isRtl, new List<(ushort, string)> { (tokens[k].GlyphId, tokens[k].CanonicalUnicode) }));
                    }
                    else
                    {
                        runs[^1].Glyphs.Add((tokens[k].GlyphId, tokens[k].CanonicalUnicode));
                    }
                }

                // Step 4: Order runs visually left-to-right
                if (rtlParagraph)
                {
                    runs.Reverse();
                }

                var visual = new List<(ushort GlyphId, string CanonicalUnicode)>(tokens.Count);
                foreach (var run in runs)
                {
                    if (run.IsRtl)
                    {
                        for (int k = run.Glyphs.Count - 1; k >= 0; k--)
                        {
                            visual.Add(run.Glyphs[k]);
                        }
                    }
                    else
                    {
                        visual.AddRange(run.Glyphs);
                    }
                }

                return visual;
            }

            private static bool TryMirrorBracket(char ch, out char mirrored)
            {
                mirrored = ch switch
                {
                    '(' => ')',
                    ')' => '(',
                    '[' => ']',
                    ']' => '[',
                    '{' => '}',
                    '}' => '{',
                    _ => '\0'
                };
                return mirrored != '\0';
            }

            private static bool IsLamAlefPair(char next, out ushort iso, out ushort fin)
            {
                switch (next)
                {
                    case '\u0622': iso = 0xFEF5; fin = 0xFEF6; return true; // LAM + ALEF MADDA
                    case '\u0623': iso = 0xFEF7; fin = 0xFEF8; return true; // LAM + ALEF HAMZA ABOVE
                    case '\u0625': iso = 0xFEF9; fin = 0xFEFA; return true; // LAM + ALEF HAMZA BELOW
                    case '\u0627': iso = 0xFEFB; fin = 0xFEFC; return true; // LAM + ALEF
                    default: iso = 0; fin = 0; return false;
                }
            }
        }
    }
}
