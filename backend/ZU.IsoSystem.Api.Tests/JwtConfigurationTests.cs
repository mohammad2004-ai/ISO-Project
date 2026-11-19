using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;
using ZU.IsoSystem.Api.Services;

namespace ZU.IsoSystem.Api.Tests
{
    /// <summary>
    /// Focused JWT Security & Configuration Test Suite.
    /// Executes the real ASP.NET Core application startup pipeline and AuthService token generation
    /// to verify that no hardcoded fallback keys can be used and that validation fails fast.
    /// Completely isolated from database execution (no connections to zu_iso_db or zu_iso_test_db).
    /// </summary>
    [Collection("JwtConfigurationCollection")]
    public class JwtConfigurationTests
    {
        // Explicitly identified non-production test fixture values
        private const string TestFixtureSecret32 = "TestFixture_MockKey_AtLeast32BytesLong_2026!";
        private const string TestFixtureSecret64 = "TestFixture_MockKey_64BytesLongForUnitTestingPurposesOnly_2026!";
        private const string TestFixtureExact32Secret = "TestFixtureExact32CharKey123456!";
        private const string TestFixtureShortSecret = "TestFixture_ShortKey_Under_32";

        #region 1. Real Application Startup Validation (WebApplicationFactory)

        [Fact]
        public void Startup_ValidSecretInDevelopment_Succeeds()
        {
            using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Development");
                    builder.UseSetting("JwtSettings:SecretKey", TestFixtureSecret32);
                });

