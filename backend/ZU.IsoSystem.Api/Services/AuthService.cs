using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Models.Entities;

namespace ZU.IsoSystem.Api.Services
{
    public class AuthService : IAuthService
    {
        public const string ReservedScannerServiceRole = "ROLE_SECURITY_SCANNER_SERVICE";

        private readonly IsoDbContext _db;
        private readonly IConfiguration _config;
        private readonly ILogger<AuthService> _logger;

        public AuthService(IsoDbContext db, IConfiguration config, ILogger<AuthService> logger)
        {
            _db = db;
            _config = config;
            _logger = logger;
        }

        public async Task<AuthTokenResponseDto?> AuthenticateUserAsync(LoginRequestDto request)
        {
            if (string.IsNullOrWhiteSpace(request.EmployeeNumber) || string.IsNullOrWhiteSpace(request.Password))
            {
                return null;
            }

            var trimmedInput = request.EmployeeNumber.Trim();

            // 1. Retrieve active user by employee number OR username
            var user = await _db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.IsActive && 
                    ((u.EmployeeNumber != null && u.EmployeeNumber == trimmedInput) || u.Username == trimmedInput));

            if (user == null || string.IsNullOrWhiteSpace(user.PasswordHash))
            {
                _logger.LogWarning("Authentication failed: User with identifier '{Identifier}' not found or has no password hash.", trimmedInput);
                return null;
            }

            // 2. Verify hashed password using ASP.NET Core Identity PasswordHasher
            var hasher = new PasswordHasher<User>();
            var verifyResult = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);

            if (verifyResult == PasswordVerificationResult.Failed)
            {
                _logger.LogWarning("Authentication failed: Invalid password supplied for user '{Username}'.", user.Username);
                return null;
            }

            // 3. Retrieve unrevoked roles and active unit assignment strictly from database
            var resolved = await ResolveActiveRolesAndUnitAsync(user.Id);
            if (resolved == null)
            {
                _logger.LogWarning("Authentication rejected: User '{Username}' has no active (unrevoked) role assignments in database.", user.Username);
                return null;
            }

            if (resolved.Value.Roles.Any(r => string.Equals(r, ReservedScannerServiceRole, StringComparison.OrdinalIgnoreCase)))
            {
                _logger.LogWarning("Security boundary rejection: User '{Username}' attempted human password login with machine-only role '{Role}'.",
                    user.Username, ReservedScannerServiceRole);
                return null;
            }

