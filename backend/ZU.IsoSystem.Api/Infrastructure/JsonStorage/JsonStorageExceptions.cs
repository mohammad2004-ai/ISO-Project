using System;
using Microsoft.EntityFrameworkCore;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public class JsonStorageException : Exception
    {
        public string ErrorCode { get; }

        public JsonStorageException(string errorCode, string message, Exception? innerException = null)
            : base(message, innerException)
        {
            ErrorCode = errorCode;
        }
    }

    public sealed class JsonStorageCorruptionException : JsonStorageException
    {
        public string FilePath { get; }

        public JsonStorageCorruptionException(string filePath, string message, Exception? innerException = null)
            : base("JSON_STORAGE_CORRUPTED", message, innerException)
        {
            FilePath = filePath;
        }
    }

    public sealed class JsonSchemaVersionMismatchException : JsonStorageException
    {
        public string ExpectedVersion { get; }
        public string ActualVersion { get; }

        public JsonSchemaVersionMismatchException(string expectedVersion, string actualVersion, string message)
            : base("JSON_SCHEMA_VERSION_MISMATCH", message)
        {
            ExpectedVersion = expectedVersion;
            ActualVersion = actualVersion;
        }
    }

    public sealed class JsonConcurrencyException : JsonStorageException
    {
        public JsonConcurrencyException(string message, Exception? innerException = null)
            : base("JSON_CONCURRENCY_CONFLICT", message, innerException)
        {
        }
    }

    /// <summary>
    /// Constraint/trigger/FK violation thrown by the JSON Integrity Validator.
    /// Inherits DbUpdateException and exposes SqlState &amp; ConstraintName so domain
    /// services (such as CapService) and error mappers behave identically to relational constraints.
    /// </summary>
    public sealed class JsonStorageConstraintException : DbUpdateException
    {
        public string SqlState { get; }
        public string? ConstraintName { get; }
        public string ErrorCode { get; }

        public JsonStorageConstraintException(
            string sqlState,
            string errorCode,
            string message,
            string? constraintName = null,
            Exception? innerException = null)
            : base(message, innerException)
        {
            SqlState = sqlState;
            ErrorCode = errorCode;
            ConstraintName = constraintName;
        }
    }

    public sealed class JsonStartupIntegrityException : JsonStorageException
    {
        public System.Collections.Generic.IReadOnlyList<string> Errors { get; }

        public JsonStartupIntegrityException(System.Collections.Generic.IReadOnlyList<string> errors)
            : base(
                "STARTUP_INTEGRITY_FAILED",
                $"Native JSON startup integrity validation failed with {errors.Count} error(s): {string.Join(" | ", errors)}")
        {
            Errors = errors;
        }
    }
}

