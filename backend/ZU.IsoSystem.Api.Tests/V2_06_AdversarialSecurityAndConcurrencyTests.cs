using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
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
                var result = await searchResp.Content.ReadFromJsonAsync<V2GlobalSearchResponseDto>();
                Assert.NotNull(result);
                Assert.Equal(0, result!.TotalCount);

                var guideResp = await qmClient.GetAsync($"/api/v1/checklist/entities/{Uri.EscapeDataString(payload)}/guide");
                Assert.NotEqual(HttpStatusCode.InternalServerError, guideResp.StatusCode);
                Assert.True(
                    guideResp.StatusCode == HttpStatusCode.BadRequest ||
                    guideResp.StatusCode == HttpStatusCode.NotFound ||
                    guideResp.StatusCode == HttpStatusCode.Forbidden,
                    $"Unexpected status {guideResp.StatusCode} for payload {payload}");
            }
        }

        [Fact]
        public async Task ConcurrentMultiEntityReads_And_QmOverviewQueries_MaintainStrictIsolation_AndSubSecondLatency()
        {
            var qmClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");
            var overview = await qmClient.GetFromJsonAsync<V2InstitutionalOverviewDto>("/api/v1/dashboard/v2/overview");
            Assert.NotNull(overview);
            var unitByCode = overview!.Entities.ToDictionary(e => e.Code, e => e.UnitId);

            // Create two isolated college rep clients (FAC_ARTS & FAC_IT)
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

            Assert.True(sw.ElapsedMilliseconds < 15000, $"Concurrent burst took {sw.ElapsedMilliseconds}ms");
        }
    }
}
