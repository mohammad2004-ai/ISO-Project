using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Services.Compliance;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Tests.Infrastructure;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class V2MultiEntityAndSyntheticUsersTests
    {
        private sealed class FakeHostEnvironment : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = Environments.Development;
            public string ApplicationName { get; set; } = "ZU.IsoSystem.Api.Tests";
            public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        }

        [Fact]
        public async Task SyntheticV2TestUsers_HasExactly30Identities_BlocksProduction_AndSeedsIsolatedDev()
        {
            Assert.Equal(30, SyntheticV2TestUsers.Definitions.Count);
            Assert.Equal(30, SyntheticV2TestUsers.Definitions.Select(u => u.UserId).Distinct().Count());
            Assert.Equal(30, SyntheticV2TestUsers.Definitions.Select(u => u.EmployeeNumber).Distinct().Count());
            Assert.All(SyntheticV2TestUsers.Definitions, u =>
            {
                Assert.StartsWith("syn.", u.Username, StringComparison.Ordinal);
                Assert.EndsWith("@synthetic.test.zu.edu.jo", u.Email, StringComparison.Ordinal);
            });

            var expectedCollegeCodes = new[]
            {
                "FAC_SHARIA", "FAC_ARTS", "FAC_ECON_ADMIN", "FAC_EDU",
                "FAC_LAW", "FAC_ARTS_DESIGN", "FAC_MEDIA", "FAC_DENTISTRY",
                "FAC_PHARMACY", "FAC_NURSING", "FAC_ALLIED_MEDICAL", "FAC_SCIENCE",
                "FAC_IT", "FAC_TECH_ENG", "FAC_GRADUATE_STUDIES", "FAC_TECHNICAL_COLLEGE"
            };
            foreach (var colCode in expectedCollegeCodes)
            {
                Assert.Contains(SyntheticV2TestUsers.Definitions, d =>
                    d.RoleName == CallerAccessContext.UnitRepRole &&
                    string.Equals(d.UnitCode, colCode, StringComparison.Ordinal));
            }

            using var dbProd = new InMemoryIsoDbContext();
            var prodEnv = new FakeHostEnvironment { EnvironmentName = Environments.Production };
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                SyntheticV2TestUsers.SeedIntoIsolatedEnvironmentAsync(dbProd, prodEnv, "hash"));
            Assert.Contains("SYNTHETIC_USERS_FORBIDDEN_IN_PRODUCTION", ex.Message);
            Assert.Empty(dbProd.Users);

            using var dbDev = new InMemoryIsoDbContext();
            var devEnv = new FakeHostEnvironment { EnvironmentName = Environments.Development };
            var insertedFirst = await SyntheticV2TestUsers.SeedIntoIsolatedEnvironmentAsync(dbDev, devEnv, "hash");
            var insertedSecond = await SyntheticV2TestUsers.SeedIntoIsolatedEnvironmentAsync(dbDev, devEnv, "hash");
            Assert.Equal(30, insertedFirst);
            Assert.Equal(0, insertedSecond);
            Assert.Equal(30, await dbDev.Users.CountAsync());
        }

        [Fact]
        public async Task V2EntityProfiles_And_ImportDryRunEndpoints_EnforceAuth_AndReturnAll8Profiles()
        {
            using var factory = new TestWebApplicationFactory();
            using var anonClient = factory.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/v1/checklist/entity-profiles")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.PostAsync("/api/v1/checklist/v2-import/dry-run", null)).StatusCode);

            using var qmClient = factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(qmClient, "qm.dev");

            var profilesResp = await qmClient.GetAsync("/api/v1/checklist/entity-profiles");
            Assert.Equal(HttpStatusCode.OK, profilesResp.StatusCode);
            var profiles = await profilesResp.Content.ReadFromJsonAsync<List<V2EntityProfileDescriptor>>();
            Assert.NotNull(profiles);
            Assert.Equal(8, profiles!.Count);
            Assert.Contains(profiles, p => p.UnitCode == "COLLEGES" && p.UxActivationStatus == "REQUIRED_PER_SUPERVISOR_DIRECTION" && p.ExpectedTotalQuestions == 32);
            Assert.Contains(profiles, p => p.UnitCode == "HEALTH_CENTER" && p.ExpectedTotalDomains == 13 && p.ExpectedTotalQuestions == 31);
            Assert.Contains(profiles, p => p.UnitCode == "PRESIDENCY_DIWAN" && p.ExpectedTotalDomains == 12 && p.ExpectedTotalQuestions == 27);

            var badEntityResp = await qmClient.GetAsync("/api/v1/checklist/entities/UNKNOWN_ENTITY/guide");
            Assert.Equal(HttpStatusCode.BadRequest, badEntityResp.StatusCode);

            var jsonOpts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            jsonOpts.Converters.Add(new JsonStringEnumConverter());

            var dryRunResp = await qmClient.PostAsync("/api/v1/checklist/v2-import/dry-run", null);
            Assert.Equal(HttpStatusCode.OK, dryRunResp.StatusCode);
            var dryReport = await dryRunResp.Content.ReadFromJsonAsync<V2CatalogueImportDryRunReport>(jsonOpts);
            Assert.NotNull(dryReport);
            Assert.True(dryReport!.SourceValidationPassed);
            Assert.Equal(39, dryReport.UniqueDomainsCount);
            Assert.Equal(72, dryReport.UniqueQuestionsCount);
            Assert.Equal(83, dryReport.UniqueEvidenceItemsCount);
            Assert.Equal(72, dryReport.QuestionsWithMissingEnTranslation);
            Assert.Equal(83, dryReport.EvidenceItemsWithMissingEnTranslation);

            var backfillDryResp = await qmClient.PostAsync("/api/v1/checklist/backfill/dry-run", null);
            Assert.Equal(HttpStatusCode.OK, backfillDryResp.StatusCode);
        }
    }
}
