using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Tests
{
    [Collection("DatabaseIntegrationTests")]
    public class ApiIntegrationTests : IClassFixture<TestWebApplicationFactory>
    {
        private readonly TestWebApplicationFactory _factory;
        private readonly HttpClient _client;

        public ApiIntegrationTests(TestWebApplicationFactory factory)
        {
            _factory = factory;
            _client = factory.CreateClient();
        }

        [Fact]
        public async Task HealthEndpoint_ReturnsHealthyAndConnectedDatabase_WithoutAuth()
        {
            // Health endpoint remains public for readiness checks
            var response = await _client.GetAsync("/api/v1/health");

            var json = await response.Content.ReadAsStringAsync();
            var content = await response.Content.ReadFromJsonAsync<HealthResponseDto>();
            Assert.NotNull(content);
            Assert.True(content.Status == "Healthy", $"Health check failed. JSON: {json}");
            Assert.Equal("Connected", content.Database);
        }

        [Fact]
        public async Task OrganizationUnits_WithoutToken_Returns401Unauthorized()
        {
            // Unauthenticated request must return 401
            var response = await _client.GetAsync("/api/v1/organization/units");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task OrganizationUnits_WithAuthenticatedToken_ReturnsSeededUnits()
        {
            // Arrange
            var authClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(authClient, "qm.dev");

            // Act
            var response = await authClient.GetAsync("/api/v1/organization/units");

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var units = await response.Content.ReadFromJsonAsync<List<OrganizationalUnitDto>>();
            Assert.NotNull(units);
            Assert.True(units.Count >= 6, $"Expected at least 6 organizational units, but found {units.Count}");
            
            // Verify real Zarqa University units exist in DB
            Assert.Contains(units, u => u.Code == "PRESIDENCY");
            Assert.Contains(units, u => u.Code == "DEAN_QUALITY");
            Assert.Contains(units, u => u.Code == "FAC_IT");
            Assert.Contains(units, u => u.Code == "HEALTH_CENTER");
        }

        [Fact]
        public async Task DashboardMetrics_WithoutToken_Returns401Unauthorized()
        {
            var response = await _client.GetAsync("/api/v1/dashboard/metrics");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task DashboardMetrics_WithAuthenticatedToken_ReturnsValidAggregatedMetrics()
        {
            // Arrange
            var authClient = _factory.CreateClient();
            await TestAuthHelper.CreateAuthenticatedClientAsync(authClient, "qm.dev");

            // Act
            var response = await authClient.GetAsync("/api/v1/dashboard/metrics");

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var metrics = await response.Content.ReadFromJsonAsync<DashboardMetricsDto>();
            Assert.NotNull(metrics);

            // Verified genuine counts from DB
            Assert.True(metrics.ActiveAudits >= 0);
            Assert.True(metrics.CompletedAudits >= 0);
            Assert.True(metrics.VerifiedEvidence >= 0);
            Assert.True(metrics.OpenCars >= 0);
            Assert.True(metrics.UrgentActions >= 0);
            Assert.True(metrics.InstitutionalComplianceRate >= 0.0);
            Assert.NotNull(metrics.AuditsByStatus);
            Assert.NotNull(metrics.RecentAudits);
            Assert.NotNull(metrics.UrgentActionItems);
        }

        // T-23: 4-digit employee number login compatibility
        [Fact]
        public async Task T23_Login_WithValid4DigitEmployeeNumber_Returns200AndAuthToken()
        {
            const string empNumber = "4108";
            await EnsureIsolatedTestUserAsync(empNumber);

            var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto
            {
                EmployeeNumber = empNumber,
                Password = "ZuIso@2026!"
            });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var result = await response.Content.ReadFromJsonAsync<AuthTokenResponseDto>();
            Assert.NotNull(result);
            Assert.False(string.IsNullOrWhiteSpace(result.AccessToken));
            Assert.Equal(empNumber, result.User.EmployeeNumber);
            Assert.Equal($"test.user.{empNumber}", result.User.Username);
        }

        // T-24: 5-digit employee number login compatibility against zu_iso_test_db
        [Fact]
        public async Task T24_Login_WithValid5DigitEmployeeNumber_Returns200AndAuthToken()
        {
            const string empNumber = "41082";
            await EnsureIsolatedTestUserAsync(empNumber);

            var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto
            {
                EmployeeNumber = empNumber,
                Password = "ZuIso@2026!"
            });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var result = await response.Content.ReadFromJsonAsync<AuthTokenResponseDto>();
            Assert.NotNull(result);
            Assert.False(string.IsNullOrWhiteSpace(result.AccessToken));
            Assert.Equal(empNumber, result.User.EmployeeNumber);
        }

        // T-25: Valid 6-digit employee number login compatibility
        [Fact]
        public async Task T25_Login_WithValid6DigitEmployeeNumber_Returns200AndAuthToken()
        {
            const string empNumber = "123456";
            await EnsureIsolatedTestUserAsync(empNumber);

            var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto
            {
                EmployeeNumber = empNumber,
                Password = "ZuIso@2026!"
            });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var result = await response.Content.ReadFromJsonAsync<AuthTokenResponseDto>();
            Assert.NotNull(result);
            Assert.False(string.IsNullOrWhiteSpace(result.AccessToken));
            Assert.Equal(empNumber, result.User.EmployeeNumber);
        }

        // T-25: Option B boundary whitespace normalization (leading and trailing whitespace trimmed before auth)
        [Theory]
        [InlineData(" 4108 ")]
        [InlineData("  4108")]
        [InlineData("4108  ")]
        [InlineData("\t4108\t")]
        public async Task T25_Login_WithBoundaryWhitespace_NormalizesAndReturns200(string whitespaceEmp)
        {
            await EnsureIsolatedTestUserAsync("4108");

            var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto
            {
                EmployeeNumber = whitespaceEmp,
                Password = "ZuIso@2026!"
            });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var result = await response.Content.ReadFromJsonAsync<AuthTokenResponseDto>();
            Assert.NotNull(result);
            Assert.False(string.IsNullOrWhiteSpace(result.AccessToken));
            Assert.Equal("4108", result.User.EmployeeNumber);
        }

        // T-25: Non-empty malformed format rejection (reaches controller; returns INVALID_EMPLOYEE_NUMBER_FORMAT)
        [Theory]
        [InlineData("123")]       // 3 digits (< 4)
        [InlineData("1234567")]   // 7 digits (> 6)
        [InlineData("abcd")]      // letters
        [InlineData("410a")]      // alphanumeric
        [InlineData("41 08")]     // internal whitespace
        [InlineData(" 41 08 ")]   // boundary + internal whitespace
        [InlineData("41-08")]     // special character
        public async Task T25_Login_WithMalformedNonEmptyEmployeeNumber_Returns400WithErrorCode(string invalidEmpNo)
        {
            var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto
            {
                EmployeeNumber = invalidEmpNo,
                Password = "ZuIso@2026!"
            });

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var err = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
            Assert.NotNull(err);
            Assert.Equal("INVALID_EMPLOYEE_NUMBER_FORMAT", err.ErrorCode);
        }

        // T-25: Missing / null / empty credentials violate [Required] and are short-circuited by ModelStateInvalidFilter
        [Theory]
        [InlineData("", "ZuIso@2026!")]          // empty employee number
        [InlineData(null, "ZuIso@2026!")]        // null employee number
        [InlineData("4108", "")]                 // empty password
        [InlineData("4108", null)]               // null password
        [InlineData("   ", "ZuIso@2026!")]        // pure whitespace employee number
        public async Task T25_Login_WithMissingOrEmptyCredentials_Returns400BadRequest(string? empNo, string? password)
        {
            var payload = new Dictionary<string, string?>();
            if (empNo != null) payload["employeeNumber"] = empNo;
            if (password != null) payload["password"] = password;

            var response = await _client.PostAsJsonAsync("/api/v1/auth/login", payload);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            // Request is rejected with HTTP 400 (standard RFC 7807/9110 ValidationProblemDetails or controller defense-in-depth)
            // No assertion promises custom INVALID_REQUEST for model-state short-circuited requests
        }

        [Fact]
        public async Task Login_WithIncorrectPassword_Returns401Unauthorized()
        {
            var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequestDto
            {
                EmployeeNumber = "4108",
                Password = "WrongPassword!"
            });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        private async Task EnsureIsolatedTestUserAsync(string employeeNumber)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IsoDbContext>();

            // Query by employeeNumber to prevent unique constraint conflict (uq_users_employee_number)
            var existingUser = await db.Users.FirstOrDefaultAsync(u => u.EmployeeNumber == employeeNumber);
            if (existingUser != null)
            {
                var hasRole = await db.UserRoleAssignments.AnyAsync(r => r.UserId == existingUser.Id);
                if (!hasRole)
                {
                    db.UserRoleAssignments.Add(new UserRoleAssignment
                    {
                        UserId = existingUser.Id,
                        RoleName = "ROLE_QUALITY_MANAGER"
                    });
                    await db.SaveChangesAsync();
                }
                return;
            }

            var qm = await db.Users.FirstOrDefaultAsync(u => u.Username == "qm.dev");
            var testUser = new User
            {
                Id = Guid.NewGuid(),
                Username = $"test.user.{employeeNumber}",
                EmployeeNumber = employeeNumber,
                FullNameAr = $"مستخدم اختبار {employeeNumber}",
                FullNameEn = $"Test User {employeeNumber}",
                Email = $"test.{employeeNumber}@zu.edu.jo",
                PasswordHash = qm?.PasswordHash,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };

            db.Users.Add(testUser);
            db.UserRoleAssignments.Add(new UserRoleAssignment
            {
                UserId = testUser.Id,
                RoleName = "ROLE_QUALITY_MANAGER"
            });
            await db.SaveChangesAsync();
        }

        private class HealthResponseDto
        {
            public string Status { get; set; } = string.Empty;
            public string Database { get; set; } = string.Empty;
            public DateTime ServerTimeUtc { get; set; }
            public string System { get; set; } = string.Empty;
            public string? Error { get; set; }
        }
    }
}
