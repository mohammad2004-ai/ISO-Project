using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class JsonCollectionEnvelope<T>
    {
        public string SchemaVersion { get; set; } = JsonStorageOptions.DefaultSchemaVersion;
        public string CollectionName { get; set; } = string.Empty;
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
        public int RecordCount { get; set; }
        public string RecordsSha256 { get; set; } = string.Empty;
        public List<T> Records { get; set; } = new();
    }

    public static class JsonEntitySerializer
    {
        private static readonly HashSet<Type> EntityTypes = BuildEntityTypeSet();

        public static readonly JsonSerializerOptions SerializerOptions = CreateOptions();

        private static HashSet<Type> BuildEntityTypeSet()
        {
            var set = new HashSet<Type>();
            foreach (var (_, t) in JsonCollectionNames.All)
            {
                set.Add(t);
            }
            return set;
        }

        private static JsonSerializerOptions CreateOptions()
        {
            var resolver = new DefaultJsonTypeInfoResolver();
            resolver.Modifiers.Add(StripEntityNavigationsModifier);

            var options = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                PropertyNameCaseInsensitive = true,
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                TypeInfoResolver = resolver,
                DefaultIgnoreCondition = JsonIgnoreCondition.Never
            };
            options.Converters.Add(new UtcIso8601DateTimeConverter());
            options.Converters.Add(new UtcIso8601NullableDateTimeConverter());
            options.Converters.Add(new JsonStringEnumConverter());
            return options;
        }

        private static void StripEntityNavigationsModifier(JsonTypeInfo typeInfo)
        {
            if (typeInfo.Kind != JsonTypeInfoKind.Object || !EntityTypes.Contains(typeInfo.Type))
            {
                return;
            }

            foreach (var prop in typeInfo.Properties)
            {
                var pt = prop.PropertyType;
                if (EntityTypes.Contains(pt))
                {
                    prop.ShouldSerialize = (_, _) => false;
                    continue;
                }

                if (pt != typeof(string) && typeof(IEnumerable).IsAssignableFrom(pt))
                {
                    var elemType = pt.IsGenericType ? pt.GetGenericArguments()[0] : null;
                    if (elemType != null && EntityTypes.Contains(elemType))
                    {
                        prop.ShouldSerialize = (_, _) => false;
                    }
                }
            }
        }

        public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, SerializerOptions);

        public static T Deserialize<T>(string json, string sourcePathForErrors)
        {
            try
            {
                var result = JsonSerializer.Deserialize<T>(json, SerializerOptions);
                if (result == null)
                {
                    throw new JsonStorageCorruptionException(
                        sourcePathForErrors,
                        $"JSON file '{sourcePathForErrors}' deserialized to null.");
                }
                return result;
            }
            catch (JsonException ex)
            {
                throw new JsonStorageCorruptionException(
                    sourcePathForErrors,
                    $"JSON file '{sourcePathForErrors}' is malformed or corrupted: {ex.Message}",
                    ex);
            }
        }

        public static byte[] SerializeEnvelopeBytes<T>(string collectionName, IReadOnlyList<T> records, string schemaVersion)
        {
            var recordsList = records as List<T> ?? new List<T>(records);
            var recordsBytes = JsonSerializer.SerializeToUtf8Bytes(recordsList, SerializerOptions);
            var recordsSha = ComputeSha256Hex(recordsBytes);

            var envelope = new JsonCollectionEnvelope<T>
            {
                SchemaVersion = schemaVersion,
                CollectionName = collectionName,
                UpdatedAtUtc = DateTime.UtcNow,
                RecordCount = recordsList.Count,
                RecordsSha256 = recordsSha,
                Records = recordsList
            };

            return JsonSerializer.SerializeToUtf8Bytes(envelope, SerializerOptions);
        }

        public static byte[] SerializeObjectBytes<T>(T value)
            => JsonSerializer.SerializeToUtf8Bytes(value, SerializerOptions);

        public static string ComputeSha256Hex(byte[] bytes)
            => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        public static (List<T> Records, string SchemaVersion, string Sha256) ParseAndValidateEnvelope<T>(
            string rawJson,
            string filePath,
            string expectedSchemaVersion,
            string expectedCollectionName)
        {
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                throw new JsonStorageCorruptionException(filePath, $"Collection file '{filePath}' is empty.");
            }

            JsonCollectionEnvelope<T>? envelope;
            try
            {
                envelope = JsonSerializer.Deserialize<JsonCollectionEnvelope<T>>(rawJson, SerializerOptions);
            }
            catch (JsonException ex)
            {
                throw new JsonStorageCorruptionException(
                    filePath,
                    $"Collection file '{filePath}' contains invalid JSON: {ex.Message}",
                    ex);
            }

            if (envelope == null || envelope.Records == null)
            {
                throw new JsonStorageCorruptionException(
                    filePath,
                    $"Collection file '{filePath}' is missing a valid records envelope.");
            }

            if (!string.Equals(envelope.SchemaVersion, expectedSchemaVersion, StringComparison.Ordinal))
            {
                throw new JsonSchemaVersionMismatchException(
                    expectedSchemaVersion,
                    envelope.SchemaVersion ?? "<missing>",
                    $"Collection '{expectedCollectionName}' schema version mismatch: expected '{expectedSchemaVersion}', found '{envelope.SchemaVersion}'.");
            }

            if (!string.Equals(envelope.CollectionName, expectedCollectionName, StringComparison.OrdinalIgnoreCase))
            {
                throw new JsonStorageCorruptionException(
                    filePath,
                    $"Collection name mismatch in '{filePath}': expected '{expectedCollectionName}', found '{envelope.CollectionName}'.");
            }

            if (envelope.RecordCount != envelope.Records.Count)
            {
                throw new JsonStorageCorruptionException(
                    filePath,
                    $"Record count mismatch in '{filePath}': header reports {envelope.RecordCount}, actual {envelope.Records.Count}.");
            }

            return (envelope.Records, envelope.SchemaVersion, envelope.RecordsSha256);
        }

        public static async Task WriteAtomicAsync(
            string targetPath,
            byte[] utf8Bytes,
            string? opToken = null,
            bool simulateDiskFailure = false,
            CancellationToken cancellationToken = default)
        {
            var dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var token = string.IsNullOrWhiteSpace(opToken) ? Guid.NewGuid().ToString("N")[..12] : opToken;
            var tmpPath = $"{targetPath}.{token}.tmp";
            var expectedSha = ComputeSha256Hex(utf8Bytes);

            try
            {
                // 1 & 2. Write to temporary file on same volume
                await using (var fs = new FileStream(
                    tmpPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 65536,
                    useAsync: true))
                {
                    if (simulateDiskFailure)
                    {
                        var partialLen = Math.Min(utf8Bytes.Length, Math.Max(1, utf8Bytes.Length / 2));
                        await fs.WriteAsync(utf8Bytes.AsMemory(0, partialLen), cancellationToken);
                        await fs.FlushAsync(cancellationToken);
                        throw new IOException($"Simulated disk write failure while writing '{targetPath}'.");
                    }

                    await fs.WriteAsync(utf8Bytes, cancellationToken);
                    // 3. Flush buffered data to disk
                    await fs.FlushAsync(cancellationToken);
                    fs.Flush(flushToDisk: true);
                }

                // 4. Validate written JSON and SHA-256 on disk before replacing committed file
                var verifyBytes = await File.ReadAllBytesAsync(tmpPath, cancellationToken);
                var actualSha = ComputeSha256Hex(verifyBytes);
                if (!string.Equals(expectedSha, actualSha, StringComparison.Ordinal))
                {
                    throw new IOException($"Temporary JSON file checksum verification failed for '{tmpPath}'.");
                }

                using (JsonDocument.Parse(verifyBytes))
                {
                    // Valid JSON syntax verified
                }

                // 5. Atomically replace destination file
                File.Move(tmpPath, targetPath, overwrite: true);
            }
            catch
            {
                // Keep committed file untouched and remove failed temporary artifact
                TryDeleteTempFile(tmpPath);
                throw;
            }
        }

        public static void TryDeleteTempFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        private sealed class UtcIso8601DateTimeConverter : JsonConverter<DateTime>
        {
            public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                var raw = reader.GetString();
                if (string.IsNullOrWhiteSpace(raw))
                {
                    return DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);
                }
                if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dto))
                {
                    return dto.UtcDateTime;
                }
                return DateTime.SpecifyKind(DateTime.Parse(raw, CultureInfo.InvariantCulture), DateTimeKind.Utc);
            }

            public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
            {
                var utc = value.Kind == DateTimeKind.Utc
                    ? value
                    : value.Kind == DateTimeKind.Local
                        ? value.ToUniversalTime()
                        : DateTime.SpecifyKind(value, DateTimeKind.Utc);
                writer.WriteStringValue(utc.ToString("O", CultureInfo.InvariantCulture));
            }
        }

        private sealed class UtcIso8601NullableDateTimeConverter : JsonConverter<DateTime?>
        {
            public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                if (reader.TokenType == JsonTokenType.Null)
                {
                    return null;
                }
                var raw = reader.GetString();
                if (string.IsNullOrWhiteSpace(raw))
                {
                    return null;
                }
                if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dto))
                {
                    return dto.UtcDateTime;
                }
                return DateTime.SpecifyKind(DateTime.Parse(raw, CultureInfo.InvariantCulture), DateTimeKind.Utc);
            }

            public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
            {
                if (!value.HasValue)
                {
                    writer.WriteNullValue();
                    return;
                }
                var utc = value.Value.Kind == DateTimeKind.Utc
                    ? value.Value
                    : value.Value.Kind == DateTimeKind.Local
                        ? value.Value.ToUniversalTime()
                        : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc);
                writer.WriteStringValue(utc.ToString("O", CultureInfo.InvariantCulture));
            }
        }
    }
}

