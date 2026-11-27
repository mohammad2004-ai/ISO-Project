using Microsoft.Extensions.Hosting;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Services.Security;

namespace ZU.IsoSystem.Api.Tests
{
    /// <summary>
    /// Delegates test baseline seeding to <see cref="DevelopmentBaselineFixtureSeeder"/>
    /// with an explicit Development environment context.
    /// </summary>
    public static class NativeJsonBaselineTestFixture
    {
        public const string DefaultTestPasswordHash = DevelopmentBaselineFixtureSeeder.DefaultDevPasswordHash;

        public static void EnsureSeeded(IsoDbContext db, IHostEnvironment? environment = null)
        {
            var env = environment ?? new TestHostEnvironment();
            DevelopmentBaselineFixtureSeeder.SeedIntoIsolatedEnvironment(db, env);
        }

        private sealed class TestHostEnvironment : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = Environments.Development;
            public string ApplicationName { get; set; } = "ZU.IsoSystem.Api.Tests";
            public string ContentRootPath { get; set; } = System.AppContext.BaseDirectory;
            public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
                new Microsoft.Extensions.FileProviders.NullFileProvider();
        }
    }
}
