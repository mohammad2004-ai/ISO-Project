using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Controllers;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Services.Validation;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("JwtConfigurationCollection")]
    public class Dev101ProductionHardeningTests
    {
        private const string TestSigningSecret = "Dev101_ProductionHardening_SigningKey_AtLeast32Bytes_2026!";

        private static string CreateSignedJwt(string roleName, string employeeNumber = "41082")
        {
            var creds = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSigningSecret)),
                SecurityAlgorithms.HmacSha256);

            var claims = new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, "22222222-2222-2222-2222-222222222222"),
                new Claim("user_id", "22222222-2222-2222-2222-222222222222"),
                new Claim(ClaimTypes.Role, roleName),
                new Claim("employee_number", employeeNumber)
            };

            var token = new JwtSecurityToken(
                issuer: "ZU-ISO-System",
                audience: "ZU-ISO-System-Clients",
                claims: claims,
                notBefore: DateTime.UtcNow.AddMinutes(-1),
                expires: DateTime.UtcNow.AddMinutes(15),
                signingCredentials: creds);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        private static WebApplicationFactory<Program> CreateOfflineEnvironmentFactory(
            string environmentName,
            IDictionary<string, string?>? overrides = null)
        {
            return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(environmentName);
                builder.UseSetting("JwtSettings:SecretKey", TestSigningSecret);
                builder.UseSetting("ISO_DATABASE_CONNECTION_STRING", string.Empty);
                // Fast-fail unused loopback port; never connects to any live database.
                builder.UseSetting(
                    "ConnectionStrings:IsoDatabase",
                    "Host=127.0.0.1;Port=59997;Database=offline_test_db;Username=offline_user;Password=offline_pass;Ssl Mode=Require;Timeout=1;");

                if (overrides != null)
                {
                    foreach (var kv in overrides)
                    {
                        builder.UseSetting(kv.Key, kv.Value);
                    }
                }
            });
        }

        [Fact]
        public void AiServiceSettings_And_AppsettingsJson_DefaultToDisabledWithoutEndpoint()
        {
            var codeDefaults = new AiServiceSettings();
            Assert.False(codeDefaults.Enabled);
            Assert.True(string.IsNullOrWhiteSpace(codeDefaults.BaseUrl));

            var apiDir = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "ZU.IsoSystem.Api"));
            var cfg = new ConfigurationBuilder()
                .SetBasePath(apiDir)
                .AddJsonFile("appsettings.json", optional: false)
                .AddJsonFile("appsettings.Production.json", optional: false)
                .Build();

            var boundAi = cfg.GetSection("AiServiceSettings").Get<AiServiceSettings>();
            Assert.NotNull(boundAi);
            Assert.False(boundAi!.Enabled);
            Assert.True(string.IsNullOrWhiteSpace(boundAi.BaseUrl));

            var allowedHosts = cfg["AllowedHosts"];
            Assert.NotEqual("*", allowedHosts);
            Assert.Equal("iso.zu.edu.jo", allowedHosts);
        }

        [Fact]
        public async Task AiAdvisoryService_WhenDisabledByDefault_ReportsDisabledAndNeverThrows()
        {
            var settings = new AiServiceSettings();
            Assert.False(settings.Enabled);

            var http = new HttpClient();
            var client = new AiAnalysisClient(http, Options.Create(settings), NullLogger<AiAnalysisClient>.Instance);
            var health = await client.GetHealthAsync();

            Assert.False(health.Enabled);
            Assert.False(health.IsOnline);
            Assert.Equal("DISABLED", health.OperationalState);
        }

        [Fact]
        public async Task HealthController_DistinguishesLivenessFromReadiness_AndNeverLeaksExceptions()
        {
            using var factory = CreateOfflineEnvironmentFactory("Production", new Dictionary<string, string?>
            {
                ["HostingSecurity:EnforceHttpsRedirection"] = "false",
                ["AllowedHosts"] = "iso.zu.edu.jo;localhost"
            });

            var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://iso.zu.edu.jo")
            });

            // 1. Public liveness stays 200 OK even when database is disconnected
            var liveResp = await client.GetAsync("/api/v1/health/live");
            Assert.Equal(HttpStatusCode.OK, liveResp.StatusCode);
            var liveJson = await liveResp.Content.ReadAsStringAsync();
            Assert.Contains("\"status\":\"Healthy\"", liveJson);
            Assert.Contains("\"check\":\"liveness\"", liveJson);

            // 2. Public readiness returns 503 Degraded without raw exceptions, stack traces, or credentials
            var readyResp = await client.GetAsync("/api/v1/health");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, readyResp.StatusCode);
            var readyBody = await readyResp.Content.ReadAsStringAsync();
            Assert.Contains("\"status\":\"Degraded\"", readyBody);
            Assert.Contains("\"database\":\"Disconnected\"", readyBody);
            Assert.DoesNotContain("Exception", readyBody, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("offline_pass", readyBody, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("59997", readyBody, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\"error\"", readyBody, StringComparison.OrdinalIgnoreCase);

            var readyExplicitResp = await client.GetAsync("/api/v1/health/ready");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, readyExplicitResp.StatusCode);

            // 3. Detailed health restricted strictly to ROLE_QUALITY_MANAGER
            var unauthDetails = await client.GetAsync("/api/v1/health/details");
            Assert.Equal(HttpStatusCode.Unauthorized, unauthDetails.StatusCode);

            var nonQmReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/health/details");
            nonQmReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateSignedJwt("ROLE_LEAD_AUDITOR", "42015"));
            var nonQmDetails = await client.SendAsync(nonQmReq);
            Assert.Equal(HttpStatusCode.Forbidden, nonQmDetails.StatusCode);

            var qmReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/health/details");
            qmReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateSignedJwt("ROLE_QUALITY_MANAGER", "41082"));
            var qmDetails = await client.SendAsync(qmReq);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, qmDetails.StatusCode);

            using var doc = JsonDocument.Parse(await qmDetails.Content.ReadAsStringAsync());
            Assert.Equal("Degraded", doc.RootElement.GetProperty("status").GetString());
            Assert.Equal("Production", doc.RootElement.GetProperty("environment").GetString());
            Assert.False(doc.RootElement.GetProperty("aiEnabled").GetBoolean());
            Assert.Equal("PENDING_UNIVERSITY_INTEGRATION_CONTRACT", doc.RootElement.GetProperty("scannerContractStatus").GetString());
            Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("failureCategory").GetString()));
        }

        [Fact]
        public async Task ProductionEnvironment_DisablesDevCorsOrigins_EnforcesAllowedHosts_AndValidatesHmacJwtWithHttpsMetadata()
        {
            using var factory = CreateOfflineEnvironmentFactory("Production", new Dictionary<string, string?>
            {
                ["HostingSecurity:EnforceHttpsRedirection"] = "true"
            });

            // Configure HTTPS client matching iso.zu.edu.jo
            var httpsClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://iso.zu.edu.jo")
            });

            // 1. Development origin must NOT receive Access-Control-Allow-Origin in Production
            var corsReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/health/live");
            corsReq.Headers.Add("Origin", "http://localhost:5173");
            var corsResp = await httpsClient.SendAsync(corsReq);
            Assert.Equal(HttpStatusCode.OK, corsResp.StatusCode);
            Assert.False(corsResp.Headers.Contains("Access-Control-Allow-Origin"));

            // 2. Spoofed Host header is rejected by AllowedHosts (iso.zu.edu.jo only)
            var badHostReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/health/live");
            badHostReq.Headers.Host = "evil.attacker.example";
            var badHostResp = await httpsClient.SendAsync(badHostReq);
            Assert.Equal(HttpStatusCode.BadRequest, badHostResp.StatusCode);

            // 3. RequireHttpsMetadata = true in Production preserves HMAC-SHA256 JWT validation & sets HSTS
            Assert.True(httpsClient.DefaultRequestHeaders != null);
            using (var scope = factory.Services.CreateScope())
            {
                var jwtOpts = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
                    .Get(JwtBearerDefaults.AuthenticationScheme);
                Assert.True(jwtOpts.RequireHttpsMetadata);

                var fwdOpts = scope.ServiceProvider.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
                Assert.Contains(IPAddress.Loopback, fwdOpts.KnownProxies);
                Assert.Contains(IPAddress.IPv6Loopback, fwdOpts.KnownProxies);
            }

            var authReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/health/details");
            authReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateSignedJwt("ROLE_QUALITY_MANAGER"));
            var authResp = await httpsClient.SendAsync(authReq);
            // Fails with 503 only because offline DB is intentionally unreachable; authentication passed (not 401/403).
            Assert.Equal(HttpStatusCode.ServiceUnavailable, authResp.StatusCode);
            Assert.True(authResp.Headers.Contains("Strict-Transport-Security"));

            // 4. Plaintext HTTP without trusted proxy X-Forwarded-Proto=https redirects to HTTPS
            var plainHttpClient = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("http://iso.zu.edu.jo")
            });
            var redirectResp = await plainHttpClient.GetAsync("/api/v1/health/live");
            Assert.Equal(HttpStatusCode.PermanentRedirect, redirectResp.StatusCode);
            Assert.StartsWith("https://iso.zu.edu.jo/", redirectResp.Headers.Location?.ToString());

            // 5. Untrusted remote IP cannot spoof X-Forwarded-Proto / X-Forwarded-Host;
            //    trusted KnownProxy (127.0.0.1) honors X-Forwarded-Proto=https while still ignoring X-Forwarded-Host.
            var spoofCtx = await factory.Server.SendAsync(ctx =>
            {
                ctx.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.50");
                ctx.Request.Scheme = "http";
                ctx.Request.Host = new HostString("iso.zu.edu.jo");
                ctx.Request.Method = HttpMethods.Get;
                ctx.Request.Path = "/api/v1/health/live";
                ctx.Request.Headers["X-Forwarded-Proto"] = "https";
                ctx.Request.Headers["X-Forwarded-Host"] = "evil.spoof.example";
            });
            Assert.Equal(StatusCodes.Status308PermanentRedirect, spoofCtx.Response.StatusCode);
            Assert.Equal("http", spoofCtx.Request.Scheme);
            Assert.StartsWith("https://iso.zu.edu.jo/", spoofCtx.Response.Headers.Location.ToString());

            var trustedProxyCtx = await factory.Server.SendAsync(ctx =>
            {
                ctx.Connection.RemoteIpAddress = IPAddress.Loopback;
                ctx.Request.Scheme = "http";
                ctx.Request.Host = new HostString("iso.zu.edu.jo");
                ctx.Request.Method = HttpMethods.Get;
                ctx.Request.Path = "/api/v1/health/live";
                ctx.Request.Headers["X-Forwarded-Proto"] = "https";
                ctx.Request.Headers["X-Forwarded-Host"] = "evil.spoof.example";
            });
            Assert.Equal(StatusCodes.Status200OK, trustedProxyCtx.Response.StatusCode);
            Assert.Equal("https", trustedProxyCtx.Request.Scheme);
            Assert.Equal("iso.zu.edu.jo", trustedProxyCtx.Request.Host.Value);
        }

        [Fact]
        public void ProductionEnvironment_RejectsWildcardCorsConfiguration()
        {
            using var factory = CreateOfflineEnvironmentFactory("Production", new Dictionary<string, string?>
            {
                ["CorsSettings:AllowedOrigins:0"] = "*"
            });

            var ex = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
            Assert.Contains("Wildcard '*' CORS origin", ex.Message);
        }

        [Fact]
        public async Task DevelopmentEnvironment_AllowsConfiguredDevCorsOrigin_AndLeavesHttpsMetadataOff()
        {
            using var factory = CreateOfflineEnvironmentFactory("Development");
            var devClient = factory.CreateClient();

            var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/health/live");
            req.Headers.Add("Origin", "http://localhost:5173");
            var resp = await devClient.SendAsync(req);

            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.True(resp.Headers.TryGetValues("Access-Control-Allow-Origin", out var values));
            Assert.Contains("http://localhost:5173", values);

            using var scope = factory.Services.CreateScope();
            var jwtOpts = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
                .Get(JwtBearerDefaults.AuthenticationScheme);
            Assert.False(jwtOpts.RequireHttpsMetadata);
        }

        [Fact]
        public void ProductionEnvironment_FailsClosedOnUnsafeJsonStorageConfig_AndStartsCleanlyWithoutPostgreSqlConnection()
        {
            var prevDbEnv = Environment.GetEnvironmentVariable("ISO_DATABASE_CONNECTION_STRING");
            var tempProdRoot1 = Path.Combine(Path.GetTempPath(), $"zu_iso_prod_test1_{Guid.NewGuid():N}");
            var tempProdRoot2 = Path.Combine(Path.GetTempPath(), $"zu_iso_prod_test2_{Guid.NewGuid():N}");
            try
            {
                Environment.SetEnvironmentVariable("ISO_DATABASE_CONNECTION_STRING", null);

                // Case 1: JsonStorage:AllowMultiInstance=true MUST fail closed on startup
                using (var multiInstanceFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Production");
                    builder.UseSetting("JwtSettings:SecretKey", TestSigningSecret);
                    builder.UseSetting("JsonStorage:AllowMultiInstance", "true");
                    builder.UseSetting("JsonStorage:StorageRootPath", tempProdRoot1);
                }))
                {
                    var ex1 = Assert.Throws<InvalidOperationException>(() => multiInstanceFactory.CreateClient());
                    Assert.Contains("FATAL CONFIGURATION ERROR", ex1.Message);
                    Assert.Contains("AllowMultiInstance", ex1.Message, StringComparison.OrdinalIgnoreCase);
                }

                // Case 2: Unsupported JsonStorage:FormatVersion in Production MUST fail closed
                using (var badFormatFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Production");
                    builder.UseSetting("JwtSettings:SecretKey", TestSigningSecret);
                    builder.UseSetting("JsonStorage:AllowMultiInstance", "false");
                    builder.UseSetting("JsonStorage:FormatVersion", "UNSUPPORTED-V0");
                    builder.UseSetting("JsonStorage:StorageRootPath", tempProdRoot1);
                }))
                {
                    var ex2 = Assert.Throws<InvalidOperationException>(() => badFormatFactory.CreateClient());
                    Assert.Contains("FATAL CONFIGURATION ERROR", ex2.Message);
                    Assert.Contains("FormatVersion", ex2.Message, StringComparison.OrdinalIgnoreCase);
                }

                // Case 3: Blank JsonStorage:SchemaVersion MUST fail closed
                using (var blankSchemaFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Production");
                    builder.UseSetting("JwtSettings:SecretKey", TestSigningSecret);
                    builder.UseSetting("JsonStorage:AllowMultiInstance", "false");
                    builder.UseSetting("JsonStorage:SchemaVersion", "");
                    builder.UseSetting("JsonStorage:StorageRootPath", tempProdRoot1);
                }))
                {
                    var ex3 = Assert.Throws<InvalidOperationException>(() => blankSchemaFactory.CreateClient());
                    Assert.Contains("FATAL CONFIGURATION ERROR", ex3.Message);
                    Assert.Contains("SchemaVersion", ex3.Message, StringComparison.OrdinalIgnoreCase);
                }

                // Case 4: Valid Production JSON storage configuration starts cleanly with zero PostgreSQL connection string
                using (var validProdFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Production");
                    builder.UseSetting("JwtSettings:SecretKey", TestSigningSecret);
                    builder.UseSetting("JsonStorage:AllowMultiInstance", "false");
                    builder.UseSetting("JsonStorage:SchemaVersion", "1.0.0");
                    builder.UseSetting("JsonStorage:FormatVersion", "ZU-ISO-JSON-V1");
                    builder.UseSetting("JsonStorage:StorageRootPath", tempProdRoot2);
                }))
                {
                    var client = validProdFactory.CreateClient(new WebApplicationFactoryClientOptions
                    {
                        BaseAddress = new Uri("https://iso.zu.edu.jo")
                    });
                    Assert.NotNull(client);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("ISO_DATABASE_CONNECTION_STRING", prevDbEnv);
                try { if (Directory.Exists(tempProdRoot1)) Directory.Delete(tempProdRoot1, recursive: true); } catch { }
                try { if (Directory.Exists(tempProdRoot2)) Directory.Delete(tempProdRoot2, recursive: true); } catch { }
            }
        }
    }
}
