using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ZU.IsoSystem.Api.Common;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Infrastructure.JsonStorage;
using ZU.IsoSystem.Api.Models.Configuration;
using ZU.IsoSystem.Api.Services;
using ZU.IsoSystem.Api.Services.Security;
using ZU.IsoSystem.Api.Services.Storage;
using ZU.IsoSystem.Api.Services.Validation;

var builder = WebApplication.CreateBuilder(args);

// 1. Native JSON Storage Engine (zero PostgreSQL runtime dependency)
builder.Services.Configure<JsonStorageOptions>(builder.Configuration.GetSection(JsonStorageOptions.SectionName));
builder.Services.AddSingleton<IJsonConcurrencyManager, JsonConcurrencyManager>();
builder.Services.AddSingleton<IJsonIntegrityValidator, JsonIntegrityValidator>();
builder.Services.AddSingleton<IJsonRecoveryService, JsonRecoveryService>();
builder.Services.AddSingleton<IJsonStore, FileSystemJsonStore>();
builder.Services.AddSingleton<IJsonTransactionManager, JsonTransactionManager>();
builder.Services.AddSingleton<IJsonBackupService, JsonBackupService>();
builder.Services.AddScoped<IJsonUnitOfWork, JsonUnitOfWork>();
builder.Services.AddScoped(typeof(IJsonRepository<>), typeof(JsonRepository<>));
builder.Services.AddScoped<IsoDbContext, JsonIsoDbContext>();

// 2. Application Services & Evidence Configuration
builder.Services.Configure<EvidenceSettings>(builder.Configuration.GetSection("EvidenceSettings"));
builder.Services.AddOptions<EvidenceSettings>()
    .PostConfigure<IOptions<JsonStorageOptions>, IHostEnvironment>((options, jsonOpts, hostEnv) =>
    {
        if (string.IsNullOrWhiteSpace(options.EvidenceRootPath) ||
            string.Equals(options.EvidenceRootPath.Trim(), "storage/evidence", StringComparison.OrdinalIgnoreCase))
        {
            options.EvidenceRootPath = Path.Combine(
                jsonOpts.Value.ResolveEffectiveRootPath(hostEnv.ContentRootPath),
                "attachments");
        }
    });
builder.Services.Configure<SecurityScannerDatabaseSettings>(options =>
{
    builder.Configuration.GetSection("SecurityScannerDatabaseSettings").Bind(options);
});
builder.Services.Configure<AiServiceSettings>(builder.Configuration.GetSection("AiServiceSettings"));
builder.Services.Configure<V1WorkspaceSettings>(builder.Configuration.GetSection("V1WorkspaceSettings"));
builder.Services.Configure<UniversityScannerHttpIntegrationSettings>(
    builder.Configuration.GetSection("UniversityScannerHttpIntegration"));
builder.Services.Configure<ZU.IsoSystem.Api.Services.Compliance.InstitutionalCompliancePolicyOptions>(
    builder.Configuration.GetSection("InstitutionalCompliancePolicy"));
builder.Services.Configure<InstitutionalAuthorizationSettings>(
    builder.Configuration.GetSection("InstitutionalAuthorization"));
builder.Services.Configure<CorsSettings>(
    builder.Configuration.GetSection("CorsSettings"));
builder.Services.Configure<HostingSecuritySettings>(
    builder.Configuration.GetSection("HostingSecurity"));
