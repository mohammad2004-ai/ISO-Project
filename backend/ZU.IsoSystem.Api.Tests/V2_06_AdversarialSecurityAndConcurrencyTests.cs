using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class V2_06_AdversarialSecurityAndConcurrencyTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;

        private sealed class FakeHostEnvironment : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = Environments.Production;
            public string ApplicationName { get; set; } = "ZU.IsoSystem.Api";
            public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        }

        public V2_06_AdversarialSecurityAndConcurrencyTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
        }

        [Fact]
        public async Task ProductionEnvironment_BlocksSyntheticTestUserSeeding()
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var prodEnv = new FakeHostEnvironment { EnvironmentName = Environments.Production };

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                SyntheticV2TestUsers.SeedIntoIsolatedEnvironmentAsync(db, prodEnv, "dummy-hash"));
            Assert.Contains("SYNTHETIC_USERS_FORBIDDEN_IN_PRODUCTION", ex.Message);
        }

        private static readonly (string Category, Regex Pattern)[] DiagnosticLeakagePatterns =
        {
            // A. Exception disclosure (.NET / Microsoft / internal exceptions & inner-exception markers)
            ("ExceptionType", new Regex(@"\b(?:System|Microsoft|ZU\.IsoSystem)\.(?:[A-Za-z0-9_]+\.)*[A-Za-z0-9_]*Exception\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
            ("ExceptionDiagnostics", new Regex(@"\b(?:InnerException|AggregateException|TargetInvocationException|Unhandled exception)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),

            // B. Stack traces (.NET trace frames, internal namespaces, framework frames)
            ("StackTraceHeader", new Regex(@"\bStackTrace\b|--- End of stack trace", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
            ("StackTraceFrame", new Regex(@"(?:^|\r?\n)\s*at\s+(?:ZU\.IsoSystem|System|Microsoft|[A-Za-z_][A-Za-z0-9_.]*)\.[A-Za-z0-9_`.<>]+\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
            ("StackTraceSourceLine", new Regex(@"\bin\s+[^\r\n]+:line\s+\d+\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),

            // C. Absolute filesystem paths (Windows drive paths, UNC paths, Unix/macOS server roots)
            ("WindowsDrivePath", new Regex(@"\b[A-Za-z]:\\(?:[^\s""'<>|*?]+\\)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
            ("UncPath", new Regex(@"(?:^|[\s""'=])\\\\[A-Za-z0-9_.-]+\\[^\s""']+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
            ("UnixAbsolutePath", new Regex(@"(?:^|[\s""'=])/(?:Users|home|root|app|var|srv|etc|opt)/[^\s""']*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),

            // D. SQL / EF Core / database provider diagnostics
            ("DatabaseProviderDiagnostics", new Regex(@"\b(?:Microsoft\.EntityFrameworkCore|Npgsql|PostgresException|SqlException|Microsoft\.Data\.SqlClient|System\.Data\.SqlClient|SqliteException|Microsoft\.Data\.Sqlite|DbUpdateException|Invalid column name|syntax error at or near|SQLite Error \d+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),

            // E. Connection-string key/value secrets
            ("ConnectionStringSecret", new Regex(@"\b(?:ConnectionString|Data Source|Initial Catalog|User ID|Username|Host|Server|Database|Password|Pwd)\s*=\s*[^;\s""']+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        };

        private static void AssertNoDiagnosticLeakage(HttpResponseMessage response, string body)
        {
            var mediaType = response.Content.Headers.ContentType?.MediaType;
            Assert.False(
                string.Equals(mediaType, "text/html", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(mediaType, "application/xhtml+xml", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(mediaType, "image/svg+xml", StringComparison.OrdinalIgnoreCase),
                $"Unexpected executable markup Content-Type '{mediaType}'.");
            if (!string.IsNullOrWhiteSpace(body))
            {
                Assert.True(
                    string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(mediaType, "application/problem+json", StringComparison.OrdinalIgnoreCase),
                    $"Expected JSON Content-Type for non-empty response body, got '{mediaType}'.");
                Assert.False(body.TrimStart().StartsWith("<", StringComparison.Ordinal), "Response body must not render HTML/XML markup.");
            }

            foreach (var (category, pattern) in DiagnosticLeakagePatterns)
            {
                var match = pattern.Match(body);
                Assert.False(match.Success, $"Diagnostic leakage detected [{category}]: '{match.Value}'");
            }
        }

        [Fact]
        public async Task AdversarialPayloads_Xss_SqlInjection_PathTraversal_FailSafely_Without500OrLeakage()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var payloads = new[]
            {
                "<script>alert(1)</script>",
                "' OR 1=1; DROP TABLE users;--",
                "../../etc/passwd",
                "..\\..\\windows\\system32\\config\\sam"
            };

            foreach (var payload in payloads)
            {
                var searchResp = await qmClient.GetAsync($"/api/v1/dashboard/v2/search?q={Uri.EscapeDataString(payload)}");
                Assert.Equal(HttpStatusCode.OK, searchResp.StatusCode);
                var searchBody = await searchResp.Content.ReadAsStringAsync();
                AssertNoDiagnosticLeakage(searchResp, searchBody);
                var result = System.Text.Json.JsonSerializer.Deserialize<V2GlobalSearchResponseDto>(
                    searchBody,
                    new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
                Assert.NotNull(result);
                Assert.Equal(0, result!.TotalCount);

                var guideResp = await qmClient.GetAsync($"/api/v1/checklist/entities/{Uri.EscapeDataString(payload)}/guide");
                Assert.NotEqual(HttpStatusCode.InternalServerError, guideResp.StatusCode);
                Assert.True(
                    guideResp.StatusCode == HttpStatusCode.BadRequest ||
                    guideResp.StatusCode == HttpStatusCode.NotFound ||
                    guideResp.StatusCode == HttpStatusCode.Forbidden,
                    $"Unexpected status {guideResp.StatusCode} for payload {payload}");
                var guideBody = await guideResp.Content.ReadAsStringAsync();
                AssertNoDiagnosticLeakage(guideResp, guideBody);
            }
        }

        [Fact]
        public async Task ConcurrentMultiEntityReads_And_QmOverviewQueries_MaintainStrictIsolation_WithinBoundedTime()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            Assert.NotNull(overview);
            var unitByCode = overview!.Entities.ToDictionary(e => e.Code, e => e.UnitId);

            // Create three isolated entity rep clients (FAC_ARTS, FAC_IT, LIBRARY)
            var reps = new List<(string Code, HttpClient Client)>();
            foreach (var code in new[] { "FAC_ARTS", "FAC_IT", "LIBRARY" })
            {
                var username = $"conc.{code.ToLowerInvariant()}.{Guid.NewGuid():N}"[..20];
                using (var scope = _factory.Services.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                    var uid = Guid.NewGuid();
                    db.Users.Add(new User
                    {
                        Id = uid,
                        EmployeeNumber = $"C{Random.Shared.Next(10000, 99999)}",
                        Username = username,
                        Email = $"{username}@synthetic.test.zu.edu.jo",
                        FullNameAr = $"مستخدم تزامن {code}",
                        FullNameEn = $"Concurrency {code}",
                        IsActive = true,
                        CreatedAtUtc = DateTime.UtcNow
                    });
                    db.UserRoleAssignments.Add(new UserRoleAssignment
                    {
                        Id = Guid.NewGuid(),
                        UserId = uid,
                        RoleName = CallerAccessContext.UnitRepRole,
                        OrganizationalUnitId = unitByCode[code],
                        AssignedAtUtc = DateTime.UtcNow
                    });
                    await db.SaveChangesAsync();
                }
                var c = _factory.CreateClient();
                await TestAuthHelper.CreateAuthenticatedClientAsync(c, username);
                reps.Add((code, c));
            }

            var sw = Stopwatch.StartNew();
            var tasks = new List<Task>();
            for (int i = 0; i < 5; i++)
            {
                tasks.Add(Task.Run(async () =>
                {
                    var r = await qmClient.GetAsync("/api/v1/dashboard/v2/overview");
                    Assert.Equal(HttpStatusCode.OK, r.StatusCode);
                }));
                foreach (var (code, client) in reps)
                {
                    var other = code == "FAC_ARTS" ? "FAC_IT" : "FAC_ARTS";
                    tasks.Add(Task.Run(async () =>
                    {
                        var own = await client.GetAsync($"/api/v1/checklist/entities/{code}/guide");
                        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
                        var cross = await client.GetAsync($"/api/v1/checklist/entities/{other}/guide");
                        Assert.Equal(HttpStatusCode.Forbidden, cross.StatusCode);
                    }));
                }
            }
            await Task.WhenAll(tasks);
            sw.Stop();

            // Bounded completion safeguard for one concurrent batch of 20 tasks (35 HTTP operations total:
            // 5 QM overview tasks + 15 representative tasks executing own 200 OK then cross 403 Forbidden sequentially).
            Assert.True(sw.ElapsedMilliseconds < 15000, $"Concurrent batch took {sw.ElapsedMilliseconds}ms");
        }

        [Fact]
        public async Task IndividualEndpointLatency_OverviewAndSearch_MeetSubSecondTarget_Across10MeasuredSamples()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            // Warm-up call for both endpoints before measured samples
            Assert.Equal(HttpStatusCode.OK, (await qmClient.GetAsync("/api/v1/dashboard/v2/overview")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await qmClient.GetAsync("/api/v1/dashboard/v2/search?q=FAC")).StatusCode);

            for (int i = 0; i < 10; i++)
            {
                var ovSw = Stopwatch.StartNew();
                var ovResp = await qmClient.GetAsync("/api/v1/dashboard/v2/overview");
                ovSw.Stop();
                Assert.Equal(HttpStatusCode.OK, ovResp.StatusCode);
                Assert.True(ovSw.ElapsedMilliseconds < 1000, $"Sample {i} v2/overview took {ovSw.ElapsedMilliseconds}ms (>= 1000ms)");

                var srSw = Stopwatch.StartNew();
                var srResp = await qmClient.GetAsync("/api/v1/dashboard/v2/search?q=FAC");
                srSw.Stop();
                Assert.Equal(HttpStatusCode.OK, srResp.StatusCode);
                Assert.True(srSw.ElapsedMilliseconds < 1000, $"Sample {i} v2/search took {srSw.ElapsedMilliseconds}ms (>= 1000ms)");
            }
        }
    }
}
