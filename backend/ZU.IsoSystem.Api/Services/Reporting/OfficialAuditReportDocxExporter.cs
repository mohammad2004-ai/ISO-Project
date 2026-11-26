using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Services.Reporting
{
    /// <summary>
    /// Pure .NET ECMA-376 OpenXML (.docx) exporter for the Official 10-Section Zarqa University ISO Audit Report.
    /// Supports Arabic RTL (w:bidi / w:rtl / w:bidiVisual), English LTR, and Bilingual output without external binaries.
    /// </summary>
    public static class OfficialAuditReportDocxExporter
    {
        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

        public static byte[] Export(OfficialAuditReportDto report, ReportExportLanguage language)
        {
            using var ms = new MemoryStream();
            using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                AddXmlEntry(archive, "[Content_Types].xml", BuildContentTypesXml());
                AddXmlEntry(archive, "_rels/.rels", BuildRootRelsXml());
                AddXmlEntry(archive, "word/_rels/document.xml.rels", BuildDocumentRelsXml());
                AddXmlEntry(archive, "word/styles.xml", BuildStylesXml());
                AddXmlEntry(archive, "word/document.xml", BuildDocumentXml(report, language));
            }

            return ms.ToArray();
        }

        private static void AddXmlEntry(ZipArchive archive, string path, XDocument doc)
        {
            var entry = archive.CreateEntry(path, CompressionLevel.Optimal);
            using var stream = entry.Open();
            using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            doc.Save(writer, SaveOptions.DisableFormatting);
        }

        private static XDocument BuildContentTypesXml()
        {
            XNamespace ct = "http://schemas.openxmlformats.org/package/2006/content-types";
            return new XDocument(
                new XDeclaration("1.0", "UTF-8", "yes"),
                new XElement(ct + "Types",
                    new XElement(ct + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                    new XElement(ct + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                    new XElement(ct + "Override", new XAttribute("PartName", "/word/document.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml")),
                    new XElement(ct + "Override", new XAttribute("PartName", "/word/styles.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"))
                ));
        }

        private static XDocument BuildRootRelsXml()
        {
            XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";
            return new XDocument(
                new XDeclaration("1.0", "UTF-8", "yes"),
                new XElement(rel + "Relationships",
                    new XElement(rel + "Relationship",
                        new XAttribute("Id", "rId1"),
                        new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                        new XAttribute("Target", "word/document.xml"))));
        }

        private static XDocument BuildDocumentRelsXml()
        {
            XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";
            return new XDocument(
                new XDeclaration("1.0", "UTF-8", "yes"),
                new XElement(rel + "Relationships",
                    new XElement(rel + "Relationship",
                        new XAttribute("Id", "rId1"),
                        new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"),
                        new XAttribute("Target", "styles.xml"))));
        }

        private static XDocument BuildStylesXml()
        {
            return new XDocument(
                new XDeclaration("1.0", "UTF-8", "yes"),
                new XElement(W + "styles",
                    new XAttribute(XNamespace.Xmlns + "w", W),
                    new XElement(W + "docDefaults",
                        new XElement(W + "rPrDefault",
                            new XElement(W + "rPr",
                                new XElement(W + "rFonts",
                                    new XAttribute(W + "ascii", "Calibri"),
                                    new XAttribute(W + "hAnsi", "Calibri"),
                                    new XAttribute(W + "cs", "Arial")),
                                new XElement(W + "sz", new XAttribute(W + "val", "22")),
                                new XElement(W + "szCs", new XAttribute(W + "val", "22")))))));
        }

        private static XDocument BuildDocumentXml(OfficialAuditReportDto report, ReportExportLanguage lang)
        {
            var isRtlPrimary = lang != ReportExportLanguage.En;
            var body = new XElement(W + "body");

            // Header Title Banner
            if (lang != ReportExportLanguage.En)
            {
                body.Add(CreateHeading("جامعة الزرقاء — عمادة التطوير الأكاديمي وضمان الجودة", isRtl: true, fontSizeHalfPts: 32, colorHex: "1B365D"));
                body.Add(CreateHeading("نموذج تقرير التدقيق الداخلي الرسمي وفق معيار ISO 21001", isRtl: true, fontSizeHalfPts: 26, colorHex: "2C5282"));
            }
            if (lang != ReportExportLanguage.Ar)
            {
                body.Add(CreateHeading("Zarqa University — Deanship of Academic Development & Quality Assurance", isRtl: false, fontSizeHalfPts: 30, colorHex: "1B365D"));
                body.Add(CreateHeading("Official Internal Audit Report (ISO 21001)", isRtl: false, fontSizeHalfPts: 24, colorHex: "2C5282"));
            }

            body.Add(CreateParagraph(
                lang == ReportExportLanguage.En
                    ? $"Report Number: {report.ReportNumber} | Status: {report.ReportStatus} | Generated UTC: {report.GeneratedAtUtc:yyyy-MM-dd HH:mm:ss}"
                    : $"رقم التقرير: {report.ReportNumber} | حالة التقرير: {report.ReportStatus} | تاريخ التوليد (UTC): {report.GeneratedAtUtc:yyyy-MM-dd HH:mm:ss}",
                isRtlPrimary, bold: true));

            // 1. Section 1: General Info
            AddSectionHeader(body, 1, "أولاً: البيانات العامة", "Section 1: General Information", lang);
            var s1 = report.Section1GeneralInfo;
            var s1Rows = new List<string[]>
            {
                new[] { BilingualLabel("الجهة المدقق عليها", "Audited Entity", lang), SelectLang(s1.AuditedEntityAr, s1.AuditedEntityEn, lang) },
                new[] { BilingualLabel("نوع التدقيق", "Audit Type", lang), SelectLang(s1.AuditTypeAr, s1.AuditTypeEn, lang) },
                new[] { BilingualLabel("تاريخ التدقيق", "Audit Window", lang), $"{s1.AuditStartDate:yyyy-MM-dd} -> {s1.AuditEndDate:yyyy-MM-dd}" },
                new[] { BilingualLabel("اسم المدقق", "Auditor Name", lang), SelectLang(s1.AuditorNameAr, s1.AuditorNameEn, lang) },
                new[] { BilingualLabel("المعيار المرجعي", "Reference Standard", lang), SelectLang(s1.ReferenceStandardAr, s1.ReferenceStandardEn, lang) },
                new[] { BilingualLabel("رقم التقرير", "Report Number", lang), s1.ReportNumber },
                new[] { BilingualLabel("حالة التفويض والمصدر المؤسسي", "Authorization & Provenance", lang), $"{s1.AuthorizationGateStatus} / {s1.AuthorizationProvenanceStatus ?? "Unverified"} | Ref: {s1.AuthorizationProgrammeRef ?? "-"} | Cycle: {s1.AuthorizationCycleLabel ?? "-"}" },
                new[] { BilingualLabel("مرجع الوثيقة المُقرّ من مدير الجودة", "QM-Attested Document Reference", lang), $"{s1.AuthorizationSourceDocumentId ?? "-"} | {s1.AuthorizationIssuingAuthority ?? "-"}" },
                new[] { BilingualLabel("عنوان وثيقة التفويض", "Authorization Document Title", lang), string.IsNullOrWhiteSpace(s1.AuthorizationDocumentTitle) ? "-" : s1.AuthorizationDocumentTitle }
            };
            body.Add(CreateTable(new[] { BilingualLabel("البيان", "Field", lang), BilingualLabel("التفاصيل", "Details", lang) }, s1Rows, isRtlPrimary));

            // 2. Section 2: Audit Scope
            AddSectionHeader(body, 2, "ثانياً: نطاق التدقيق", "Section 2: Audit Scope", lang);
            var s2 = report.Section2AuditScope;
            body.Add(CreateParagraph(SelectLang(s2.ScopeNarrativeAr, s2.ScopeNarrativeEn, lang), isRtlPrimary));
            if (!string.IsNullOrWhiteSpace(s2.ScopeSnapshotSha256))
            {
                body.Add(CreateParagraph(
                    lang == ReportExportLanguage.En
                        ? $"Ratified Scope Snapshot SHA-256: {s2.ScopeSnapshotSha256}"
                        : $"بصمة لقطة النطاق المعتمدة (SHA-256): {s2.ScopeSnapshotSha256}",
                    isRtlPrimary));
            }
            if (s2.Requirements.Count > 0)
            {
                var scopeRows = s2.Requirements.Select(r => new[]
                {
                    r.ClauseNumber,
                    r.RequirementCode,
                    r.ApplicabilityStatus,
                    SelectLang(r.EvidenceStateAr, r.EvidenceStateEn, lang),
                    r.NonApplicabilityJustification ?? "-"
                }).ToList();
                body.Add(CreateTable(
                    new[]
                    {
                        BilingualLabel("البند", "Clause", lang),
                        BilingualLabel("الرمز", "Code", lang),
                        BilingualLabel("الانطباق", "Applicability", lang),
                        BilingualLabel("حالة الدليل", "Evidence Status", lang),
                        BilingualLabel("المبرر", "Justification", lang)
                    }, scopeRows, isRtlPrimary));
            }
            if (s2.LinkedPolicies.Count > 0)
            {
                var polRows = s2.LinkedPolicies.Select(p => new[]
                {
                    p.PolicyCode,
                    p.Version,
                    SelectLang(p.TitleAr, p.TitleEn, lang),
                    p.IsoClauseReference ?? "-",
                    p.Sha256Hash ?? p.DocumentReference ?? "-"
                }).ToList();
                body.Add(CreateTable(
                    new[]
                    {
                        BilingualLabel("رمز السياسة", "Policy Code", lang),
                        BilingualLabel("الإصدار", "Version", lang),
                        BilingualLabel("العنوان", "Title", lang),
                        BilingualLabel("البند المرجعي", "ISO Clause", lang),
                        BilingualLabel("المرجع / SHA-256", "Reference / SHA-256", lang)
                    }, polRows, isRtlPrimary));
            }

            // 3. Section 3: Audit Methodology
            AddSectionHeader(body, 3, "ثالثاً: منهجية التدقيق", "Section 3: Audit Methodology", lang);
            var s3 = report.Section3Methodology;
            body.Add(CreateParagraph(SelectLang(s3.StandardMethodologyAr, s3.StandardMethodologyEn, lang), isRtlPrimary, bold: true));
            body.Add(CreateParagraph(SelectLang(s3.ExecutionTraceSummaryAr, s3.ExecutionTraceSummaryEn, lang), isRtlPrimary));
            if (s3.WorkflowHistory.Count > 0)
            {
                var histRows = s3.WorkflowHistory.Select(h => new[]
                {
                    h.FromStatus,
                    h.ToStatus,
                    h.TriggeredByNameAr,
                    h.TransitionedAtUtc.ToString("yyyy-MM-dd HH:mm"),
                    h.Reason
                }).ToList();
                body.Add(CreateTable(
                    new[]
                    {
                        BilingualLabel("من", "From", lang),
                        BilingualLabel("إلى", "To", lang),
                        BilingualLabel("المنفذ", "Actor", lang),
                        BilingualLabel("الوقت (UTC)", "Timestamp", lang),
                        BilingualLabel("السبب", "Reason", lang)
                    }, histRows, isRtlPrimary));
            }

            // 4. Section 4: Strengths
            AddSectionHeader(body, 4, "رابعاً: نقاط القوة", "Section 4: Strengths", lang);
            if (report.Section4Strengths.Count == 0)
            {
                body.Add(CreateParagraph(SelectLang("لا توجد نقاط قوة مدعومة بأدلة كافية ومعتمدة حتى تاريخ هذا التقرير.", "No documented strengths backed by verified sufficient evidence yet.", lang), isRtlPrimary));
            }
            else
            {
                var strRows = report.Section4Strengths.Select(x => new[]
                {
                    x.Index.ToString(),
                    $"{x.ClauseNumber} / {x.RequirementCode}",
                    SelectLang(x.DescriptionAr, x.DescriptionEn, lang),
                    x.EvidenceCitation
                }).ToList();
                body.Add(CreateTable(
                    new[] { "#", BilingualLabel("البند", "Clause", lang), BilingualLabel("الوصف", "Description", lang), BilingualLabel("الدليل المرجعي", "Evidence", lang) },
                    strRows, isRtlPrimary));
            }

            // 5. Section 5: Non-Conformities
            AddSectionHeader(body, 5, "خامساً: حالات عدم المطابقة", "Section 5: Non-Conformities", lang);
            if (report.Section5NonConformities.Count == 0)
            {
                body.Add(CreateParagraph(
                    SelectLang(
                        report.Section8OverallAssessment.HasIncompleteData
                            ? "لم تُسجل حالات عدم مطابقة في قاعدة البيانات حتى الآن (ملاحظة: عملية التدقيق أو التصنيف لم تكتمل بعد)."
                            : "لم تُسجل أي حالات عدم مطابقة في السجل الرسمي لهذا التدقيق.",
                        report.Section8OverallAssessment.HasIncompleteData
                            ? "No non-conformities recorded yet (Note: audit assessment or scope classification is incomplete)."
                            : "No non-conformities were recorded in the authoritative audit register.",
                        lang),
                    isRtlPrimary));
            }
            else
            {
                var ncRows = report.Section5NonConformities.Select(x => new[]
                {
                    x.Index.ToString(),
                    $"{x.ClauseNumber} ({x.RequirementCode})",
                    x.Description,
                    x.Reference,
                    x.EvidenceCitation
                }).ToList();
                body.Add(CreateTable(
                    new[]
                    {
                        "#",
                        BilingualLabel("البند", "Clause", lang),
                        BilingualLabel("الوصف", "Description", lang),
                        BilingualLabel("المرجع", "Reference", lang),
                        BilingualLabel("الدليل", "Evidence", lang)
                    }, ncRows, isRtlPrimary));
            }

            // 6. Section 6: Opportunities for Improvement
            AddSectionHeader(body, 6, "سادساً: فرص التحسين", "Section 6: Opportunities for Improvement", lang);
            if (report.Section6OpportunitiesForImprovement.Count == 0)
            {
                body.Add(CreateParagraph(SelectLang("لا توجد فرص تحسين مسجلة في السجل المؤسسي حالياً.", "No opportunities for improvement currently recorded.", lang), isRtlPrimary));
            }
            else
            {
                var ofiRows = report.Section6OpportunitiesForImprovement.Select(x => new[]
                {
                    x.Index.ToString(),
                    SelectLang(x.AreaAr, x.AreaEn, lang),
                    x.Observation,
                    SelectLang(x.ImpactAr, x.ImpactEn, lang)
                }).ToList();
                body.Add(CreateTable(
                    new[]
                    {
                        "#",
                        BilingualLabel("المجال", "Area", lang),
                        BilingualLabel("الملاحظة", "Observation", lang),
                        BilingualLabel("الأثر", "Impact", lang)
                    }, ofiRows, isRtlPrimary));
            }

            // 7. Section 7: Recommendations
            AddSectionHeader(body, 7, "سابعا: التوصيات", "Section 7: Recommendations", lang);
            if (report.Section7Recommendations.Count == 0)
            {
                body.Add(CreateParagraph(SelectLang("لا توجد توصيات تصحيحية أو وقائية مطلوبة بناءً على السجلات الحالية.", "No corrective or preventive recommendations triggered from current records.", lang), isRtlPrimary));
            }
            else
            {
                var recRows = report.Section7Recommendations.Select(x => new[]
                {
                    x.Index.ToString(),
                    SelectLang(x.RecommendationAr, x.RecommendationEn, lang),
                    SelectLang(x.ActionTypeAr, x.ActionTypeEn, lang),
                    SelectLang(x.ResponsibleAr, x.ResponsibleEn, lang),
                    x.Timeline
                }).ToList();
                body.Add(CreateTable(
                    new[]
                    {
                        "#",
                        BilingualLabel("التوصية", "Recommendation", lang),
                        BilingualLabel("نوع الإجراء", "Action Type", lang),
                        BilingualLabel("المسؤول", "Responsible", lang),
                        BilingualLabel("المدة", "Timeline", lang)
                    }, recRows, isRtlPrimary));
            }

            // 8. Section 8: Overall Assessment
            AddSectionHeader(body, 8, "ثامناً: التقييم العام", "Section 8: Overall Assessment", lang);
            var s8 = report.Section8OverallAssessment;
            var s8Rows = new List<string[]>
            {
                new[] { BilingualLabel("التقدير العام الرسمي (سلم الجامعة الخماسي)", "Official 5-Tier University Rating", lang), SelectLang(s8.InstitutionalRatingAr, s8.InstitutionalRatingEn, lang) },
                new[] { BilingualLabel("حالة إغلاق سير العمل", "Workflow Closure Classification", lang), SelectLang(s8.WorkflowClosureStatusAr, s8.WorkflowClosureStatusEn, lang) },
                new[] { BilingualLabel("مستوى الالتزام التفصيلي", "Compliance Level", lang), SelectLang(s8.ComplianceLevelAr, s8.ComplianceLevelEn, lang) },
                new[] { BilingualLabel("نسبة الامتثال", "Compliance Percentage", lang), SelectLang(s8.CompliancePercentageDisplayAr, s8.CompliancePercentageDisplayEn, lang) },
                new[] { BilingualLabel("مستوى المخاطر", "Risk Level", lang), SelectLang(s8.RiskLevelAr, s8.RiskLevelEn, lang) },
                new[] { BilingualLabel("مرجعية التقييم", "Threshold Policy", lang), SelectLang(s8.ThresholdPolicyNoteAr, s8.ThresholdPolicyNoteEn, lang) }
            };
            body.Add(CreateTable(new[] { BilingualLabel("المؤشر", "Indicator", lang), BilingualLabel("التقييم", "Evaluation", lang) }, s8Rows, isRtlPrimary));

            // 9. Section 9: Conclusion
            AddSectionHeader(body, 9, "تاسعاً: الخلاصة", "Section 9: Conclusion", lang);
            body.Add(CreateParagraph(SelectLang(report.Section9Conclusion.ConclusionAr, report.Section9Conclusion.ConclusionEn, lang), isRtlPrimary));
            if (!string.IsNullOrWhiteSpace(report.Section9Conclusion.MissingDataNoticeAr))
            {
                body.Add(CreateParagraph(SelectLang(report.Section9Conclusion.MissingDataNoticeAr, report.Section9Conclusion.MissingDataNoticeEn, lang), isRtlPrimary, bold: true));
            }

            // 10. Section 10: Approvals & Sign-off
            AddSectionHeader(body, 10, "عاشراً: الاعتماد", "Section 10: Approval & Sign-off", lang);
            var s10Rows = report.Section10Approvals.Signatures.Select(sig => new[]
            {
                SelectLang(sig.RoleAr, sig.RoleEn, lang),
                SelectLang(sig.NameAr, sig.NameEn, lang),
                SelectLang(sig.SignOffStatusAr, sig.SignOffStatusEn, lang),
                sig.SignedAtUtc.HasValue ? sig.SignedAtUtc.Value.ToString("yyyy-MM-dd HH:mm") : "-"
            }).ToList();
            body.Add(CreateTable(
                new[]
                {
                    BilingualLabel("الصفة", "Role", lang),
                    BilingualLabel("الاسم", "Name", lang),
                    BilingualLabel("التوقيع / الحالة", "Signature / Status", lang),
                    BilingualLabel("التاريخ", "Date", lang)
                }, s10Rows, isRtlPrimary));

            body.Add(CreateParagraph(
                SelectLang(report.Section10Approvals.ExternalVerificationNoticeAr, report.Section10Approvals.ExternalVerificationNoticeEn, lang),
                isRtlPrimary));

            body.Add(CreateParagraph(
                SelectLang(report.Section10Approvals.AdvisoryBoundaryNoticeAr, report.Section10Approvals.AdvisoryBoundaryNoticeEn, lang),
                isRtlPrimary));

            if (report.ChecklistAppendix != null)
            {
                var app = report.ChecklistAppendix;
                AddSectionHeader(
                    body,
                    11,
                    "ملحق قائمة التدقيق الداخلي الرسمية للجامعة (13 مجالاً / 31 سؤالاً)",
                    "Appendix: Official University Internal Audit Checklist (13 Domains / 31 Questions)",
                    lang);
                body.Add(CreateParagraph(
                    SelectLang(app.CompletenessNoticeAr, app.CompletenessNoticeEn, lang),
                    isRtlPrimary,
                    bold: true));
                body.Add(CreateParagraph(
                    BilingualLabel(
                        $"بوابة تفويض الدورة الحالية: {app.AuthorizationGateStatus} | حالة الإثبات: {app.AuthorizationProvenanceStatus ?? "Unverified"} {(string.IsNullOrWhiteSpace(app.AuthorizationProgrammeRef) ? "" : $"[{app.AuthorizationProgrammeRef}]")} | الدورة: {app.AuthorizationCycleLabel ?? "-"} | الوحدة: {app.AuthorizationUnitCode ?? "-"} | الوثيقة: {app.AuthorizationSourceDocumentId ?? "-"} ({app.AuthorizationIssuingAuthority ?? "-"}) | المرجع التاريخي السابق: {app.HistoricalReferenceCode}",
                        $"Current Authorization Gate: {app.AuthorizationGateStatus} | Provenance: {app.AuthorizationProvenanceStatus ?? "Unverified"} {(string.IsNullOrWhiteSpace(app.AuthorizationProgrammeRef) ? "" : $"[{app.AuthorizationProgrammeRef}]")} | Cycle: {app.AuthorizationCycleLabel ?? "-"} | Unit: {app.AuthorizationUnitCode ?? "-"} | Doc: {app.AuthorizationSourceDocumentId ?? "-"} ({app.AuthorizationIssuingAuthority ?? "-"}) | Historical Baseline: {app.HistoricalReferenceCode}",
                        lang),
                    isRtlPrimary));
                body.Add(CreateParagraph(
                    SelectLang(app.VerificationDisclosureAr, app.VerificationDisclosureEn, lang),
                    isRtlPrimary));

                var appRows = app.Items.Select(item => new[]
                {
                    item.SequenceGlobal.ToString(),
                    $"{item.DomainCode} ({(item.DomainScope == "Shared" ? BilingualLabel("مشترك", "Shared", lang) : BilingualLabel("خاص", "Unit", lang))})",
                    item.QuestionCode,
                    SelectLang(item.QuestionTextAr, item.QuestionTextEn, lang),
                    item.AssessmentStatus,
                    item.EvidenceSummary,
                    item.FindingsSummary
                }).ToList();

                body.Add(CreateTable(
                    new[]
                    {
                        "#",
                        BilingualLabel("المجال", "Domain", lang),
                        BilingualLabel("الرمز", "Code", lang),
                        BilingualLabel("سؤال التدقيق", "Audit Question", lang),
                        BilingualLabel("التقييم", "Assessment", lang),
                        BilingualLabel("حالة الأدلة", "Evidence", lang),
                        BilingualLabel("الملاحظات / CAP", "Findings / CAP", lang)
                    }, appRows, isRtlPrimary));
            }

            return new XDocument(
                new XDeclaration("1.0", "UTF-8", "yes"),
                new XElement(W + "document",
                    new XAttribute(XNamespace.Xmlns + "w", W),
                    new XAttribute(XNamespace.Xmlns + "r", R),
                    body));
        }

        private static void AddSectionHeader(XElement body, int number, string arTitle, string enTitle, ReportExportLanguage lang)
        {
            var text = lang switch
            {
                ReportExportLanguage.Ar => arTitle,
                ReportExportLanguage.En => enTitle,
                _ => $"{arTitle} | {enTitle}"
            };
            body.Add(CreateHeading(text, isRtl: lang != ReportExportLanguage.En, fontSizeHalfPts: 24, colorHex: "1B365D"));
        }

        private static string BilingualLabel(string ar, string en, ReportExportLanguage lang) => lang switch
        {
            ReportExportLanguage.Ar => ar,
            ReportExportLanguage.En => en,
            _ => $"{ar} / {en}"
        };

        private static string SelectLang(string ar, string en, ReportExportLanguage lang) => lang switch
        {
            ReportExportLanguage.Ar => string.IsNullOrWhiteSpace(ar) ? en : ar,
            ReportExportLanguage.En => string.IsNullOrWhiteSpace(en) ? ar : en,
            _ => string.Equals(ar, en, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(en)
                ? ar
                : string.IsNullOrWhiteSpace(ar) ? en : $"{ar} | {en}"
        };

        private static XElement CreateHeading(string text, bool isRtl, int fontSizeHalfPts, string colorHex)
        {
            return CreateParagraph(text, isRtl, bold: true, fontSizeHalfPts: fontSizeHalfPts, colorHex: colorHex);
        }

        private static XElement CreateParagraph(string text, bool isRtl, bool bold = false, int fontSizeHalfPts = 21, string colorHex = "111827")
        {
            var pPr = new XElement(W + "pPr",
                new XElement(W + "spacing", new XAttribute(W + "before", "80"), new XAttribute(W + "after", "80")),
                new XElement(W + "jc", new XAttribute(W + "val", isRtl ? "right" : "left")));
            if (isRtl)
            {
                pPr.Add(new XElement(W + "bidi"));
            }

            var rPr = new XElement(W + "rPr",
                new XElement(W + "color", new XAttribute(W + "val", colorHex)),
                new XElement(W + "sz", new XAttribute(W + "val", fontSizeHalfPts.ToString())),
                new XElement(W + "szCs", new XAttribute(W + "val", fontSizeHalfPts.ToString())));
            if (bold) rPr.Add(new XElement(W + "b"), new XElement(W + "bCs"));
            if (isRtl) rPr.Add(new XElement(W + "rtl"));

            return new XElement(W + "p",
                pPr,
                new XElement(W + "r",
                    rPr,
                    new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), SanitizeXmlText(text))));
        }

        private static XElement CreateTable(string[] headers, List<string[]> rows, bool isRtl)
        {
            var tblPr = new XElement(W + "tblPr",
                new XElement(W + "tblW", new XAttribute(W + "w", "9200"), new XAttribute(W + "type", "dxa")),
                new XElement(W + "tblBorders",
                    BorderEl("top"), BorderEl("left"), BorderEl("bottom"), BorderEl("right"), BorderEl("insideH"), BorderEl("insideV")));

            if (isRtl)
            {
                tblPr.Add(new XElement(W + "bidiVisual"));
            }

            var tbl = new XElement(W + "tbl", tblPr);

            // Header row
            var hdrTr = new XElement(W + "tr");
            foreach (var h in headers)
            {
                hdrTr.Add(CreateCell(h, isRtl, bold: true, shadeFill: "E2E8F0"));
            }
            tbl.Add(hdrTr);

            foreach (var row in rows)
            {
                var tr = new XElement(W + "tr");
                for (int i = 0; i < headers.Length; i++)
                {
                    var cellText = i < row.Length ? (row[i] ?? string.Empty) : string.Empty;
                    tr.Add(CreateCell(cellText, isRtl, bold: false, shadeFill: null));
                }
                tbl.Add(tr);
            }

            return tbl;
        }

        private static XElement CreateCell(string text, bool isRtl, bool bold, string? shadeFill)
        {
            var tcPr = new XElement(W + "tcPr",
                new XElement(W + "tcMar",
                    new XElement(W + "top", new XAttribute(W + "w", "80"), new XAttribute(W + "type", "dxa")),
                    new XElement(W + "bottom", new XAttribute(W + "w", "80"), new XAttribute(W + "type", "dxa")),
                    new XElement(W + "left", new XAttribute(W + "w", "100"), new XAttribute(W + "type", "dxa")),
                    new XElement(W + "right", new XAttribute(W + "w", "100"), new XAttribute(W + "type", "dxa"))));

            if (!string.IsNullOrWhiteSpace(shadeFill))
            {
                tcPr.Add(new XElement(W + "shd", new XAttribute(W + "val", "clear"), new XAttribute(W + "color", "auto"), new XAttribute(W + "fill", shadeFill)));
            }

            return new XElement(W + "tc",
                tcPr,
                CreateParagraph(text, isRtl, bold: bold, fontSizeHalfPts: 19, colorHex: "1A202C"));
        }

        private static XElement BorderEl(string side) =>
            new(W + side, new XAttribute(W + "val", "single"), new XAttribute(W + "sz", "4"), new XAttribute(W + "space", "0"), new XAttribute(W + "color", "CBD5E1"));

        private static string SanitizeXmlText(string? input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            var sb = new StringBuilder(input.Length);
            foreach (var ch in input)
            {
                if (ch == '\t' || ch == '\n' || ch == '\r' || ch >= 0x20)
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }
    }
}

