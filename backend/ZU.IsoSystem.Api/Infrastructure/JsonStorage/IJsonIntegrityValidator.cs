using System.Collections.Generic;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public sealed class JsonIntegrityReport
    {
        public bool IsValid => Errors.Count == 0;
        public List<string> Errors { get; } = new();
        public int TotalCollectionsChecked { get; set; }
        public int TotalRecordsChecked { get; set; }
    }

    public interface IJsonIntegrityValidator
    {
        /// <summary>
        /// Validates proposed state against all structural, referential, uniqueness, enum, date,
        /// and domain immutability/trigger constraints relative to the committed previousState.
        /// Throws JsonStorageConstraintException (or JsonStorageException) on any violation.
        /// </summary>
        void ValidateCommit(JsonIsoStateSnapshot? previousState, JsonIsoStateSnapshot proposedState);

        /// <summary>
        /// Runs non-throwing inspection of structural and referential integrity across all collections.
        /// </summary>
        JsonIntegrityReport InspectIntegrity(JsonIsoStateSnapshot state);
    }
}

