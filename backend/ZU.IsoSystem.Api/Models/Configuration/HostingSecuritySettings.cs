using System;

namespace ZU.IsoSystem.Api.Models.Configuration
{
    public sealed class CorsSettings
    {
        public string[] AllowedOrigins { get; set; } = Array.Empty<string>();
    }

    public sealed class ForwardedHeadersSecuritySettings
    {
        /// <summary>
        /// Explicitly trusted reverse proxy IP addresses (e.g., 127.0.0.1, ::1, or internal proxy IP).
        /// Untrusted/external X-Forwarded-* headers from unlisted sources are rejected.
        /// </summary>
        public string[] KnownProxies { get; set; } = Array.Empty<string>();

        /// <summary>
        /// Explicitly trusted reverse proxy CIDR networks (e.g., 10.0.0.0/24).
        /// </summary>
        public string[] KnownNetworks { get; set; } = Array.Empty<string>();

        public int ForwardLimit { get; set; } = 1;
    }

    public sealed class HostingSecuritySettings
    {
        public bool EnforceHttpsRedirection { get; set; } = false;

        public int? HttpsPort { get; set; } = 443;

        public ForwardedHeadersSecuritySettings ForwardedHeaders { get; set; } = new();
    }
}