builder.Services.AddSingleton<ZU.IsoSystem.Api.Services.Compliance.IInstitutionalCompliancePolicy, ZU.IsoSystem.Api.Services.Compliance.InstitutionalCompliancePolicy>();
builder.Services.AddSingleton<IEvidenceStorageProvider, LocalFileSystemStorageProvider>();
builder.Services.AddScoped<IFileValidator, FileValidator>();
builder.Services.AddScoped<IAuthoritativeSecurityScanGateway, JsonAuthoritativeSecurityScanGateway>();
builder.Services.AddScoped<ISubmissionAttachmentSecurityScanGateway, JsonAuthoritativeSecurityScanGateway>();
builder.Services.AddScoped<IEvidenceService, EvidenceService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IQualityOfficerService, QualityOfficerService>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<ICapService, CapService>();
builder.Services.AddScoped<IPolicyService, PolicyService>();
builder.Services.AddSingleton<IAiServiceCircuitBreaker, AiServiceCircuitBreaker>();
builder.Services.AddHttpClient<IAiAnalysisClient, AiAnalysisClient>((sp, client) =>
{
    var aiCfg = builder.Configuration.GetSection("AiServiceSettings").Get<AiServiceSettings>() ?? new AiServiceSettings();
    if (AiAnalysisClient.TryValidateLoopbackBaseUri(aiCfg.BaseUrl, out var validBaseUri, out _) && validBaseUri != null)
    {
        client.BaseAddress = validBaseUri;
    }
    // Enforce per-operation cancellation timeouts inside AiAnalysisClient so connect vs /health vs /analyze-audit timeouts stay distinct.
    client.Timeout = Timeout.InfiniteTimeSpan;
})
.ConfigurePrimaryHttpMessageHandler(sp =>
{
    var aiCfg = builder.Configuration.GetSection("AiServiceSettings").Get<AiServiceSettings>() ?? new AiServiceSettings();
    return new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromSeconds(Math.Clamp(aiCfg.ConnectTimeoutSeconds, 1, 30)),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2)
    };
});
builder.Services.AddScoped<IAiAdvisoryService, AiAdvisoryService>();
builder.Services.AddScoped<IAuditReportService, AuditReportService>();
builder.Services.AddScoped<IInstitutionalChecklistService, InstitutionalChecklistService>();
builder.Services.AddScoped<ZU.IsoSystem.Api.Services.Compliance.ILegacyAuditChecklistBackfillService, ZU.IsoSystem.Api.Services.Compliance.LegacyAuditChecklistBackfillService>();
builder.Services.AddScoped<ZU.IsoSystem.Api.Services.Compliance.IV2CatalogueImportService, ZU.IsoSystem.Api.Services.Compliance.V2CatalogueImportService>();
builder.Services.AddScoped<IResourceAuthorizationService, ResourceAuthorizationService>();
builder.Services.AddScoped<ISubmissionService, SubmissionService>();
builder.Services.AddScoped<IHealthCenterRepService, HealthCenterRepService>();
builder.Services.AddScoped<IUnitRepresentativeService, UnitRepresentativeService>();

// 3. JWT Authentication & Authorization Configuration
var rawJwtSecret = builder.Configuration["JwtSettings:SecretKey"] 
    ?? Environment.GetEnvironmentVariable("JWT_SECRET_KEY");

if (string.IsNullOrWhiteSpace(rawJwtSecret))
{
    var envName = builder.Environment.EnvironmentName;
    throw new InvalidOperationException(
        $"FATAL CONFIGURATION ERROR: JWT signing secret is missing or empty in environment '{envName}'. " +
        "Configure 'JwtSettings:SecretKey' in configuration/User Secrets or set the 'JWT_SECRET_KEY' environment variable. " +
        "Hardcoded fallback secrets are strictly prohibited.");
}

var jwtSecretKey = rawJwtSecret.Trim();

if (jwtSecretKey.Length < 32 || Encoding.UTF8.GetByteCount(jwtSecretKey) < 32)
{
    var envName = builder.Environment.EnvironmentName;
    throw new InvalidOperationException(
        $"FATAL CONFIGURATION ERROR: JWT signing secret is insecure in environment '{envName}'. " +
        "The secret key must be at least 32 characters (256 bits) long for HMAC-SHA256 signing.");
}

