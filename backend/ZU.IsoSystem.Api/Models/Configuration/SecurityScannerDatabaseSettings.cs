namespace ZU.IsoSystem.Api.Models.Configuration
{
    /// <summary>
    /// Dedicated database connection settings for the authoritative security scanner role
    /// bound to <c>zu_iso_scanner_service</c>. Must never share credentials with the ordinary
    /// application connection (<c>IsoDatabase</c>).
    /// </summary>
    public class SecurityScannerDatabaseSettings
    {
        public string ConnectionString { get; set; } = string.Empty;

        /// <summary>
        /// Ordinary application database connection string, used solely to enforce
        /// credential/username separation at runtime (never opened by the scanner gateway).
        /// </summary>
        public string OrdinaryApplicationConnectionString { get; set; } = string.Empty;

        public string RequiredCapabilityRole { get; set; } = "zu_iso_scanner_service";

        public int CommandTimeoutSeconds { get; set; } = 30;
    }
}
