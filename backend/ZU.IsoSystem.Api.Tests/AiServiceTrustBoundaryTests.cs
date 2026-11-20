using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Services;

namespace ZU.IsoSystem.Api.Tests
{
    public class AiServiceTrustBoundaryTests
    {
        private sealed class CapturingHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
            public List<(string Path, string? ServiceToken, string? CorrelationId)> CapturedRequests { get; } = new();

            public CapturingHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
            {
                _responder = responder;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                request.Headers.TryGetValues(AiAnalysisClient.ServiceTokenHeaderName, out var tokenVals);
                request.Headers.TryGetValues("X-Correlation-ID", out var corrVals);
                CapturedRequests.Add((
                    request.RequestUri?.AbsolutePath ?? string.Empty,
                    tokenVals != null ? string.Join(",", tokenVals) : null,
                    corrVals != null ? string.Join(",", corrVals) : null));
                return Task.FromResult(_responder(request));
            }
        }

        [Fact]
        public async Task AiClient_SendsServiceTokenAndCorrelationId_OnHealthReadyAndAnalyzeAudit()
        {
            const string testToken = "dotnet-test-service-token-98765";
            var handler = new CapturingHttpMessageHandler(req =>
            {
                var path = req.RequestUri?.AbsolutePath ?? string.Empty;
                if (path.EndsWith("/health", StringComparison.Ordinal))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("{\"status\":\"healthy\",\"process_healthy\":true,\"air_gapped\":true,\"configured_model\":\"qwen2.5:3b\",\"ollama_host\":\"http://127.0.0.1:11434\",\"ollama_connected\":false,\"ollama_model_ready\":false}", Encoding.UTF8, "application/json")
                    };
                }
                if (path.EndsWith("/ready", StringComparison.Ordinal))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("{\"status\":\"degraded_no_inference\",\"service_ready\":true,\"db_ready\":true,\"inference_ready\":false}", Encoding.UTF8, "application/json")
                    };
                }

                var analyzePayload = JsonSerializer.Serialize(new
                {
                    session_id = "SESS-NET-01",
                    entity_code = "HEALTH_CENTER",
                    advisory_only = true,
                    degraded_mode = true,
                    used_llm_inference = false,
                    execution_status = "DEGRADED_NO_LLM",
                    findings_count = 0,
                    summary_by_category = new Dictionary<string, int>(),
                    findings = Array.Empty<object>(),
                    traces_count = 0,
                    traces = Array.Empty<object>()
                });
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(analyzePayload, Encoding.UTF8, "application/json")
                };
            });

            using var http = new HttpClient(handler);
            var client = new AiAnalysisClient(
                http,
                Options.Create(new AiServiceSettings
                {
                    Enabled = true,
                    BaseUrl = "http://127.0.0.1:8001",
                    ServiceToken = testToken,
                    MaxRetries = 0
                }),
                NullLogger<AiAnalysisClient>.Instance);

            var status = await client.GetHealthAsync();
            Assert.Equal("DEGRADED_NO_INFERENCE", status.OperationalState);

            var resp = await client.AnalyzeAuditAsync(new FastApiAnalyzeAuditRequest
            {
                SessionId = "SESS-NET-01",
                CorrelationId = "CORR-TRUST-001"
            });
            Assert.NotNull(resp);
            Assert.Equal("CORR-TRUST-001", resp!.CorrelationId);

            Assert.Equal(3, handler.CapturedRequests.Count);
            Assert.All(handler.CapturedRequests, r =>
            {
                Assert.Equal(testToken, r.ServiceToken);
                Assert.False(string.IsNullOrWhiteSpace(r.CorrelationId));
            });
            Assert.Equal("CORR-TRUST-001", handler.CapturedRequests[2].CorrelationId);
        }

        [Fact]
        public async Task AiClient_FailsClosedOnMissingServiceToken_WhenEnabled_AndContinuesNormallyWhenDisabled()
        {
            var handler = new CapturingHttpMessageHandler(_ =>
                throw new InvalidOperationException("HTTP call should not be attempted when configuration is invalid or disabled."));
            using var http = new HttpClient(handler);

            // 1. Enabled = true, missing ServiceToken -> configuration error
            var enabledMissingToken = new AiAnalysisClient(
                http,
                Options.Create(new AiServiceSettings
                {
                    Enabled = true,
                    BaseUrl = "http://127.0.0.1:8001",
                    ServiceToken = ""
                }),
                NullLogger<AiAnalysisClient>.Instance);

            var health = await enabledMissingToken.GetHealthAsync();
            Assert.Equal("CONFIGURATION_ERROR", health.OperationalState);
            Assert.NotEmpty(health.ConfigurationWarnings);

            var ex = await Assert.ThrowsAsync<AiServiceUnavailableException>(() =>
                enabledMissingToken.AnalyzeAuditAsync(new FastApiAnalyzeAuditRequest { SessionId = "SESS-NO-TOK" }));
            Assert.Equal("AI_CONFIGURATION_INVALID", ex.ErrorCode);
            Assert.Empty(handler.CapturedRequests);

            // 2. Enabled = false, missing ServiceToken -> normal disabled operation
            var disabledClient = new AiAnalysisClient(
                http,
                Options.Create(new AiServiceSettings
                {
                    Enabled = false,
                    BaseUrl = "",
                    ServiceToken = ""
                }),
                NullLogger<AiAnalysisClient>.Instance);

            var disabledHealth = await disabledClient.GetHealthAsync();
            Assert.Equal("DISABLED", disabledHealth.OperationalState);
            Assert.Null(await disabledClient.AnalyzeAuditAsync(new FastApiAnalyzeAuditRequest { SessionId = "SESS-DISABLED" }));
        }

        [Theory]
        [InlineData("http://127.0.0.1:8001", true)]
        [InlineData("http://localhost:8001", true)]
        [InlineData("http://[::1]:8001", true)]
        [InlineData("http://0.0.0.0:8001", false)]
        [InlineData("http://192.168.1.25:8001", false)]
        [InlineData("http://10.0.0.10:8001", false)]
        [InlineData("http://8.8.8.8:8001", false)]
        [InlineData("https://external.example.com:8001", false)]
        [InlineData("not-a-url", false)]
        [InlineData("", false)]
        public void TryValidateLoopbackBaseUri_EnforcesStrictLoopbackPolicy(string rawUrl, bool expectedValid)
        {
            var actual = AiAnalysisClient.TryValidateLoopbackBaseUri(rawUrl, out _, out _);
            Assert.Equal(expectedValid, actual);
        }

        [Fact]
        public async Task AiClient_Handles401Unauthorized_WithoutBreakingCircuitBreakerSemantics()
        {
            var handler = new CapturingHttpMessageHandler(_ =>
                new HttpResponseMessage(HttpStatusCode.Unauthorized)
                {
                    Content = new StringContent("{\"detail\":\"Unauthorized\"}", Encoding.UTF8, "application/json")
                });
            using var http = new HttpClient(handler);
            var breaker = new AiServiceCircuitBreaker();
            var client = new AiAnalysisClient(
                http,
                Options.Create(new AiServiceSettings
                {
                    Enabled = true,
                    BaseUrl = "http://127.0.0.1:8001",
                    ServiceToken = "wrong-token",
                    MaxRetries = 0,
                    CircuitBreakerFailureThreshold = 2
                }),
                NullLogger<AiAnalysisClient>.Instance,
                breaker);

            var ex = await Assert.ThrowsAsync<AiServiceUnavailableException>(() =>
                client.AnalyzeAuditAsync(new FastApiAnalyzeAuditRequest { SessionId = "SESS-401" }));
            Assert.Equal("AI_HTTP_ERROR", ex.ErrorCode);
            Assert.Equal(HttpStatusCode.Unauthorized, ex.HttpStatusCode);
            Assert.Equal("Closed", breaker.GetSnapshot().State);
        }
    }
}