var jwtIssuer = builder.Configuration["JwtSettings:Issuer"] ?? "ZU-ISO-System";
var jwtAudience = builder.Configuration["JwtSettings:Audience"] ?? "ZU-ISO-System-Clients";

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecretKey)),
        ValidateIssuer = true,
        ValidIssuer = jwtIssuer,
        ValidateAudience = true,
        ValidAudience = jwtAudience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30),
        RequireExpirationTime = true
    };
    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            if (context.Principal?.Identity is not ClaimsIdentity identity)
            {
                return;
            }

            // Skip DB role lookup ONLY on health probes so /api/v1/health/details can still report 503/403 when DB is offline.
            if (context.Request.Path.StartsWithSegments("/api/v1/health", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            void ReplaceRoleClaims(IEnumerable<string> rolesToAssign, bool isActiveUser)
            {
                var existingRoleClaims = identity.FindAll(ClaimTypes.Role)
                    .Concat(identity.FindAll(identity.RoleClaimType))
                    .Concat(identity.FindAll("role"))
                    .Distinct()
                    .ToList();

                foreach (var claim in existingRoleClaims)
                {
                    identity.TryRemoveClaim(claim);
                }

                if (!isActiveUser)
                {
                    identity.AddClaim(new Claim("zu_user_active", "false"));
                    return;
                }

                foreach (var role in rolesToAssign.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    identity.AddClaim(new Claim(identity.RoleClaimType, role));
                }
            }

            var userIdRaw = identity.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? identity.FindFirst("sub")?.Value;

            if (!Guid.TryParse(userIdRaw, out var userId))
            {
                // Preserve only dedicated machine scanner role claim (still rejected unless dedicated auth scheme succeeds)
                var hasScannerRole = identity.Claims.Any(c =>
                    (c.Type == ClaimTypes.Role || c.Type == identity.RoleClaimType || string.Equals(c.Type, "role", StringComparison.OrdinalIgnoreCase))
                    && string.Equals(c.Value, AuthService.ReservedScannerServiceRole, StringComparison.OrdinalIgnoreCase));

                ReplaceRoleClaims(
                    hasScannerRole ? new[] { AuthService.ReservedScannerServiceRole } : Array.Empty<string>(),
                    isActiveUser: true);
                return;
            }

            var db = context.HttpContext.RequestServices.GetRequiredService<IsoDbContext>();
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null || !user.IsActive)
            {
                ReplaceRoleClaims(Array.Empty<string>(), isActiveUser: false);
                return;
            }

            var activeRoles = await db.UserRoleAssignments
                .AsNoTracking()
                .Where(r => r.UserId == userId && r.RevokedAtUtc == null)
                .Select(r => r.RoleName)
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Distinct()
                .ToListAsync();

            ReplaceRoleClaims(activeRoles, isActiveUser: true);
        }
    };
});

builder.Services.AddAuthorization(options =>
{
    options.DefaultPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireAssertion(ctx =>
            !ctx.User.HasClaim("zu_user_active", "false")
            && ctx.User.Claims.Any(c =>
                c.Type == ClaimTypes.Role && !string.IsNullOrWhiteSpace(c.Value)))
        .Build();
});

// 4. Environment-Specific CORS & Proxy/HTTPS Security Configuration
var corsSettings = builder.Configuration.GetSection("CorsSettings").Get<CorsSettings>() ?? new CorsSettings();
var configuredCorsOrigins = (corsSettings.AllowedOrigins ?? Array.Empty<string>())
    .Select(o => o?.Trim())
    .Where(o => !string.IsNullOrWhiteSpace(o))
    .Cast<string>()
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

if (!builder.Environment.IsDevelopment() &&
    configuredCorsOrigins.Any(o => o == "*"))
{
    throw new InvalidOperationException(
        "FATAL CONFIGURATION ERROR: Wildcard '*' CORS origin is strictly prohibited outside Development.");
}

var configuredJsonStorage = builder.Configuration.GetSection(JsonStorageOptions.SectionName).Get<JsonStorageOptions>()
    ?? new JsonStorageOptions();

if (configuredJsonStorage.AllowMultiInstance)
{
    throw new InvalidOperationException(
        "FATAL CONFIGURATION ERROR: JsonStorage:AllowMultiInstance=true is unsupported for local single-process JSON storage.");
}

if (string.IsNullOrWhiteSpace(configuredJsonStorage.SchemaVersion))
{
    throw new InvalidOperationException(
        "FATAL CONFIGURATION ERROR: JsonStorage:SchemaVersion must be a non-empty semantic version.");
}

if (!builder.Environment.IsDevelopment())
{
    if (!string.Equals(configuredJsonStorage.FormatVersion, JsonStorageOptions.DefaultFormatVersion, StringComparison.Ordinal))
    {
        throw new InvalidOperationException(
            $"FATAL CONFIGURATION ERROR: Unsupported JsonStorage:FormatVersion '{configuredJsonStorage.FormatVersion}' in environment '{builder.Environment.EnvironmentName}'.");
    }
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        if (configuredCorsOrigins.Length > 0)
        {
            policy.WithOrigins(configuredCorsOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        }
    });
});

