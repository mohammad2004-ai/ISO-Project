using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Services.Compliance
{
    /// <summary>
    /// Enforces exact active academic cycle resolution, institutional authorization provenance,
    /// unit-scope matching, explicit Quality Manager attestation, and non-diagnostic gating.
    /// </summary>
    public static class AuditAuthorizationGatePolicy
    {
        public const string HistoricalCycleLabel = "2025/2026";
        public const string HistoricalReferenceCode = "TOP-0365";
        public const string ActiveAcademicCycleConfigKey = "ACTIVE_ACADEMIC_CYCLE";

        public const string StatusPending = "PendingCurrentAuthorization";
        public const string StatusAuthorized = "AuthorizedByReference";
        public const string StatusDiagnostic = "DiagnosticPreAuditOnly";

        public const string ProvenanceUnverified = "Unverified";
        public const string ProvenanceReferenceEnteredPendingEvidence = "ReferenceEnteredPendingEvidence";
        public const string ProvenanceSupportingDocPendingAttestation = "SupportingDocumentRecordedPendingAttestation";
        public const string ProvenanceDiagnosticPreAuditOnly = "DiagnosticPreAuditOnly";
        public const string ProvenanceQmAttestedWithSupportingDocument = "QmAttestedWithSupportingDocument";
        /// <summary>
        /// Reserved identifier only; blocked across API policy and PostgreSQL constraints/triggers in V1.
        /// </summary>
        public const string ProvenanceExternallyVerified = "ExternallyVerified";

        public const string ExternalVerificationDisclosureAr =
            "تنويه حوكمة: الاعتماد يستند إلى مرجع وثيقة مُقرّ من مدير الجودة (بيانات وصفية لأرشيف خارجي وإقرار مدير الجودة)؛ ولا يتوفر في الإصدار الأول استرجاع آلي للملف أو فحص بايتاته أو ربط تحقق خارجي مع سجل قرارات الجامعة.";

        public const string ExternalVerificationDisclosureEn =
            "Governance Notice: Authorization relies on a QM-attested document reference (externally archived metadata + Quality Manager attestation); automated file retrieval, byte-hash checking, or external university registry verification is not available in V1.";

        private static readonly Regex StrictCycleRegex = new(@"^(\d{4})/(\d{4})$", RegexOptions.Compiled);
        private static readonly Regex Sha256HexRegex = new(@"^[0-9a-fA-F]{64}$", RegexOptions.Compiled);

        private static readonly HashSet<string> BlockedPlaceholderRefs = new(StringComparer.OrdinalIgnoreCase)
        {
            "TOP-0365",
            "TOP0365",
            "PLACEHOLDER",
            "TBD",
            "N/A",
            "NA",
            "NONE",
            "NULL",
            "TEST",
            "DUMMY",
            "SAMPLE",
            "EXAMPLE",
            "FAKE",
            "PENDING",
            "DRAFT",
            "TEMP",
            "UNKNOWN",
            "000000",
            "XXXXXX"
        };

        private static readonly HashSet<string> ValidAuthorizingProvenances = new(StringComparer.Ordinal)
        {
            ProvenanceQmAttestedWithSupportingDocument
        };

        public static bool IsHistoricalCycleLabel(string? cycleLabel)
        {
            if (string.IsNullOrWhiteSpace(cycleLabel))
            {
                return false;
            }

            var normalizedDigits = Regex.Replace(cycleLabel.Trim(), @"[^0-9]", string.Empty);
            if (normalizedDigits == "20252026" || normalizedDigits == "20242025")
            {
                return true;
            }

            return normalizedDigits.Contains("20252026", StringComparison.Ordinal);
        }

        public static (bool IsValid, string? CanonicalCycle, string? ErrorAr) ValidateCycleFormat(string? rawCycleLabel, string expectedActiveCycle)
        {
            if (string.IsNullOrWhiteSpace(rawCycleLabel))
            {
                return (false, null, $"الدورة الأكاديمية مطلوبة ويجب أن تطابق الدورة النشطة المعتمدة '{expectedActiveCycle}'.");
            }

            var rawTrimmed = rawCycleLabel.Trim();

            if (IsHistoricalCycleLabel(rawTrimmed))
            {
                return (false, null, $"الدورة التاريخية '{rawTrimmed}' مغلقة للأرشفة ولا تصلح لتفويض دورة '{expectedActiveCycle}'.");
            }

            if (rawTrimmed.Contains('-', StringComparison.Ordinal) || rawTrimmed.Contains(' ', StringComparison.Ordinal))
            {
                return (false, null, $"صيغة الدورة الأكاديمية '{rawTrimmed}' غير صالحة؛ يجب استخدام الصيغة الدقيقة '{expectedActiveCycle}' دون فواصل أو مسافات داخلية.");
            }

            var match = StrictCycleRegex.Match(rawTrimmed);
            if (!match.Success)
            {
                return (false, null, $"صيغة الدورة الأكاديمية '{rawTrimmed}' غير صالحة؛ الصيغة المطلوبة هي YYYY/YYYY مثل '{expectedActiveCycle}'.");
            }

            var startYear = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var endYear = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            if (endYear != startYear + 1)
            {
                return (false, null, $"الدورة الأكاديمية '{rawTrimmed}' غير متسلسلة؛ يجب أن تكون بصيغة متعاقبة مثل '{expectedActiveCycle}'.");
            }

            if (!string.Equals(rawTrimmed, expectedActiveCycle, StringComparison.Ordinal))
            {
                return (false, null, $"الدورة الأكاديمية '{rawTrimmed}' لا تطابق الدورة الأكاديمية النشطة المعتمدة '{expectedActiveCycle}'.");
            }

            return (true, rawTrimmed, null);
        }

        public static async Task<string> ResolveValidatedActiveAcademicCycleAsync(
            IsoDbContext db,
            InstitutionalAuthorizationSettings? settings = null)
        {
            ArgumentNullException.ThrowIfNull(db);

            string? configValue = settings?.ActiveAcademicCycle;
            var dbConfig = await db.InstitutionalCycleConfigs
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.ConfigKey == ActiveAcademicCycleConfigKey);

            // Fail closed if explicit settings object was provided with empty/invalid/historical value.
            if (settings != null)
            {
                var (cfgOk, cfgCanonical, cfgErr) = ValidateSingleConfiguredCycle(settings.ActiveAcademicCycle, "إعدادات التطبيق (InstitutionalAuthorization:ActiveAcademicCycle)");
                if (!cfgOk)
                {
                    throw new TransitionValidationException(AuditTransitionErrorCodes.AuditAuthorizationRequired, cfgErr!);
                }

                if (dbConfig != null)
                {
                    if (!dbConfig.IsActive)
                    {
                        throw new TransitionValidationException(
                            AuditTransitionErrorCodes.AuditAuthorizationRequired,
                            "إعداد الدورة الأكاديمية النشطة في قاعدة البيانات معطّل؛ تم إيقاف التفويض احترازياً (Fail-Closed).");
                    }

                    var (dbOk, dbCanonical, dbErr) = ValidateSingleConfiguredCycle(dbConfig.ConfigValue, "جدول إعدادات الدورة (institutional_cycle_config)");
                    if (!dbOk)
                    {
                        throw new TransitionValidationException(AuditTransitionErrorCodes.AuditAuthorizationRequired, dbErr!);
                    }

                    if (!string.Equals(cfgCanonical, dbCanonical, StringComparison.Ordinal))
                    {
                        throw new TransitionValidationException(
                            AuditTransitionErrorCodes.AuditAuthorizationRequired,
                            $"تعارض في تعريف الدورة الأكاديمية النشطة بين إعدادات التطبيق ('{cfgCanonical}') وقاعدة البيانات ('{dbCanonical}').");
                    }
                }

                return cfgCanonical!;
            }

            // Fail closed if no settings were injected and DB config is missing, inactive, historical, or malformed.
            if (dbConfig == null || !dbConfig.IsActive)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    "إعداد الدورة الأكاديمية النشطة مفقود أو معطّل في قاعدة البيانات؛ لا يمكن المتابعة بدون إعداد دورة نشطة معتمدة (Fail-Closed).");
            }

            var (resolvedOk, resolvedCanonical, resolvedErr) = ValidateSingleConfiguredCycle(
                dbConfig.ConfigValue,
                "جدول إعدادات الدورة (institutional_cycle_config)");
            if (!resolvedOk)
            {
                throw new TransitionValidationException(AuditTransitionErrorCodes.AuditAuthorizationRequired, resolvedErr!);
            }

            return resolvedCanonical!;
        }

        private static (bool Ok, string? Canonical, string? ErrorAr) ValidateSingleConfiguredCycle(string? value, string sourceLabel)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return (false, null, $"قيمة الدورة الأكاديمية النشطة غير مهيأة في {sourceLabel}.");
            }

            var trimmed = value.Trim();
            if (IsHistoricalCycleLabel(trimmed) || trimmed.StartsWith("2025/", StringComparison.Ordinal) || trimmed.StartsWith("2024/", StringComparison.Ordinal))
            {
                return (false, null, $"الدورة المهيأة '{trimmed}' في {sourceLabel} هي دورة تاريخية غير صالحة للتفويض.");
            }

            var match = StrictCycleRegex.Match(trimmed);
            if (!match.Success)
            {
                return (false, null, $"صيغة الدورة المهيأة '{trimmed}' في {sourceLabel} غير صالحة؛ يجب أن تكون YYYY/YYYY.");
            }

            var startYear = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var endYear = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            if (endYear != startYear + 1 || startYear < 2026)
            {
                return (false, null, $"الدورة المهيأة '{trimmed}' في {sourceLabel} لا تمثل دورة حالية صالحة (>= 2026/2027).");
            }

            return (true, trimmed, null);
        }

        public static string NormalizeAndValidateProgrammeReferenceCode(string? referenceCode)
        {
            if (string.IsNullOrWhiteSpace(referenceCode))
            {
                throw new ArgumentException("رمز مرجع برنامج التدقيق السنوي إلزامي عند تفعيل التفويض المرجعي.");
            }

            var trimmed = referenceCode.Trim();
            var compactAlphaNum = Regex.Replace(trimmed, @"[^A-Za-z0-9]", string.Empty);
            if (compactAlphaNum.Contains("TOP0365", StringComparison.OrdinalIgnoreCase) ||
                compactAlphaNum.Contains("20252026", StringComparison.Ordinal))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    "المرجع التاريخي TOP-0365 يخص خطة 2025/2026 ولا يصلح لتفويض دورة حالية.");
            }

            if (BlockedPlaceholderRefs.Contains(trimmed) || BlockedPlaceholderRefs.Contains(compactAlphaNum))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    $"رمز المرجع '{trimmed}' قيمة تجريبية أو افتراضية مرفوضة؛ يلزم مرجع برنامج تدقيق مؤسسي موثق.");
            }

            var letterCount = trimmed.Count(char.IsLetter);
            var digitCount = trimmed.Count(char.IsDigit);
            if (letterCount + digitCount < 6 || letterCount < 2 || digitCount < 2)
            {
                throw new ArgumentException("رمز مرجع برنامج التدقيق يجب أن يحتوي على 6 أحرف/أرقام على الأقل ويتضمن أحرفاً وأرقاماً ذات دلالة.");
            }

            return trimmed;
        }

        public static string? NormalizeAndValidateOptionalSha256(string? sha256)
        {
            if (string.IsNullOrWhiteSpace(sha256))
            {
                return null;
            }

            var trimmed = sha256.Trim();
            if (!Sha256HexRegex.IsMatch(trimmed))
            {
                throw new ArgumentException("بصمة SHA-256 للوثيقة الداعمة يجب أن تتكون من 64 محرفاً سداسي عشرياً صحيحاً.");
            }

            return trimmed.ToLowerInvariant();
        }

        public static GateValidationOutcome EvaluateAndValidateGateUpdate(
            UpdateAuditAuthorizationGateRequest request,
            string auditUnitCode,
            string activeAcademicCycle)
        {
            ArgumentNullException.ThrowIfNull(request);

            var status = request.AuthorizationStatus?.Trim() ?? string.Empty;
            var cleanedRef = string.IsNullOrWhiteSpace(request.ProgrammeReferenceCode)
                ? null
                : request.ProgrammeReferenceCode.Trim();
            var cleanedCycle = string.IsNullOrWhiteSpace(request.CycleLabel)
                ? null
                : request.CycleLabel.Trim();
            var cleanedUnit = string.IsNullOrWhiteSpace(request.ApplicableUnitCode)
                ? null
                : request.ApplicableUnitCode.Trim();
            var cleanedAuthority = string.IsNullOrWhiteSpace(request.IssuingAuthority)
                ? null
                : request.IssuingAuthority.Trim();
            var cleanedTitle = string.IsNullOrWhiteSpace(request.DocumentTitle)
                ? null
                : request.DocumentTitle.Trim();
            var cleanedDocId = string.IsNullOrWhiteSpace(request.SourceDocumentId)
                ? null
                : request.SourceDocumentId.Trim();
            var normalizedSha = NormalizeAndValidateOptionalSha256(request.SourceDocumentSha256);
            var cleanedAttestation = string.IsNullOrWhiteSpace(request.AttestationStatement)
                ? null
                : request.AttestationStatement.Trim();
            var cleanedNotes = string.IsNullOrWhiteSpace(request.Notes)
                ? null
                : request.Notes.Trim();

            if (cleanedCycle != null && IsHistoricalCycleLabel(cleanedCycle))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    $"الدورة التاريخية '{cleanedCycle}' غير صالحة لأي تفويض حالي (الدورة النشطة: {activeAcademicCycle}).");
            }

            if (cleanedRef != null &&
                (cleanedRef.Contains("TOP-0365", StringComparison.OrdinalIgnoreCase) ||
                 cleanedRef.Contains("TOP0365", StringComparison.OrdinalIgnoreCase)))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    "المرجع التاريخي TOP-0365 يخص خطة 2025/2026 ولا يمكن اعتماده كمرجع برنامج حالي.");
            }

            if (status == StatusDiagnostic)
            {
                if (request.QmAttestationConfirmed)
                {
                    throw new TransitionValidationException(
                        AuditTransitionErrorCodes.AuditAuthorizationRequired,
                        "الوضع التشخيصي (DiagnosticPreAuditOnly) غير مفوّض بطبيعته ولا يقبل إقرار تفويض رسمي.");
                }

                return new GateValidationOutcome(
                    StatusDiagnostic,
                    ProvenanceDiagnosticPreAuditOnly,
                    ProgrammeReferenceCode: null,
                    CycleLabel: cleanedCycle,
                    ApplicableUnitCode: cleanedUnit ?? auditUnitCode,
                    IssuingAuthority: null,
                    DocumentTitle: null,
                    IssueDate: null,
                    SourceDocumentId: null,
                    SourceDocumentSha256: null,
                    AttestationStatement: null,
                    Notes: cleanedNotes ?? "فحص تشخيصي تمهيدي فقط (غير مفوّض للاعتماد أو الإغلاق الرسمي).");
            }

            if (status == StatusPending)
            {
                if (cleanedUnit != null && !string.Equals(cleanedUnit, auditUnitCode, StringComparison.Ordinal))
                {
                    throw new AuditScopeException(
                        $"الوحدة المشمولة بالتفويض '{cleanedUnit}' لا تطابق وحدة التدقيق '{auditUnitCode}'.");
                }

                if (cleanedCycle != null)
                {
                    var (cycleOk, _, cycleErr) = ValidateCycleFormat(cleanedCycle, activeAcademicCycle);
                    if (!cycleOk)
                    {
                        throw new TransitionValidationException(AuditTransitionErrorCodes.AuditAuthorizationRequired, cycleErr!);
                    }
                }

                if (cleanedRef != null)
                {
                    cleanedRef = NormalizeAndValidateProgrammeReferenceCode(cleanedRef);
                }

                var hasDocMetadata =
                    !string.IsNullOrWhiteSpace(cleanedAuthority) &&
                    !string.IsNullOrWhiteSpace(cleanedTitle) &&
                    request.IssueDate.HasValue &&
                    !string.IsNullOrWhiteSpace(cleanedDocId);

                var stagedProvenance = hasDocMetadata && cleanedRef != null
                    ? ProvenanceSupportingDocPendingAttestation
                    : (cleanedRef != null
                        ? ProvenanceReferenceEnteredPendingEvidence
                        : ProvenanceUnverified);

                return new GateValidationOutcome(
                    StatusPending,
                    stagedProvenance,
                    ProgrammeReferenceCode: cleanedRef,
                    CycleLabel: cleanedCycle,
                    ApplicableUnitCode: cleanedUnit ?? (cleanedRef != null ? auditUnitCode : null),
                    IssuingAuthority: cleanedAuthority,
                    DocumentTitle: cleanedTitle,
                    IssueDate: request.IssueDate?.Date,
                    SourceDocumentId: cleanedDocId,
                    SourceDocumentSha256: normalizedSha,
                    AttestationStatement: null,
                    Notes: cleanedNotes);
            }

            if (status != StatusAuthorized)
            {
                throw new ArgumentException("حالة تفويض التدقيق غير صالحة (PendingCurrentAuthorization / AuthorizedByReference / DiagnosticPreAuditOnly).");
            }

            // Transition to AuthorizedByReference: enforce ALL provenance, unit scope, cycle, and QM attestation requirements.
            var verifiedRef = NormalizeAndValidateProgrammeReferenceCode(cleanedRef);

            var (isCycleValid, canonicalCycle, cycleError) = ValidateCycleFormat(cleanedCycle, activeAcademicCycle);
            if (!isCycleValid)
            {
                throw new TransitionValidationException(AuditTransitionErrorCodes.AuditAuthorizationRequired, cycleError!);
            }

            if (string.IsNullOrWhiteSpace(cleanedUnit))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    "تحديد رمز الوحدة المشمولة بالتفويض (ApplicableUnitCode) إلزامي للتحقق من نطاق الوثيقة.");
            }

            if (!string.Equals(cleanedUnit, auditUnitCode, StringComparison.Ordinal))
            {
                throw new AuditScopeException(
                    $"الوثيقة المرجعية مخصصة للوحدة '{cleanedUnit}' ولا تنطبق على وحدة التدقيق '{auditUnitCode}'.");
            }

            if (string.IsNullOrWhiteSpace(cleanedAuthority) || cleanedAuthority.Length < 3)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    "الجهة المُصدرة لوثيقة التفويض (IssuingAuthority) إلزامية ولا تقل عن 3 أحرف.");
            }

            if (string.IsNullOrWhiteSpace(cleanedTitle) || cleanedTitle.Length < 5)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    "عنوان وثيقة التفويض الداعمة (DocumentTitle) إلزامي ولا يقل عن 5 أحرف.");
            }

            if (!request.IssueDate.HasValue || request.IssueDate.Value.Date < new DateTime(2025, 1, 1) ||
                request.IssueDate.Value.Date > DateTime.UtcNow.Date.AddDays(1))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    "تاريخ إصدار وثيقة التفويض (IssueDate) إلزامي ويجب أن يكون تاريخاً منطقياً غير مستقبلي.");
            }

            if (string.IsNullOrWhiteSpace(cleanedDocId) || cleanedDocId.Length < 3 || BlockedPlaceholderRefs.Contains(cleanedDocId))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    "رقم/معرّف الوثيقة المرجعية الداعمة (SourceDocumentId) إلزامي ولا يقبل قيماً افتراضية.");
            }

            if (!request.QmAttestationConfirmed)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    "لا يكفي إدخال رمز مرجعي أو بيانات وثيقة فقط؛ يلزم تأكيد إقرار مدير الجودة الصريح (QmAttestationConfirmed = true).");
            }

            if (string.IsNullOrWhiteSpace(cleanedAttestation) || cleanedAttestation.Length < 10)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    "نص إقرار مدير الجودة (AttestationStatement) إلزامي ولا يقل عن 10 أحرف لتوثيق مرجعية الوثيقة.");
            }

            return new GateValidationOutcome(
                StatusAuthorized,
                ProvenanceQmAttestedWithSupportingDocument,
                ProgrammeReferenceCode: verifiedRef,
                CycleLabel: canonicalCycle!,
                ApplicableUnitCode: cleanedUnit,
                IssuingAuthority: cleanedAuthority,
                DocumentTitle: cleanedTitle,
                IssueDate: request.IssueDate.Value.Date,
                SourceDocumentId: cleanedDocId,
                SourceDocumentSha256: normalizedSha,
                AttestationStatement: cleanedAttestation,
                Notes: cleanedNotes);
        }

        public static async Task<AuditAuthorizationGate> EnsureAuthorizedForFormalCompletionAsync(
            IsoDbContext db,
            Guid auditId,
            string operationAr,
            string operationEn,
            InstitutionalAuthorizationSettings? settings = null)
        {
            var activeCycle = await ResolveValidatedActiveAcademicCycleAsync(db, settings);

            var audit = await db.Audits
                .Include(a => a.OrganizationalUnit)
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == auditId);

            if (audit == null || audit.OrganizationalUnit == null)
            {
                throw new AuditNotFoundException("عملية التدقيق المحددة غير موجودة.");
            }

            var gate = await db.AuditAuthorizationGates
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.AuditId == auditId);

            if (gate == null)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    $"لا يمكن {operationAr} ({operationEn}): سجل بوابة تفويض الدورة الحالية غير موجود؛ الحطة التاريخية TOP-0365 تخص دورة 2025/2026 فقط.");
            }

            if (string.Equals(gate.AuthorizationStatus, StatusDiagnostic, StringComparison.Ordinal))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    $"لا يمكن {operationAr} ({operationEn}): العملية مصنّفة كفحص تشخيصي تمهيدي غير مفوّض ({StatusDiagnostic})؛ هذا الوضع غير صالح للإغلاق أو الاعتماد الرسمي.");
            }

            if (!string.Equals(gate.AuthorizationStatus, StatusAuthorized, StringComparison.Ordinal))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    $"لا يمكن {operationAr} ({operationEn}): حالة التفويض الحالية هي '{gate.AuthorizationStatus}' وليست '{StatusAuthorized}'. الخطة التاريخية TOP-0365 تخص دورة 2025/2026 فقط.");
            }

            var (cycleValid, _, cycleErr) = ValidateCycleFormat(gate.CycleLabel, activeCycle);
            if (!cycleValid)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    $"لا يمكن {operationAr} ({operationEn}): {cycleErr}");
            }

            if (string.IsNullOrWhiteSpace(gate.ApplicableUnitCode) ||
                !string.Equals(gate.ApplicableUnitCode, audit.OrganizationalUnit.Code, StringComparison.Ordinal))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    $"لا يمكن {operationAr} ({operationEn}): نطاق الوحدة في التفويض ('{gate.ApplicableUnitCode ?? "غير محدد"}') لا يطابق وحدة التدقيق '{audit.OrganizationalUnit.Code}'.");
            }

            if (string.Equals(gate.ProvenanceStatus, ProvenanceExternallyVerified, StringComparison.Ordinal))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    $"لا يمكن {operationAr} ({operationEn}): حالة '{ProvenanceExternallyVerified}' معطلة في الإصدار الأول لعدم توفر تحقق خارجي آلي؛ المسار المعتمد هو '{ProvenanceQmAttestedWithSupportingDocument}' فقط.");
            }

            if (!ValidAuthorizingProvenances.Contains(gate.ProvenanceStatus))
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    $"لا يمكن {operationAr} ({operationEn}): حالة الإثبات المرجعي '{gate.ProvenanceStatus}' غير مكتملة؛ يتطلب التفويض إقرار مدير الجودة ومرجع وثيقة مُقرّ من مدير الجودة ({ProvenanceQmAttestedWithSupportingDocument}).");
            }

            _ = NormalizeAndValidateProgrammeReferenceCode(gate.ProgrammeReferenceCode);

            if (string.IsNullOrWhiteSpace(gate.IssuingAuthority) ||
                string.IsNullOrWhiteSpace(gate.DocumentTitle) ||
                !gate.IssueDate.HasValue ||
                string.IsNullOrWhiteSpace(gate.SourceDocumentId) ||
                !gate.AttestedByUserId.HasValue ||
                !gate.AttestedAtUtc.HasValue)
            {
                throw new TransitionValidationException(
                    AuditTransitionErrorCodes.AuditAuthorizationRequired,
                    $"لا يمكن {operationAr} ({operationEn}): بيانات الإثبات المؤسسي أو إقرار مدير الجودة ناقصة في سجل التفويض.");
            }

            return gate;
        }
    }

    public sealed record GateValidationOutcome(
        string AuthorizationStatus,
        string ProvenanceStatus,
        string? ProgrammeReferenceCode,
        string? CycleLabel,
        string? ApplicableUnitCode,
        string? IssuingAuthority,
        string? DocumentTitle,
        DateTime? IssueDate,
        string? SourceDocumentId,
        string? SourceDocumentSha256,
        string? AttestationStatement,
        string? Notes);
}
