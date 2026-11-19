namespace ZU.IsoSystem.Api.Models.Configuration
{
    /// <summary>
    /// Models the pending HTTP authentication integration boundary between ZU-ISO-System
    /// and the external university security scanner service.
    ///
    /// Current state: The university authentication protocol (dedicated IdP/JWKS issuer, mTLS,
    /// or signed service-principal contract) has NOT yet been provided and is NOT registered in
    /// ASP.NET Core authentication (<see cref="RequiredUniversityAuthenticationScheme"/>).
    /// Setting <see cref="UniversityScannerHttpAuthConfigured"/>, <see cref="TrustedScannerIssuer"/>,
    /// or <see cref="TrustedScannerAudience"/> alone NEVER authorizes or enables the scanner endpoint;
    /// the dedicated <see cref="RequiredUniversityAuthenticationScheme"/> scheme must actually be
    /// registered and successfully authenticate the HTTP request.
    /// </summary>
    public class UniversityScannerHttpIntegrationSettings
    {
        public const string PendingContractStatus = "PENDING_UNIVERSITY_INTEGRATION_CONTRACT";
        public const string RequiredUniversityAuthenticationScheme = "UniversityScannerAuth";

        public bool UniversityScannerHttpAuthConfigured { get; set; } = false;

        public string ContractStatus { get; set; } = PendingContractStatus;

        public string? TrustedScannerIssuer { get; set; }

        public string? TrustedScannerAudience { get; set; }
    }
}