            // 4. Sign and issue JWT
            return GenerateAuthTokenResponse(user, resolved.Value.Roles, resolved.Value.AssignedUnitId, resolved.Value.AssignedUnitNameAr);
        }

        public async Task<AuthTokenResponseDto?> AuthenticateDevUserAsync(DevLoginRequestDto request, string? devSecretHeader)
        {
            // 1. Verify that Dev login is explicitly enabled
            var allowDevLogin = _config.GetValue<bool>("DevAuth:AllowDevLogin", false);
            if (!allowDevLogin)
            {
                var envAllow = Environment.GetEnvironmentVariable("DEV_AUTH_ALLOW");
                if (!string.Equals(envAllow, "true", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("Dev login attempt rejected: DevAuth:AllowDevLogin is disabled.");
                    return null;
                }
            }

            // 2. Verify dev secret from User Secrets / environment
            var configuredSecret = _config["DevAuth:Secret"] ?? Environment.GetEnvironmentVariable("DEV_AUTH_SECRET");
            if (string.IsNullOrWhiteSpace(configuredSecret))
            {
                _logger.LogError("Dev login cannot proceed: No DevAuth:Secret is configured.");
                return null;
            }

            var providedSecret = !string.IsNullOrWhiteSpace(devSecretHeader) ? devSecretHeader : request.DevSecret;
            if (string.IsNullOrWhiteSpace(providedSecret) || !string.Equals(configuredSecret, providedSecret, StringComparison.Ordinal))
            {
                _logger.LogWarning("Dev login rejected: Invalid dev secret supplied for username: {Username}", request.Username);
                return null;
            }

            // 3. Retrieve user from database with active status
            var user = await _db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Username == request.Username && u.IsActive);

            if (user == null)
            {
                _logger.LogWarning("Dev login rejected: User {Username} not found or inactive in database.", request.Username);
                return null;
            }

            // 4. Retrieve unrevoked roles and active unit assignment strictly from database
            var resolved = await ResolveActiveRolesAndUnitAsync(user.Id);
            if (resolved == null)
            {
                _logger.LogWarning("Dev login rejected: User {Username} has no active (unrevoked) role assignments in database.", request.Username);
                return null;
            }

            if (resolved.Value.Roles.Any(r => string.Equals(r, ReservedScannerServiceRole, StringComparison.OrdinalIgnoreCase)))
            {
                _logger.LogWarning("Security boundary rejection: Dev user '{Username}' attempted dev login with machine-only role '{Role}'.",
                    request.Username, ReservedScannerServiceRole);
                return null;
            }

            return GenerateAuthTokenResponse(user, resolved.Value.Roles, resolved.Value.AssignedUnitId, resolved.Value.AssignedUnitNameAr);
        }

        private async Task<(List<string> Roles, Guid? AssignedUnitId, string? AssignedUnitNameAr)?> ResolveActiveRolesAndUnitAsync(Guid userId)
        {
            var activeAssignments = await _db.UserRoleAssignments
                .AsNoTracking()
                .Where(r => r.UserId == userId && r.RevokedAtUtc == null)
                .OrderByDescending(r => r.AssignedAtUtc)
                .ToListAsync();

            var roles = activeAssignments
                .Select(r => r.RoleName)
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Distinct()
                .ToList();

            if (roles.Count == 0)
            {
                return null;
            }

            Guid? assignedUnitId = null;
            string? assignedUnitNameAr = null;

            if (roles.Contains("ROLE_QUALITY_OFFICER"))
            {
                var activeAppt = await _db.QualityOfficerAppointments
                    .Include(q => q.OrganizationalUnit)
                    .AsNoTracking()
                    .OrderByDescending(q => q.EffectiveFromUtc)
                    .FirstOrDefaultAsync(q => q.NewOfficerUserId == userId
                        && q.AppointmentStatus == "Active"
                        && q.EffectiveToUtc == null);

                if (activeAppt != null)
                {
                    assignedUnitId = activeAppt.OrganizationalUnitId;
                    assignedUnitNameAr = activeAppt.OrganizationalUnit?.NameAr;
                }
            }

            if (!assignedUnitId.HasValue)
            {
                var scopedAssignment = activeAssignments.FirstOrDefault(a =>
                    a.OrganizationalUnitId.HasValue
                    && !string.Equals(a.RoleName, Security.QualityManagerAuthorizationGuard.QualityManagerRole, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(a.RoleName, "ROLE_LEAD_AUDITOR", StringComparison.OrdinalIgnoreCase));

                if (scopedAssignment?.OrganizationalUnitId is Guid unitId)
                {
                    assignedUnitId = unitId;
                    assignedUnitNameAr = await _db.OrganizationalUnits
                        .AsNoTracking()
                        .Where(u => u.Id == unitId)
                        .Select(u => u.NameAr)
                        .FirstOrDefaultAsync();
                }
            }

            return (roles, assignedUnitId, assignedUnitNameAr);
        }

        private AuthTokenResponseDto GenerateAuthTokenResponse(User user, List<string> roles, Guid? assignedUnitId, string? assignedUnitNameAr)
        {
            var rawSecretKey = _config["JwtSettings:SecretKey"] ?? Environment.GetEnvironmentVariable("JWT_SECRET_KEY");
            if (string.IsNullOrWhiteSpace(rawSecretKey))
            {
                _logger.LogError("Token generation failed: JwtSettings:SecretKey is missing or empty.");
                throw new InvalidOperationException("Server JWT configuration is invalid: signing secret is missing.");
            }

            var secretKey = rawSecretKey.Trim();
            if (secretKey.Length < 32 || Encoding.UTF8.GetByteCount(secretKey) < 32)
            {
                _logger.LogError("Token generation failed: JwtSettings:SecretKey is shorter than 32 characters (256 bits).");
                throw new InvalidOperationException("Server JWT configuration is invalid: signing secret must be at least 32 characters.");
            }

            var issuer = _config["JwtSettings:Issuer"] ?? "ZU-ISO-System";
            var audience = _config["JwtSettings:Audience"] ?? "ZU-ISO-System-Clients";
            var expiryMinutes = _config.GetValue<int>("JwtSettings:ExpiryMinutes", 30);
            var expiresAt = DateTime.UtcNow.AddMinutes(expiryMinutes);

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
            var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.FullNameAr),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            };

            if (!string.IsNullOrWhiteSpace(user.EmployeeNumber))
            {
                claims.Add(new Claim("employee_number", user.EmployeeNumber));
            }

            foreach (var role in roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

            if (assignedUnitId.HasValue)
            {
                claims.Add(new Claim("unit_id", assignedUnitId.Value.ToString()));
            }

            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(claims),
                Expires = expiresAt,
                Issuer = issuer,
                Audience = audience,
                SigningCredentials = credentials
            };

            var tokenHandler = new JwtSecurityTokenHandler();
            var token = tokenHandler.CreateToken(tokenDescriptor);
            var tokenString = tokenHandler.WriteToken(token);

            string? assignedUnitCode = null;
            string? assignedUnitNameEn = null;
            if (assignedUnitId.HasValue && _db?.OrganizationalUnits != null)
            {
                var unitMeta = _db.OrganizationalUnits
                    .AsNoTracking()
                    .Where(u => u.Id == assignedUnitId.Value)
                    .Select(u => new { u.Code, u.NameAr, u.NameEn })
                    .FirstOrDefault();
                if (unitMeta != null)
                {
                    assignedUnitCode = unitMeta.Code;
                    assignedUnitNameAr ??= unitMeta.NameAr;
                    assignedUnitNameEn = unitMeta.NameEn;
                }
            }

            return new AuthTokenResponseDto
            {
                AccessToken = tokenString,
                TokenType = "Bearer",
                ExpiresAtUtc = expiresAt,
                User = new UserProfileDto
                {
                    Id = user.Id,
                    Username = user.Username,
                    EmployeeNumber = user.EmployeeNumber,
                    FullNameAr = user.FullNameAr,
                    FullNameEn = user.FullNameEn,
                    Email = user.Email,
                    Roles = roles,
                    AssignedUnitId = assignedUnitId,
                    AssignedUnitCode = assignedUnitCode,
                    AssignedUnitNameAr = assignedUnitNameAr,
                    AssignedUnitNameEn = assignedUnitNameEn
                }
            };
        }

        public async Task<bool> IsUserActiveAsync(Guid userId)
        {
            return await _db.Users.AnyAsync(u => u.Id == userId && u.IsActive);
        }

        public async Task<Guid?> GetActiveOfficerUnitIdAsync(Guid userId)
        {
            if (!await IsUserActiveAsync(userId))
            {
                return null;
            }

            var hasActiveOfficerRole = await _db.UserRoleAssignments
                .AsNoTracking()
                .AnyAsync(r => r.UserId == userId
                    && r.RoleName == "ROLE_QUALITY_OFFICER"
                    && r.RevokedAtUtc == null);

            if (hasActiveOfficerRole)
            {
                var appt = await _db.QualityOfficerAppointments
                    .AsNoTracking()
                    .OrderByDescending(q => q.EffectiveFromUtc)
                    .FirstOrDefaultAsync(q => q.NewOfficerUserId == userId
                        && q.AppointmentStatus == "Active"
                        && q.EffectiveToUtc == null);

                if (appt != null)
                {
                    return appt.OrganizationalUnitId;
                }
            }

            var activeScopedUnit = await _db.UserRoleAssignments
                .AsNoTracking()
                .Where(r => r.UserId == userId
                    && r.RevokedAtUtc == null
                    && r.OrganizationalUnitId.HasValue
                    && r.RoleName != Security.QualityManagerAuthorizationGuard.QualityManagerRole
                    && r.RoleName != "ROLE_LEAD_AUDITOR")
                .OrderByDescending(r => r.AssignedAtUtc)
                .Select(r => r.OrganizationalUnitId)
                .FirstOrDefaultAsync();

            return activeScopedUnit;
        }
    }
}
