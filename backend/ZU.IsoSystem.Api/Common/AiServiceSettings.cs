namespace ZU.IsoSystem.Api.Common
{
    public class AiServiceSettings
    {
        public string BaseUrl { get; set; } = string.Empty;
        public string ServiceToken { get; set; } = string.Empty;
        public int ConnectTimeoutSeconds { get; set; } = 5;
        public int HealthTimeoutSeconds { get; set; } = 5;
        public int TimeoutSeconds { get; set; } = 90;
        public int MaxRetries { get; set; } = 1;
        public int RetryBaseDelayMs { get; set; } = 250;
        public int CircuitBreakerFailureThreshold { get; set; } = 3;
        public int CircuitBreakerOpenSeconds { get; set; } = 30;
        public int MaxEvidencePayloadBytes { get; set; } = 15728640;
        public int MaxCumulativeEvidenceBytes { get; set; } = 31457280;
        public bool Enabled { get; set; } = false;
    }

    public class V1WorkspaceSettings
    {
        public string StorageRootPath { get; set; } = "App_Data/v1_workspace";
    }
}

