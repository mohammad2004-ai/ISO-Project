using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Tests
{
    /// <summary>
    /// Phase 2B Addendum Integration Tests against the native JSON Storage Engine:
    /// Verifies HEALTH_CENTER-only ROLE_HEALTH_CENTER_REP constraints, single-active-rep uniqueness,
    /// transactional replacement history preservation, and delete/tamper immutability guards without PostgreSQL.
    /// </summary>
    [Collection("DatabaseIntegrationTests")]
    public class P2BAddendumPostgreSqlTests
    {
        private static readonly Guid QualityManagerUserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid HealthCenterUnitId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        private static readonly Guid FacultyItUnitId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        [Fact]
        public async Task P2B_Addendum_JsonStorageConstraints_TransactionalReplacement_HistoryPreservation_AndRoleIsolation()
        {
            using var factory = new TestWebApplicationFactory();
            using var _client = factory.CreateClient();

            // 1. Verify Phase 2B Addendum ledger collection exists on JSON storage
            using (var scope = factory.Services.CreateScope())
            {
                var store = scope.ServiceProvider.GetRequiredService<IJsonStore>();
                await store.EnsureInitializedAsync();

                Assert.True(store.Manifest.CollectionInventory.ContainsKey(JsonCollectionNames.HealthCenterRepAssignments));
                var ledgerFile = Path.Combine(
                    store.StateDirectoryPath,
                    JsonCollectionNames.GetCollectionFileName(JsonCollectionNames.HealthCenterRepAssignments));
                Assert.True(File.Exists(ledgerFile), $"Expected JSON collection file '{ledgerFile}' to exist.");
            }

            // Ensure baseline has no active HC Rep before testing fresh assignment & replacement
            using (var scope = factory.Services.CreateScope())
            {
                var hcService = scope.ServiceProvider.GetRequiredService<IHealthCenterRepService>();
                var current = await hcService.GetCurrentAsync(QualityManagerUserId);
                if (current.HasActiveRep)
                {
                    await hcService.RevokeAsync(
                        new RevokeHealthCenterRepRequest { Reason = "Reset baseline before P2B addendum test" },
                        QualityManagerUserId);
                }
            }

            var rep1Id = Guid.NewGuid();
            var rep2Id = Guid.NewGuid();

            // Seed two clean candidate users (ordinary active employees with no active HC Rep role)
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var seedHash = (await db.Users.AsNoTracking().FirstAsync(u => u.Id == QualityManagerUserId)).PasswordHash;

                db.Users.Add(new User
                {
                    Id = rep1Id,
                    Username = $"p2b.rep1.{rep1Id:N}".Substring(0, 24),
                    Email = $"p2b.rep1.{rep1Id:N}@zu.edu.jo",
                    EmployeeNumber = $"91{Random.Shared.Next(1000, 9999)}",
                    FullNameAr = "ضابط ارتباط اختبار 1",
                    FullNameEn = "Test HC Rep One",
                    PasswordHash = seedHash,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });
                db.Users.Add(new User
                {
                    Id = rep2Id,
                    Username = $"p2b.rep2.{rep2Id:N}".Substring(0, 24),
                    Email = $"p2b.rep2.{rep2Id:N}@zu.edu.jo",
                    EmployeeNumber = $"92{Random.Shared.Next(1000, 9999)}",
                    FullNameAr = "ضابط ارتباط اختبار 2",
                    FullNameEn = "Test HC Rep Two",
                    PasswordHash = seedHash,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }

            // 2. JsonIntegrityValidator must reject ROLE_HEALTH_CENTER_REP bound to non-HEALTH_CENTER unit or NULL unit
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = rep1Id,
                    RoleName = CallerAccessContext.HealthCenterRepRole,
                    OrganizationalUnitId = FacultyItUnitId,
                    AssignedAtUtc = DateTime.UtcNow,
                    AssignedByUserId = QualityManagerUserId
                });
                var wrongUnitEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", wrongUnitEx.SqlState);
            }

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = rep1Id,
                    RoleName = CallerAccessContext.HealthCenterRepRole,
                    OrganizationalUnitId = null,
                    AssignedAtUtc = DateTime.UtcNow,
                    AssignedByUserId = QualityManagerUserId
                });
                var nullUnitEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", nullUnitEx.SqlState);
            }

            // 3. Assign Rep 1 via service -> verify active ledger, role, and duplicate active role rejection (23505)
            using (var scope = factory.Services.CreateScope())
            {
                var hcService = scope.ServiceProvider.GetRequiredService<IHealthCenterRepService>();
                var assigned = await hcService.AssignAsync(
                    new AssignHealthCenterRepRequest
                    {
                        UserId = rep1Id,
                        Reason = "Initial HC Submission Officer appointment for P2B Addendum verification"
                    },
                    QualityManagerUserId);

                Assert.Equal("Active", assigned.AssignmentStatus);
                Assert.Equal(rep1Id, assigned.UserId);
            }

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                db.UserRoleAssignments.Add(new UserRoleAssignment
                {
                    Id = Guid.NewGuid(),
                    UserId = rep2Id,
                    RoleName = CallerAccessContext.HealthCenterRepRole,
                    OrganizationalUnitId = HealthCenterUnitId,
                    AssignedAtUtc = DateTime.UtcNow,
                    AssignedByUserId = QualityManagerUserId
                });
                var dupEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23505", dupEx.SqlState);
            }

            // 4. Transactional replacement: Rep 1 -> Rep 2 preserves Rep 1 history as 'Replaced' and revokes Rep 1's role
            using (var scope = factory.Services.CreateScope())
            {
                var hcService = scope.ServiceProvider.GetRequiredService<IHealthCenterRepService>();
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

                var replaced = await hcService.ReplaceAsync(
                    new ReplaceHealthCenterRepRequest
                    {
                        NewUserId = rep2Id,
                        Reason = "Rotational handover to second HC Submission Officer"
                    },
                    QualityManagerUserId);

                Assert.Equal("Active", replaced.AssignmentStatus);
                Assert.Equal(rep2Id, replaced.UserId);
                Assert.Equal(rep1Id, replaced.PreviousRepUserId);

                var rep1Ledger = await db.HealthCenterRepAssignments
                    .AsNoTracking()
                    .OrderByDescending(x => x.EffectiveFromUtc)
                    .FirstAsync(x => x.UserId == rep1Id);
                Assert.Equal("Replaced", rep1Ledger.AssignmentStatus);
                Assert.NotNull(rep1Ledger.EffectiveToUtc);

                var activeHcRoles = await db.UserRoleAssignments
                    .AsNoTracking()
                    .Where(r => r.RoleName == CallerAccessContext.HealthCenterRepRole && r.RevokedAtUtc == null)
                    .ToListAsync();
                Assert.Single(activeHcRoles);
                Assert.Equal(rep2Id, activeHcRoles[0].UserId);

                var rep1Role = await db.UserRoleAssignments
                    .AsNoTracking()
                    .OrderByDescending(r => r.AssignedAtUtc)
                    .FirstAsync(r => r.UserId == rep1Id && r.RoleName == CallerAccessContext.HealthCenterRepRole);
                Assert.NotNull(rep1Role.RevokedAtUtc);
            }

            // 5. Verify DELETE protection & completed-record immutability at JSON Integrity Validator layer
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var rep1Ledger = await db.HealthCenterRepAssignments.FirstAsync(x => x.UserId == rep1Id);
                db.HealthCenterRepAssignments.Remove(rep1Ledger);
                var delHistEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", delHistEx.SqlState);
            }

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var hcRole = await db.UserRoleAssignments.FirstAsync(r => r.RoleName == CallerAccessContext.HealthCenterRepRole);
                db.UserRoleAssignments.Remove(hcRole);
                var delRoleEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", delRoleEx.SqlState);
            }

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
                var replacedRow = await db.HealthCenterRepAssignments.FirstAsync(x => x.AssignmentStatus == "Replaced");
                replacedRow.Reason = "tampered reason";
                db.HealthCenterRepAssignments.Update(replacedRow);
                var tamperEx = await Assert.ThrowsAsync<JsonStorageConstraintException>(() => db.SaveChangesAsync());
                Assert.Equal("23514", tamperEx.SqlState);
            }
        }
    }
}
