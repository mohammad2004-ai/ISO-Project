using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Services.Validation
{
    public sealed class EvidenceVersionMetadataResolution
    {
        public string SanitizedOriginalFileName { get; init; } = string.Empty;
        public string OriginalExtension { get; init; } = string.Empty;
        public string DetectedMimeType { get; init; } = string.Empty;
        public string ExpectedSha256 { get; init; } = string.Empty;
        public bool HasValidSha256 { get; init; }
        public bool IsMetadataValid { get; init; }
        public bool IsSupportedForExtraction { get; init; }
        public bool IsSuitableForExtraction => IsMetadataValid && HasValidSha256 && IsSupportedForExtraction;
        public string RecommendedTransmissionMode { get; init; } = "MetadataOnly";
        public string? FailureCode { get; init; }
        public string? FailureReason { get; init; }
    }

    public static class EvidenceVersionMetadataResolver
    {
        private const string PdfMimeType = "application/pdf";
        private const string DocxMimeType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
        private const string XlsxMimeType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private const string PngMimeType = "image/png";
        private const string JpegMimeType = "image/jpeg";
        private const string TxtMimeType = "text/plain";

        private static readonly Dictionary<string, string> KnownUploadFormatMimeMap = new(StringComparer.OrdinalIgnoreCase)
        {
            [".xlsx"] = XlsxMimeType,
            [".png"] = PngMimeType,
            [".jpg"] = JpegMimeType,
            [".jpeg"] = JpegMimeType
        };

        public static EvidenceVersionMetadataResolution Resolve(EvidenceVersion version, string? fallbackDocumentCode = null)
        {
            ArgumentNullException.ThrowIfNull(version);

            var expectedSha = (version.Sha256Hash ?? string.Empty).Trim().ToLowerInvariant();
            var hasValidSha = IsValidSha256Hex(expectedSha);

            var storageFileName = !string.IsNullOrWhiteSpace(version.StoragePath)
                ? Path.GetFileName(version.StoragePath.Trim())
                : string.Empty;
            var storageExt = Path.GetExtension(storageFileName).ToLowerInvariant();
            var isOpaqueStoragePath = string.IsNullOrWhiteSpace(storageExt)
                || string.Equals(storageExt, ".bin", StringComparison.OrdinalIgnoreCase);

            var fallbackDisplayName = !string.IsNullOrWhiteSpace(storageFileName)
                ? storageFileName
                : $"{(string.IsNullOrWhiteSpace(fallbackDocumentCode) ? "evidence" : fallbackDocumentCode.Trim())}.bin";

            string? rawOriginalFileName = null;
            string? notesDetectedMime = null;

            if (!string.IsNullOrWhiteSpace(version.ValidationNotes))
            {
                var notesRaw = version.ValidationNotes.Trim();
                var parsedAsObject = false;
                JsonDocument? parsedDoc = null;

                try
                {
                    parsedDoc = JsonDocument.Parse(notesRaw);
                    if (parsedDoc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        parsedAsObject = true;
                        var root = parsedDoc.RootElement;

                        rawOriginalFileName = TryReadStringProperty(root, "originalFileName");
                        notesDetectedMime = TryReadStringProperty(root, "detectedMime");

                        if (string.IsNullOrWhiteSpace(rawOriginalFileName))
                        {
                            return new EvidenceVersionMetadataResolution
                            {
                                SanitizedOriginalFileName = fallbackDisplayName,
                                DetectedMimeType = version.MimeType ?? string.Empty,
                                ExpectedSha256 = hasValidSha ? expectedSha : string.Empty,
                                HasValidSha256 = hasValidSha,
                                IsMetadataValid = false,
                                IsSupportedForExtraction = false,
                                RecommendedTransmissionMode = hasValidSha ? "MetadataOnly" : "Skipped",
                                FailureCode = "MISSING_ORIGINAL_FILENAME_METADATA",
                                FailureReason = $"تم رفض استخراج محتوى الملف '{fallbackDisplayName}' لعدم توفر الاسم الأصلي الموثق (originalFileName) في البيانات الوصفية."
                            };
                        }

                        var displayOriginalName = SanitizeDisplayNameOrFallback(rawOriginalFileName, fallbackDisplayName);
                        foreach (var digestPropertyName in new[] { "sha256", "sourceSha256" })
                        {
                            if (!TryValidateOptionalMetadataDigest(
                                root,
                                digestPropertyName,
                                expectedSha,
                                hasValidSha,
                                displayOriginalName,
                                out var digestFailureReason))
                            {
                                return new EvidenceVersionMetadataResolution
                                {
                                    SanitizedOriginalFileName = displayOriginalName,
                                    OriginalExtension = Path.GetExtension(rawOriginalFileName.Trim()).ToLowerInvariant(),
                                    DetectedMimeType = notesDetectedMime ?? version.MimeType ?? string.Empty,
                                    ExpectedSha256 = hasValidSha ? expectedSha : string.Empty,
                                    HasValidSha256 = hasValidSha,
                                    IsMetadataValid = false,
                                    IsSupportedForExtraction = false,
                                    RecommendedTransmissionMode = "Skipped",
                                    FailureCode = "METADATA_SHA256_MISMATCH",
                                    FailureReason = digestFailureReason
                                };
                            }
                        }

                        if (!string.IsNullOrWhiteSpace(notesDetectedMime) &&
                            !string.IsNullOrWhiteSpace(version.MimeType) &&
                            !string.Equals(notesDetectedMime.Trim(), version.MimeType.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            return new EvidenceVersionMetadataResolution
                            {
                                SanitizedOriginalFileName = SanitizeDisplayNameOrFallback(rawOriginalFileName, fallbackDisplayName),
                                OriginalExtension = Path.GetExtension(rawOriginalFileName.Trim()).ToLowerInvariant(),
                                DetectedMimeType = version.MimeType.Trim(),
                                ExpectedSha256 = hasValidSha ? expectedSha : string.Empty,
                                HasValidSha256 = hasValidSha,
                                IsMetadataValid = false,
                                IsSupportedForExtraction = false,
                                RecommendedTransmissionMode = "MetadataOnly",
                                FailureCode = "EXTENSION_MIME_MISMATCH",
                                FailureReason = $"تم رفض استخراج محتوى الملف '{rawOriginalFileName}' بسبب تضارب نوع MIME بين سجل النسخة ({version.MimeType}) والبيانات الوصفية ({notesDetectedMime})."
                            };
                        }
                    }
                }
                catch (JsonException)
                {
                    parsedDoc = null;
                }
                finally
                {
                    parsedDoc?.Dispose();
                }

                if (!parsedAsObject)
                {
                    var looksLikeJson = notesRaw.StartsWith("{", StringComparison.Ordinal) ||
                                        notesRaw.StartsWith("[", StringComparison.Ordinal);

                    if (isOpaqueStoragePath || looksLikeJson)
                    {
                        return new EvidenceVersionMetadataResolution
                        {
                            SanitizedOriginalFileName = fallbackDisplayName,
                            DetectedMimeType = version.MimeType ?? string.Empty,
                            ExpectedSha256 = hasValidSha ? expectedSha : string.Empty,
                            HasValidSha256 = hasValidSha,
                            IsMetadataValid = false,
                            IsSupportedForExtraction = false,
                            RecommendedTransmissionMode = hasValidSha ? "MetadataOnly" : "Skipped",
                            FailureCode = "MALFORMED_VALIDATION_NOTES_JSON",
                            FailureReason = $"تم رفض استخراج محتوى الملف '{fallbackDisplayName}' بسبب تلف أو عدم صلاحية بنية JSON في حقل ValidationNotes."
                        };
                    }

                    // Legacy plain-text ValidationNotes on non-opaque explicit extension path
                    rawOriginalFileName = storageFileName;
                }
            }
            else
            {
                if (isOpaqueStoragePath)
                {
                    return new EvidenceVersionMetadataResolution
                    {
                        SanitizedOriginalFileName = fallbackDisplayName,
                        DetectedMimeType = version.MimeType ?? string.Empty,
                        ExpectedSha256 = hasValidSha ? expectedSha : string.Empty,
                        HasValidSha256 = hasValidSha,
                        IsMetadataValid = false,
                        IsSupportedForExtraction = false,
                        RecommendedTransmissionMode = hasValidSha ? "MetadataOnly" : "Skipped",
                        FailureCode = "MISSING_ORIGINAL_FILENAME_METADATA",
                        FailureReason = $"تم رفض استخراج محتوى الملف '{fallbackDisplayName}' لعدم توفر البيانات الوصفية للاسم الأصلي (ValidationNotes فارغ مع مسار تخزين معتم)."
                    };
                }

                rawOriginalFileName = storageFileName;
            }

            if (!TrySanitizeFileName(rawOriginalFileName, out var sanitizedFileName))
            {
                return new EvidenceVersionMetadataResolution
                {
                    SanitizedOriginalFileName = fallbackDisplayName,
                    DetectedMimeType = notesDetectedMime ?? version.MimeType ?? string.Empty,
                    ExpectedSha256 = hasValidSha ? expectedSha : string.Empty,
                    HasValidSha256 = hasValidSha,
                    IsMetadataValid = false,
                    IsSupportedForExtraction = false,
                    RecommendedTransmissionMode = hasValidSha ? "MetadataOnly" : "Skipped",
                    FailureCode = "INVALID_ORIGINAL_FILENAME",
                    FailureReason = $"تم رفض استخراج محتوى الملف '{fallbackDisplayName}' لأن الاسم الأصلي المستخرج غير صالح أو لا يحمل امتداداً صريحاً."
                };
            }

            var ext = Path.GetExtension(sanitizedFileName).ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(ext) || string.Equals(ext, ".bin", StringComparison.OrdinalIgnoreCase))
            {
                return new EvidenceVersionMetadataResolution
                {
                    SanitizedOriginalFileName = sanitizedFileName,
                    OriginalExtension = ext,
                    DetectedMimeType = notesDetectedMime ?? version.MimeType ?? string.Empty,
                    ExpectedSha256 = hasValidSha ? expectedSha : string.Empty,
                    HasValidSha256 = hasValidSha,
                    IsMetadataValid = false,
                    IsSupportedForExtraction = false,
                    RecommendedTransmissionMode = hasValidSha ? "MetadataOnly" : "Skipped",
                    FailureCode = "INVALID_ORIGINAL_FILENAME",
                    FailureReason = $"تم رفض استخراج محتوى الملف '{fallbackDisplayName}' لأن الاسم الأصلي المستخرج غير صالح أو لا يحمل امتداداً صريحاً."
                };
            }

            var effectiveMime = (!string.IsNullOrWhiteSpace(notesDetectedMime)
                ? notesDetectedMime
                : version.MimeType ?? string.Empty).Trim();

            if (!hasValidSha)
            {
                return new EvidenceVersionMetadataResolution
                {
                    SanitizedOriginalFileName = sanitizedFileName,
                    OriginalExtension = ext,
                    DetectedMimeType = effectiveMime,
                    ExpectedSha256 = string.Empty,
                    HasValidSha256 = false,
                    IsMetadataValid = false,
                    IsSupportedForExtraction = false,
                    RecommendedTransmissionMode = "Skipped",
                    FailureCode = "INVALID_STORED_SHA256",
                    FailureReason = $"تم استبعاد محتوى الملف '{sanitizedFileName}' لعدم وجود بصمة SHA-256 صالحة أو لاستخدام بصمة صفرية/غير مكتملة في السجل."
                };
            }

            if (string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(effectiveMime, PdfMimeType, StringComparison.OrdinalIgnoreCase))
                {
                    return new EvidenceVersionMetadataResolution
                    {
                        SanitizedOriginalFileName = sanitizedFileName,
                        OriginalExtension = ext,
                        DetectedMimeType = effectiveMime,
                        ExpectedSha256 = expectedSha,
                        HasValidSha256 = true,
                        IsMetadataValid = false,
                        IsSupportedForExtraction = false,
                        RecommendedTransmissionMode = "MetadataOnly",
                        FailureCode = "EXTENSION_MIME_MISMATCH",
                        FailureReason = $"تم رفض استخراج محتوى الملف '{sanitizedFileName}' بسبب عدم تطابق الامتداد '.pdf' مع نوع MIME الموثق '{effectiveMime}'."
                    };
                }

                return new EvidenceVersionMetadataResolution
                {
                    SanitizedOriginalFileName = sanitizedFileName,
                    OriginalExtension = ext,
                    DetectedMimeType = PdfMimeType,
                    ExpectedSha256 = expectedSha,
                    HasValidSha256 = true,
                    IsMetadataValid = true,
                    IsSupportedForExtraction = true,
                    RecommendedTransmissionMode = "Base64File"
                };
            }

            if (string.Equals(ext, ".docx", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(effectiveMime, DocxMimeType, StringComparison.OrdinalIgnoreCase))
                {
                    return new EvidenceVersionMetadataResolution
                    {
                        SanitizedOriginalFileName = sanitizedFileName,
                        OriginalExtension = ext,
                        DetectedMimeType = effectiveMime,
                        ExpectedSha256 = expectedSha,
                        HasValidSha256 = true,
                        IsMetadataValid = false,
                        IsSupportedForExtraction = false,
                        RecommendedTransmissionMode = "MetadataOnly",
                        FailureCode = "EXTENSION_MIME_MISMATCH",
                        FailureReason = $"تم رفض استخراج محتوى الملف '{sanitizedFileName}' بسبب عدم تطابق الامتداد '.docx' مع نوع MIME الموثق '{effectiveMime}'."
                    };
                }

                return new EvidenceVersionMetadataResolution
                {
                    SanitizedOriginalFileName = sanitizedFileName,
                    OriginalExtension = ext,
                    DetectedMimeType = DocxMimeType,
                    ExpectedSha256 = expectedSha,
                    HasValidSha256 = true,
                    IsMetadataValid = true,
                    IsSupportedForExtraction = true,
                    RecommendedTransmissionMode = "Base64File"
                };
            }

            if (string.Equals(ext, ".txt", StringComparison.OrdinalIgnoreCase))
            {
                if (!effectiveMime.StartsWith(TxtMimeType, StringComparison.OrdinalIgnoreCase))
                {
                    return new EvidenceVersionMetadataResolution
                    {
                        SanitizedOriginalFileName = sanitizedFileName,
                        OriginalExtension = ext,
                        DetectedMimeType = effectiveMime,
                        ExpectedSha256 = expectedSha,
                        HasValidSha256 = true,
                        IsMetadataValid = false,
                        IsSupportedForExtraction = false,
                        RecommendedTransmissionMode = "MetadataOnly",
                        FailureCode = "EXTENSION_MIME_MISMATCH",
                        FailureReason = $"تم رفض استخراج محتوى الملف '{sanitizedFileName}' بسبب عدم تطابق الامتداد '.txt' مع نوع MIME الموثق '{effectiveMime}'."
                    };
                }

                return new EvidenceVersionMetadataResolution
                {
                    SanitizedOriginalFileName = sanitizedFileName,
                    OriginalExtension = ext,
                    DetectedMimeType = TxtMimeType,
                    ExpectedSha256 = expectedSha,
                    HasValidSha256 = true,
                    IsMetadataValid = true,
                    IsSupportedForExtraction = true,
                    RecommendedTransmissionMode = "Utf8Text"
                };
            }

            // Unsupported extraction extensions (e.g. .xlsx, .png, .jpg, .csv, .md)
            if (KnownUploadFormatMimeMap.TryGetValue(ext, out var expectedKnownMime) &&
                !string.IsNullOrWhiteSpace(effectiveMime) &&
                !string.Equals(effectiveMime, expectedKnownMime, StringComparison.OrdinalIgnoreCase))
            {
                return new EvidenceVersionMetadataResolution
                {
                    SanitizedOriginalFileName = sanitizedFileName,
                    OriginalExtension = ext,
                    DetectedMimeType = effectiveMime,
                    ExpectedSha256 = expectedSha,
                    HasValidSha256 = true,
                    IsMetadataValid = false,
                    IsSupportedForExtraction = false,
                    RecommendedTransmissionMode = "MetadataOnly",
                    FailureCode = "EXTENSION_MIME_MISMATCH",
                    FailureReason = $"تم رفض استخراج محتوى الملف '{sanitizedFileName}' بسبب عدم تطابق الامتداد '{ext}' مع نوع MIME الموثق '{effectiveMime}'."
                };
            }

            return new EvidenceVersionMetadataResolution
            {
                SanitizedOriginalFileName = sanitizedFileName,
                OriginalExtension = ext,
                DetectedMimeType = effectiveMime,
                ExpectedSha256 = expectedSha,
                HasValidSha256 = true,
                IsMetadataValid = true,
                IsSupportedForExtraction = false,
                RecommendedTransmissionMode = "MetadataOnly",
                FailureCode = "UNSUPPORTED_EXTRACTION_EXTENSION",
                FailureReason = $"التنسيق '{ext}' غير قابل للاستخراج النصي الآلي؛ أُرسلت البيانات الوصفية فقط."
            };
        }

        public static bool TryExtractOriginalFileName(string? validationNotes, out string sanitizedOriginalFileName)
        {
            sanitizedOriginalFileName = string.Empty;
            if (string.IsNullOrWhiteSpace(validationNotes))
            {
                return false;
            }

            try
            {
                using var doc = JsonDocument.Parse(validationNotes);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return false;
                }

                var rawName = TryReadStringProperty(doc.RootElement, "originalFileName");
                if (!TrySanitizeFileName(rawName, out var clean))
                {
                    return false;
                }

                sanitizedOriginalFileName = clean;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string ResolveDisplayOriginalFileName(string? validationNotes, string fallbackTitle)
        {
            if (TryExtractOriginalFileName(validationNotes, out var name))
            {
                return name;
            }

            return $"{fallbackTitle}.bin";
        }

        public static bool IsValidSha256Hex(string? sha)
        {
            if (string.IsNullOrWhiteSpace(sha))
            {
                return false;
            }

            var trimmed = sha.Trim();
            if (trimmed.Length != 64)
            {
                return false;
            }

            var allZero = true;
            foreach (var c in trimmed)
            {
                var isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex)
                {
                    return false;
                }

                if (c != '0')
                {
                    allZero = false;
                }
            }

            return !allZero;
        }

        public static bool HasValidFileSignature(byte[] rawBytes, string extension, string fileName, out string? failureReason)
        {
            if (rawBytes == null || rawBytes.Length == 0)
            {
                failureReason = $"تم استبعاد محتوى الملف '{fileName}' لأن المحتوى المخزن فارغ (0 بايت).";
                return false;
            }

            var ext = (extension ?? string.Empty).Trim().ToLowerInvariant();
            if (ext == ".pdf")
            {
                if (rawBytes.Length < 4 || rawBytes[0] != 0x25 || rawBytes[1] != 0x50 || rawBytes[2] != 0x44 || rawBytes[3] != 0x46)
                {
                    failureReason = $"تم رفض استخراج محتوى الملف '{fileName}' لأن البصمة الرقمية الفعلية (Magic Bytes) لا تطابق صيغة PDF.";
                    return false;
                }

                failureReason = null;
                return true;
            }

            if (ext == ".docx")
            {
                if (rawBytes.Length < 4 || rawBytes[0] != 0x50 || rawBytes[1] != 0x4B || rawBytes[2] != 0x03 || rawBytes[3] != 0x04)
                {
                    failureReason = $"تم رفض استخراج محتوى الملف '{fileName}' لأن البصمة الرقمية الفعلية (Magic Bytes) لا تطابق صيغة DOCX.";
                    return false;
                }

                failureReason = null;
                return true;
            }

            if (ext == ".txt")
            {
                var hasZipHeader = rawBytes.Length >= 4 && rawBytes[0] == 0x50 && rawBytes[1] == 0x4B && rawBytes[2] == 0x03 && rawBytes[3] == 0x04;
                var hasNullByte = Array.IndexOf(rawBytes, (byte)0) >= 0;
                if (hasZipHeader || hasNullByte)
                {
                    failureReason = $"تم رفض استخراج محتوى الملف النصي '{fileName}' لاحتوائه على بيانات ثنائية أو أرشيفية.";
                    return false;
                }

                failureReason = null;
                return true;
            }

            failureReason = $"التنسيق '{ext}' غير قابل للاستخراج النصي الآلي.";
            return false;
        }

        private static bool TryValidateOptionalMetadataDigest(
            JsonElement root,
            string propertyName,
            string expectedSha,
            bool hasValidExpectedSha,
            string originalFileName,
            out string? failureReason)
        {
            failureReason = null;
            if (!root.TryGetProperty(propertyName, out var prop))
            {
                return true;
            }

            if (prop.ValueKind != JsonValueKind.String)
            {
                failureReason = $"تم استبعاد محتوى الملف '{originalFileName}' لأن حقل البصمة الرقمية '{propertyName}' داخل البيانات الوصفية ليس قيمة نصية صالحة.";
                return false;
            }

            var rawDigest = prop.GetString();
            if (string.IsNullOrWhiteSpace(rawDigest) || !IsValidSha256Hex(rawDigest))
            {
                failureReason = $"تم استبعاد محتوى الملف '{originalFileName}' لأن قيمة البصمة الرقمية في حقل '{propertyName}' داخل البيانات الوصفية فارغة أو غير صالحة بصيغة SHA-256.";
                return false;
            }

            var normalizedDigest = rawDigest.Trim();
            if (!hasValidExpectedSha || !string.Equals(normalizedDigest, expectedSha, StringComparison.OrdinalIgnoreCase))
            {
                failureReason = $"تم استبعاد محتوى الملف '{originalFileName}' بسبب تضارب بصمة SHA-256 المسجلة في حقل '{propertyName}' داخل البيانات الوصفية مع بصمة النسخة المحفوظة.";
                return false;
            }

            return true;
        }

        private static string? TryReadStringProperty(JsonElement root, string propertyName)
        {
            if (root.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                return prop.GetString();
            }

            return null;
        }

        private static bool TrySanitizeFileName(string? rawName, out string sanitizedFileName)
        {
            sanitizedFileName = string.Empty;
            if (string.IsNullOrWhiteSpace(rawName) || rawName.IndexOf('\0') >= 0)
            {
                return false;
            }

            var trimmed = rawName.Trim();
            if (trimmed.Contains("..", StringComparison.Ordinal))
            {
                return false;
            }

            var fileNameOnly = Path.GetFileName(trimmed).Trim();
            if (string.IsNullOrWhiteSpace(fileNameOnly) || fileNameOnly.Contains("..", StringComparison.Ordinal))
            {
                return false;
            }

            var invalidChars = Path.GetInvalidFileNameChars();
            var safeChars = fileNameOnly.Where(c => !invalidChars.Contains(c)).ToArray();
            var candidate = new string(safeChars).Trim();
            if (string.IsNullOrWhiteSpace(candidate) || candidate.Contains("..", StringComparison.Ordinal))
            {
                return false;
            }

            sanitizedFileName = candidate;
            return true;
        }

        private static string SanitizeDisplayNameOrFallback(string? rawName, string fallback)
        {
            return TrySanitizeFileName(rawName, out var safe) ? safe : fallback;
        }
    }
}