            // Exercise real application startup path
            var client = factory.CreateClient();
            Assert.NotNull(client);
        }

        [Fact]
        public void Startup_ValidSecretInProduction_Succeeds()
        {
            using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Production");
                    builder.UseSetting("JwtSettings:SecretKey", TestFixtureSecret64);
                    builder.UseSetting("ConnectionStrings:IsoDatabase", "Host=127.0.0.1;Port=59997;Database=offline_test_db;Username=offline_user;Password=OfflineOnlyUnitTestPwd;Ssl Mode=Require;Timeout=1;");
                });

            // Exercise real application startup path
            var client = factory.CreateClient();
            Assert.NotNull(client);
        }

        [Fact]
        public void Startup_SecretExactly32Characters_Succeeds()
        {
            // Boundary verification: exactly 32 characters (256 bits) must be accepted
            using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Production");
                    builder.UseSetting("JwtSettings:SecretKey", TestFixtureExact32Secret);
                    builder.UseSetting("ConnectionStrings:IsoDatabase", "Host=127.0.0.1;Port=59997;Database=offline_test_db;Username=offline_user;Password=OfflineOnlyUnitTestPwd;Ssl Mode=Require;Timeout=1;");
                });

            var client = factory.CreateClient();
            Assert.NotNull(client);
        }

        [Fact]
        public void Startup_MissingSecretInDevelopment_ThrowsFatalConfigurationError()
        {
            var previousEnvVar = Environment.GetEnvironmentVariable("JWT_SECRET_KEY");
            try
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", null);

                using var factory = new WebApplicationFactory<Program>()
                    .WithWebHostBuilder(builder =>
                    {
                        builder.UseEnvironment("Development");
                        // Setting empty overrides UserSecrets to simulate unconfigured developer environment
                        builder.UseSetting("JwtSettings:SecretKey", "");
                    });

                // Real Program.cs execution must throw the fatal exception
                var ex = Assert.Throws<InvalidOperationException>(() =>
                {
                    factory.CreateClient();
                });

                Assert.Contains("FATAL CONFIGURATION ERROR: JWT signing secret is missing or empty in environment 'Development'", ex.Message);
                Assert.Contains("Hardcoded fallback secrets are strictly prohibited", ex.Message);
            }
            finally
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", previousEnvVar);
            }
        }

        [Fact]
        public void Startup_MissingSecretInProduction_ThrowsFatalConfigurationError()
        {
            var previousEnvVar = Environment.GetEnvironmentVariable("JWT_SECRET_KEY");
            try
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", null);

                using var factory = new WebApplicationFactory<Program>()
                    .WithWebHostBuilder(builder =>
                    {
                        builder.UseEnvironment("Production");
                        builder.UseSetting("JwtSettings:SecretKey", "");
                    });

                // Real Program.cs execution must throw the fatal exception
                var ex = Assert.Throws<InvalidOperationException>(() =>
                {
                    factory.CreateClient();
                });

                Assert.Contains("FATAL CONFIGURATION ERROR: JWT signing secret is missing or empty in environment 'Production'", ex.Message);
                Assert.Contains("Hardcoded fallback secrets are strictly prohibited", ex.Message);
            }
            finally
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", previousEnvVar);
            }
        }

        [Fact]
        public void Startup_EmptySecretInProduction_ThrowsFatalConfigurationError()
        {
            var previousEnvVar = Environment.GetEnvironmentVariable("JWT_SECRET_KEY");
            try
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", null);

                using var factory = new WebApplicationFactory<Program>()
                    .WithWebHostBuilder(builder =>
                    {
                        builder.UseEnvironment("Production");
                        builder.UseSetting("JwtSettings:SecretKey", string.Empty);
                    });

                var ex = Assert.Throws<InvalidOperationException>(() =>
                {
                    factory.CreateClient();
                });

                Assert.Contains("JWT signing secret is missing or empty in environment 'Production'", ex.Message);
            }
            finally
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", previousEnvVar);
            }
        }

        [Theory]
        [InlineData(" ")]
        [InlineData("   \t  ")]
        [InlineData("\r\n\t")]
        public void Startup_WhitespaceOnlySecret_ThrowsFatalConfigurationError(string whitespaceSecret)
        {
            var previousEnvVar = Environment.GetEnvironmentVariable("JWT_SECRET_KEY");
            try
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", null);

                using var factory = new WebApplicationFactory<Program>()
                    .WithWebHostBuilder(builder =>
                    {
                        builder.UseEnvironment("Production");
                        builder.UseSetting("JwtSettings:SecretKey", whitespaceSecret);
                    });

                var ex = Assert.Throws<InvalidOperationException>(() =>
                {
                    factory.CreateClient();
                });

                Assert.Contains("JWT signing secret is missing or empty in environment 'Production'", ex.Message);
            }
            finally
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", previousEnvVar);
            }
        }

        [Theory]
        [InlineData("short")]
        [InlineData("1234567890123456789012345678901")] // 31 characters
        [InlineData(TestFixtureShortSecret)]
        public void Startup_SecretShorterThan32Characters_ThrowsInsecureKeyError(string shortSecret)
        {
            var previousEnvVar = Environment.GetEnvironmentVariable("JWT_SECRET_KEY");
            try
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", null);

                using var factory = new WebApplicationFactory<Program>()
                    .WithWebHostBuilder(builder =>
                    {
                        builder.UseEnvironment("Production");
                        builder.UseSetting("JwtSettings:SecretKey", shortSecret);
                    });

                var ex = Assert.Throws<InvalidOperationException>(() =>
                {
                    factory.CreateClient();
                });

                Assert.Contains("FATAL CONFIGURATION ERROR: JWT signing secret is insecure in environment 'Production'", ex.Message);
                Assert.Contains("at least 32 characters (256 bits) long", ex.Message);
            }
            finally
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", previousEnvVar);
            }
        }

        [Fact]
        public void Startup_ValidSecretViaEnvironmentVariable_Succeeds()
        {
            // Verify fallback to JWT_SECRET_KEY environment variable when JwtSettings:SecretKey is omitted
            var previousEnvVar = Environment.GetEnvironmentVariable("JWT_SECRET_KEY");
            try
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", TestFixtureSecret64);

                using var factory = new WebApplicationFactory<Program>()
                    .WithWebHostBuilder(builder =>
                    {
                        builder.UseEnvironment("Production");
                        builder.UseSetting("ConnectionStrings:IsoDatabase", "Host=127.0.0.1;Port=59997;Database=offline_test_db;Username=offline_user;Password=OfflineOnlyUnitTestPwd;Ssl Mode=Require;Timeout=1;");
                    });

                var client = factory.CreateClient();
                Assert.NotNull(client);
            }
            finally
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", previousEnvVar);
            }
        }

        #endregion

        #region 2. Actual AuthService Token Generation & Compatibility

        [Fact]
        public void ActualAuthService_GenerateToken_ProducesCompatibleAndValidJwt()
        {
            // Arrange: Configure real AuthService with test configuration
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    { "JwtSettings:SecretKey", TestFixtureSecret64 },
                    { "JwtSettings:Issuer", "ZU-ISO-System" },
                    { "JwtSettings:Audience", "ZU-ISO-System-Clients" },
                    { "JwtSettings:ExpiryMinutes", "30" }
                })
                .Build();

            // Isolated instantiation: db is null! because token generation does not query the database
            var authService = new AuthService(null!, config, NullLogger<AuthService>.Instance);

            var userId = Guid.NewGuid();
            var unitId = Guid.NewGuid();
            var user = new User
            {
                Id = userId,
                Username = "qm.test",
                EmployeeNumber = "4108",
                FullNameAr = "مدير الجودة المعتمد",
                FullNameEn = "Quality Manager",
                Email = "qm@zu.edu.jo"
            };
            var roles = new List<string> { "ROLE_QUALITY_MANAGER" };

            // Act: Invoke actual AuthService token generation via reflection (testing real production method)
            var method = typeof(AuthService).GetMethod("GenerateAuthTokenResponse", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(method);

            var tokenResponse = (AuthTokenResponseDto)method.Invoke(authService, new object?[] { user, roles, unitId, "مركز الرعاية الصحية" })!;

            // Assert: Response DTO structure
            Assert.NotNull(tokenResponse);
            Assert.False(string.IsNullOrWhiteSpace(tokenResponse.AccessToken));
            Assert.Equal("Bearer", tokenResponse.TokenType);
            Assert.True(tokenResponse.ExpiresAtUtc > DateTime.UtcNow.AddMinutes(25));
            Assert.Equal(userId, tokenResponse.User.Id);
            Assert.Equal("4108", tokenResponse.User.EmployeeNumber);
            Assert.Contains("ROLE_QUALITY_MANAGER", tokenResponse.User.Roles);

            // Assert: Cryptographic Signature & Claim Validation matching Program.cs TokenValidationParameters
            var tokenHandler = new JwtSecurityTokenHandler();
            var validationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestFixtureSecret64)),
                ValidateIssuer = true,
                ValidIssuer = "ZU-ISO-System",
                ValidateAudience = true,
                ValidAudience = "ZU-ISO-System-Clients",
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30),
                RequireExpirationTime = true
            };

            var principal = tokenHandler.ValidateToken(tokenResponse.AccessToken, validationParameters, out var validatedToken);

            Assert.NotNull(principal);
            Assert.NotNull(validatedToken);
            var jwtToken = Assert.IsType<JwtSecurityToken>(validatedToken);

            // Verify JWT Token Header & Payload directly
            Assert.Equal(SecurityAlgorithms.HmacSha256, jwtToken.Header.Alg);
            Assert.Equal("ZU-ISO-System", jwtToken.Issuer);
            Assert.Contains("ZU-ISO-System-Clients", jwtToken.Audiences);
            Assert.Equal(userId.ToString(), jwtToken.Subject);

            // Verify ClaimsPrincipal mapped identity claims matching AuthController / Authorize usage
            Assert.Equal(userId.ToString(), principal.FindFirstValue(ClaimTypes.NameIdentifier));
            Assert.Equal("4108", principal.FindFirstValue("employee_number"));
            Assert.Equal("مدير الجودة المعتمد", principal.FindFirstValue(ClaimTypes.Name));
            Assert.Equal("qm@zu.edu.jo", principal.FindFirstValue(ClaimTypes.Email));
            Assert.Equal(unitId.ToString(), principal.FindFirstValue("unit_id"));
            Assert.True(principal.IsInRole("ROLE_QUALITY_MANAGER"));
        }

        [Fact]
        public void ActualAuthService_GenerateToken_FailsFast_WhenSecretIsMissingOrInvalid()
        {
            // Missing secret in configuration
            var emptyConfig = new ConfigurationBuilder().Build();
            var authServiceMissing = new AuthService(null!, emptyConfig, NullLogger<AuthService>.Instance);

            var user = new User { Id = Guid.NewGuid(), Username = "test", FullNameAr = "test", Email = "test@zu.edu.jo" };
            var roles = new List<string> { "ROLE_QUALITY_MANAGER" };

            var method = typeof(AuthService).GetMethod("GenerateAuthTokenResponse", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(method);

            var exMissing = Assert.Throws<TargetInvocationException>(() =>
            {
                method.Invoke(authServiceMissing, new object?[] { user, roles, null, null });
            });
            Assert.IsType<InvalidOperationException>(exMissing.InnerException);
            Assert.Contains("signing secret is missing", exMissing.InnerException.Message);

            // Short secret in configuration
            var shortConfig = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    { "JwtSettings:SecretKey", "short_key_20_chars" }
                })
                .Build();
            var authServiceShort = new AuthService(null!, shortConfig, NullLogger<AuthService>.Instance);

            var exShort = Assert.Throws<TargetInvocationException>(() =>
            {
                method.Invoke(authServiceShort, new object?[] { user, roles, null, null });
            });
            Assert.IsType<InvalidOperationException>(exShort.InnerException);
            Assert.Contains("signing secret must be at least 32 characters", exShort.InnerException.Message);
        }

        #endregion

        #region 3. Source & Configuration Security Scan

        [Fact]
        public void SourceScan_BackendSourceAndConfigFiles_ContainNoHardcodedFallbackSecrets()
        {
            var currentDir = new DirectoryInfo(AppContext.BaseDirectory);
            while (currentDir != null && !Directory.Exists(Path.Combine(currentDir.FullName, "backend")))
            {
                currentDir = currentDir.Parent;
            }

            Assert.NotNull(currentDir);
            var apiDir = Path.Combine(currentDir.FullName, "backend", "ZU.IsoSystem.Api");

            var filesToInspect = new[]
            {
                Path.Combine(apiDir, "Program.cs"),
                Path.Combine(apiDir, "Services", "AuthService.cs"),
                Path.Combine(apiDir, "appsettings.json"),
                Path.Combine(apiDir, "appsettings.Development.json")
            };

            foreach (var filePath in filesToInspect)
            {
                Assert.True(File.Exists(filePath), $"Expected backend file not found: {filePath}");
                var content = File.ReadAllText(filePath);

                // Prohibited legacy fallback strings
                Assert.DoesNotContain("ZU_Iso_Local_Development_Secret_Key", content);
                Assert.DoesNotContain("SuperSecretKeyForIsoSystem", content);
            }

            // Verify Program.cs enforces fatal exception logic
            var programContent = File.ReadAllText(Path.Combine(apiDir, "Program.cs"));
            Assert.Contains("FATAL CONFIGURATION ERROR: JWT signing secret is missing or empty", programContent);
            Assert.Contains("Hardcoded fallback secrets are strictly prohibited", programContent);
            Assert.Contains("FATAL CONFIGURATION ERROR: JWT signing secret is insecure", programContent);
        }

        #endregion
    }
}
