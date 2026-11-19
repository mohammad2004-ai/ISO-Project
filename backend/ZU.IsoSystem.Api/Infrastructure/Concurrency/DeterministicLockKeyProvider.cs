using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ZU.IsoSystem.Api.Infrastructure.Concurrency
{
    /// <summary>
    /// Provides deterministic, cross-process collision-resistant lock keys for PostgreSQL advisory locks
    /// and in-memory concurrency coordinators.
    /// NEVER uses Guid.GetHashCode() or string.GetHashCode() which are randomized per .NET process.
    /// </summary>
    public static class DeterministicLockKeyProvider
    {
        public const int NamespaceCapFinding = 0x1001_0001;
        public const int NamespaceEvidenceDocument = 0x1002_0001;
        public const int NamespaceEvidenceVersion = 0x1002_0002;
        public const int NamespaceAuditWorkflow = 0x1003_0001;
        public const int NamespaceQualityOfficerUnit = 0x1004_0001;

        /// <summary>
        /// Derives a deterministic 64-bit signed integer key from a namespace and a Guid entity identifier
        /// using SHA-256 (first 8 bytes in big-endian order).
        /// Canonical 20-byte input layout (shared identically between C# and PostgreSQL):
        ///   - Bytes 0..3:  32-bit signed lockNamespace in big-endian (network) byte order.
        ///   - Bytes 4..19: 16-byte RFC 4122 big-endian UUID binary representation.
        /// Suitable for PostgreSQL pg_advisory_xact_lock(bigint).
        /// </summary>
        public static long DeriveInt64LockKey(int lockNamespace, Guid entityId)
        {
            if (entityId == Guid.Empty)
            {
                throw new ArgumentException("Lock target entity identifier cannot be Guid.Empty.", nameof(entityId));
            }

            Span<byte> input = stackalloc byte[20];
            WriteCanonicalInputBytes(lockNamespace, entityId, input);

            Span<byte> hash = stackalloc byte[32];
            SHA256.HashData(input, hash);

            return BinaryPrimitives.ReadInt64BigEndian(hash.Slice(0, 8));
        }

        /// <summary>
        /// Writes the canonical 20-byte pre-hash input buffer (4-byte big-endian namespace + 16-byte RFC 4122 big-endian UUID).
        /// </summary>
        public static void WriteCanonicalInputBytes(int lockNamespace, Guid entityId, Span<byte> destination)
        {
            if (destination.Length < 20)
            {
                throw new ArgumentException("Destination buffer must be at least 20 bytes.", nameof(destination));
            }

            BinaryPrimitives.WriteInt32BigEndian(destination.Slice(0, 4), lockNamespace);
            entityId.TryWriteBytes(destination.Slice(4, 16), bigEndian: true, out _);
        }

        /// <summary>
        /// Derives a deterministic 32-bit signed integer key from a Guid entity identifier
        /// using SHA-256 (first 4 bytes in big-endian order).
        /// Suitable for PostgreSQL pg_advisory_xact_lock(int, int) where the first argument is lockNamespace.
        /// </summary>
        public static int DeriveInt32ObjectKey(Guid entityId)
        {
            if (entityId == Guid.Empty)
            {
                throw new ArgumentException("Lock target entity identifier cannot be Guid.Empty.", nameof(entityId));
            }

            Span<byte> input = stackalloc byte[16];
            entityId.TryWriteBytes(input, bigEndian: true, out _);

            Span<byte> hash = stackalloc byte[32];
            SHA256.HashData(input, hash);

            return BinaryPrimitives.ReadInt32BigEndian(hash.Slice(0, 4));
        }

        /// <summary>
        /// Derives a deterministic 64-bit signed integer key from a namespace and an arbitrary string key
        /// (such as an idempotency key).
        /// </summary>
        public static long DeriveStringLockKey(int lockNamespace, string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException("Lock key string cannot be null or whitespace.", nameof(key));
            }

            var normalized = key.Trim();
            var keyBytes = Encoding.UTF8.GetBytes(normalized);
            var buffer = new byte[4 + keyBytes.Length];
            BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(0, 4), lockNamespace);
            Buffer.BlockCopy(keyBytes, 0, buffer, 4, keyBytes.Length);

            Span<byte> hash = stackalloc byte[32];
            SHA256.HashData(buffer, hash);

            return BinaryPrimitives.ReadInt64BigEndian(hash.Slice(0, 8));
        }

        /// <summary>
        /// Orders two Guids deterministically in canonical ascending byte/value order to prevent deadlocks
        /// when acquiring multiple locks (e.g., oldVersionId and newVersionId during supersession).
        /// </summary>
        public static (Guid First, Guid Second) OrderPairDeterministically(Guid idA, Guid idB)
        {
            return idA.CompareTo(idB) <= 0 ? (idA, idB) : (idB, idA);
        }
    }
}