var hostingSecurity = builder.Configuration.GetSection("HostingSecurity").Get<HostingSecuritySettings>()
    ?? new HostingSecuritySettings();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = Math.Clamp(hostingSecurity.ForwardedHeaders.ForwardLimit, 1, 5);
    options.RequireHeaderSymmetry = false;

    // Clear built-in defaults and trust only explicitly configured proxy IPs/CIDRs.
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Clear();

    foreach (var proxyRaw in hostingSecurity.ForwardedHeaders.KnownProxies ?? Array.Empty<string>())
    {
        if (string.IsNullOrWhiteSpace(proxyRaw)) continue;
        if (!IPAddress.TryParse(proxyRaw.Trim(), out var ip))
        {
            throw new InvalidOperationException(
                $"FATAL CONFIGURATION ERROR: Invalid IP address in HostingSecurity:ForwardedHeaders:KnownProxies: '{proxyRaw}'.");
        }
        options.KnownProxies.Add(ip);
    }

    foreach (var cidrRaw in hostingSecurity.ForwardedHeaders.KnownNetworks ?? Array.Empty<string>())
    {
        if (string.IsNullOrWhiteSpace(cidrRaw)) continue;
        if (!System.Net.IPNetwork.TryParse(cidrRaw.Trim(), out var network))
        {
            throw new InvalidOperationException(
                $"FATAL CONFIGURATION ERROR: Invalid CIDR network in HostingSecurity:ForwardedHeaders:KnownNetworks: '{cidrRaw}'.");
        }
        options.KnownIPNetworks.Add(network);
    }
});

if (!builder.Environment.IsDevelopment())
{
    builder.Services.AddHsts(options =>
    {
        options.Preload = false;
        options.IncludeSubDomains = true;
        options.MaxAge = TimeSpan.FromDays(365);
    });
}

if (hostingSecurity.EnforceHttpsRedirection)
{
    builder.Services.AddHttpsRedirection(options =>
    {
        options.RedirectStatusCode = StatusCodes.Status308PermanentRedirect;
        options.HttpsPort = hostingSecurity.HttpsPort ?? 443;
    });
}

// 5. Controllers with JSON Options
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHsts();
}

if (hostingSecurity.EnforceHttpsRedirection)
{
    app.UseHttpsRedirection();
}

