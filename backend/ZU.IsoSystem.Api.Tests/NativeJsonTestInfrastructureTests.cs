using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Tests
{
    public class NativeJsonTestInfrastructureTests
    {
        [Fact]
        public void DevelopmentBaselineFixtureSeeder_ThrowsInProductionEnvironment()
        {
            using var factory = new TestWebApplicationFactory();
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var prodEnv = new FakeEnv { EnvironmentName = Environments.Production };

            var ex = Assert.Throws<InvalidOperationException>(() =>
            {
                DevelopmentBaselineFixtureSeeder.SeedIntoIsolatedEnvironment(db, prodEnv);
            });

            Assert.Contains("DEV_BASELINE_FORBIDDEN_IN_PRODUCTION", ex.Message);
        }

        [Fact]
        public void TestWebApplicationFactory_AllocatesIsolatedTempRoot_SeparateFromDefaultAppRoot()
        {
            using var factory = new TestWebApplicationFactory();
            using var _ = factory.CreateClient();

            var defaultAppRoot = JsonStorageOptions.GetDefaultApplicationStorageRootPath();
            Assert.False(string.IsNullOrWhiteSpace(factory.StorageRootPath));
            Assert.NotEqual(defaultAppRoot, factory.StorageRootPath, StringComparer.OrdinalIgnoreCase);
            Assert.StartsWith(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()), factory.StorageRootPath, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class FakeEnv : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = Environments.Development;
            public string ApplicationName { get; set; } = "Test";
            public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        }
    }
}
