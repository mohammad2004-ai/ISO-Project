namespace ZU.IsoSystem.Api.Models.Configuration
{
    /// <summary>
    /// Centrally controlled institutional academic cycle and provenance policy for formal internal audits.
    /// Fail-closed: if ActiveAcademicCycle is missing, blank, historical (2025/2026), or malformed,
    /// formal authorization, report finalization, and closure are rejected.
    /// </summary>
    public sealed class InstitutionalAuthorizationSettings
    {
        public string ActiveAcademicCycle { get; set; } = "2026/2027";
    }
}