app.UseCors("AllowFrontend");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Initialize native JSON storage engine, recover interrupted WAL journals, and bootstrap empty store if configured
using (var startupScope = app.Services.CreateScope())
{
    var dbContext = startupScope.ServiceProvider.GetRequiredService<IsoDbContext>();
    var offlineSimulated = builder.Configuration["ConnectionStrings:IsoDatabase"]?
        .Contains("offline_test_db", StringComparison.OrdinalIgnoreCase) == true;

    if (dbContext.IsJsonStorage && !offlineSimulated)
    {
        var jsonStore = startupScope.ServiceProvider.GetRequiredService<IJsonStore>();
        var jsonOptions = startupScope.ServiceProvider.GetRequiredService<IOptions<JsonStorageOptions>>().Value;
        var startupLogger = startupScope.ServiceProvider.GetRequiredService<ILogger<Program>>();

        await jsonStore.EnsureInitializedAsync();

        if (args.Any(a => string.Equals(a, "--init-production-db", StringComparison.OrdinalIgnoreCase)))
        {
            var initialPassword = Environment.GetEnvironmentVariable("ZU_PROD_BOOTSTRAP_PASSWORD");
            if (string.IsNullOrWhiteSpace(initialPassword))
            {
                throw new InvalidOperationException(
                    "ZU_PROD_BOOTSTRAP_PASSWORD must be set when running --init-production-db.");
            }

            var prodDb = startupScope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var hasher = new Microsoft.AspNetCore.Identity.PasswordHasher<ZU.IsoSystem.Api.Models.Entities.User>();
            var v2Importer = startupScope.ServiceProvider.GetService<ZU.IsoSystem.Api.Services.Compliance.IV2CatalogueImportService>();
            var (unitsAdded, usersAdded, catalogueActivated) = await ZU.IsoSystem.Api.Services.Security.ProductionInstitutionalBootstrapper.BootstrapAsync(
                prodDb,
                hasher,
                initialPassword,
                v2Importer);

            startupLogger.LogInformation(
                "Production Native JSON DB initialized at '{Root}': UnitsAdded={UnitsAdded}, UsersAdded={UsersAdded}, CatalogueActivated={CatalogueActivated}, TotalUsers={TotalUsers}, TotalUnits={TotalUnits}.",
                jsonStore.StorageRootPath,
                unitsAdded,
                usersAdded,
                catalogueActivated,
                jsonStore.CommittedState.Users.Count,
                jsonStore.CommittedState.OrganizationalUnits.Count);
            return;
        }

        if (jsonStore.CommittedState.Users.Count == 0 &&
            app.Environment.IsDevelopment() &&
            string.Equals(Environment.GetEnvironmentVariable("ZU_ALLOW_DEV_USER_SEED"), "true", StringComparison.OrdinalIgnoreCase))
        {
            var devSeedDb = startupScope.ServiceProvider.GetRequiredService<IsoDbContext>();
            ZU.IsoSystem.Api.Services.Security.DevelopmentBaselineFixtureSeeder.SeedIntoIsolatedEnvironment(devSeedDb, app.Environment);
        }

        if (jsonOptions.AutoSeedInstitutionalCatalog)
        {
            var startupDb = startupScope.ServiceProvider.GetRequiredService<IsoDbContext>();
            var presidency = await startupDb.OrganizationalUnits.FirstOrDefaultAsync(u =>
                u.Id == Guid.Parse("11111111-1111-1111-1111-111111111111") ||
                u.Code == "PRESIDENCY");
            if (presidency != null)
            {
                var existingCodes = (await startupDb.OrganizationalUnits.Select(u => u.Code).ToListAsync())
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var addedV2Units = false;
                foreach (var v2Unit in ZU.IsoSystem.Api.Services.Compliance.EntityScopeResolver.CreateAllMissingV2Units(presidency.Id, DateTime.UtcNow))
                {
                    if (!existingCodes.Contains(v2Unit.Code))
                    {
                        startupDb.OrganizationalUnits.Add(v2Unit);
                        addedV2Units = true;
                    }
                }
                if (addedV2Units)
                {
                    await startupDb.SaveChangesAsync();
                }

                if (app.Environment.IsDevelopment())
                {
                    var devSeedHash = (await startupDb.Users.AsNoTracking()
                        .Where(u => !string.IsNullOrEmpty(u.PasswordHash))
                        .Select(u => u.PasswordHash)
                        .FirstOrDefaultAsync())
                        ?? "AQAAAAIAAYagAAAAEHPtTWAT/kTWwaf37ZYNVPjYOQj+pdqq0789LTTJSBDwQbrMymaNZpd13mO/LGI+Ew==";

                    await ZU.IsoSystem.Api.Services.Security.SyntheticV2TestUsers.SeedIntoIsolatedEnvironmentAsync(
                        startupDb,
                        app.Environment,
                        devSeedHash);
                }
            }

            if (!JsonStorageOptions.IsRunningUnderTestRunner())
            {
                var v2ChecklistExists = await startupDb.InstitutionalChecklists
                    .AsNoTracking()
                    .AnyAsync(c => c.ChecklistCode == ZU.IsoSystem.Api.Services.Compliance.V2CatalogueImportService.TargetChecklistCode
                        && c.Version == ZU.IsoSystem.Api.Services.Compliance.V2CatalogueImportService.TargetVersion
                        && c.IsActive);

                if (!v2ChecklistExists)
                {
                    var activeQmUserId = await startupDb.UserRoleAssignments
                        .AsNoTracking()
                        .Where(r => r.RoleName == ZU.IsoSystem.Api.Services.Security.QualityManagerAuthorizationGuard.QualityManagerRole && r.RevokedAtUtc == null)
                        .Select(r => r.UserId)
                        .FirstOrDefaultAsync();

                    if (activeQmUserId != Guid.Empty)
                    {
                        var v2Importer = startupScope.ServiceProvider.GetService<ZU.IsoSystem.Api.Services.Compliance.IV2CatalogueImportService>();
                        if (v2Importer != null)
                        {
                            var dryRun = await v2Importer.RunDryRunAsync();
                            if (dryRun.SourceValidationPassed && dryRun.ActivationGatePassed)
                            {
                                await v2Importer.ExecuteApprovedImportAndActivationAsync(
                                    new ZU.IsoSystem.Api.Services.Compliance.V2CatalogueImportApprovalRequest
                                    {
                                        ExplicitlyApproved = true,
                                        ExpectedDryRunFingerprint = dryRun.DryRunFingerprint,
                                        ApprovingUserId = activeQmUserId
                                    });
                                startupLogger.LogInformation(
                                    "Activated official university-wide V2 audit catalogue ({ChecklistCode}) for all 23 operational entities.",
                                    ZU.IsoSystem.Api.Services.Compliance.V2CatalogueImportService.TargetChecklistCode);
                            }
                        }
                    }
                }
            }
        }

        startupLogger.LogInformation(
            "ZU-ISO-System active storage engine: JSON (Root='{Root}', Schema='{Schema}', Users={Users}, Audits={Audits}).",
            jsonStore.StorageRootPath,
            jsonStore.Manifest.SchemaVersion,
            jsonStore.CommittedState.Users.Count,
            jsonStore.CommittedState.Audits.Count);
    }
}

app.Run();

public partial class Program { }
