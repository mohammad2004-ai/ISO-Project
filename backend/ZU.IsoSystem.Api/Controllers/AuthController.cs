using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ZU.IsoSystem.Api.Models.DTOs;
using ZU.IsoSystem.Api.Services;

namespace ZU.IsoSystem.Api.Controllers
{
    [ApiController]
    [Route("api/v1/auth")]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;
        private readonly IWebHostEnvironment _env;

        public AuthController(IAuthService authService, IWebHostEnvironment env)
        {
            _authService = authService;
            _env = env;
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequestDto request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.EmployeeNumber) || string.IsNullOrWhiteSpace(request.Password))
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = "INVALID_REQUEST",
                    Message = "الرقم الوظيفي وكلمة المرور مطلوبان لتسجيل الدخول."
                });
            }

            request.EmployeeNumber = request.EmployeeNumber.Trim();

            if (!System.Text.RegularExpressions.Regex.IsMatch(request.EmployeeNumber, @"^\d{4,6}$"))
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = "INVALID_EMPLOYEE_NUMBER_FORMAT",
                    Message = "الرقم الوظيفي يجب أن يتكون من 4 إلى 6 أرقام."
                });
            }

            var result = await _authService.AuthenticateUserAsync(request);

            if (result == null)
            {
                return Unauthorized(new ErrorResponseDto
                {
                    ErrorCode = "INVALID_CREDENTIALS",
                    Message = "بيانات الاعتماد غير صحيحة. يرجى التحقق من الرقم الوظيفي وكلمة المرور."
                });
            }

            return Ok(result);
        }

        [HttpPost("dev-login")]
        public async Task<IActionResult> DevLogin([FromBody] DevLoginRequestDto request)
        {
            // Strictly reject if not running in Development environment
            if (!_env.IsDevelopment())
            {
                return NotFound();
            }

            if (request == null || string.IsNullOrWhiteSpace(request.Username))
            {
                return BadRequest(new ErrorResponseDto
                {
                    ErrorCode = "INVALID_REQUEST",
                    Message = "Username is required for authentication."
                });
            }

            var devSecretHeader = Request.Headers["X-Dev-Secret"].ToString();
            var result = await _authService.AuthenticateDevUserAsync(request, devSecretHeader);

            if (result == null)
            {
                return Unauthorized(new ErrorResponseDto
                {
                    ErrorCode = "AUTH_FAILED",
                    Message = "Authentication failed. Invalid credentials or invalid development secret."
                });
            }

            return Ok(result);
        }

        [Authorize]
        [HttpGet("me")]
        public async Task<IActionResult> GetCurrentUser()
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userIdStr) || !Guid.TryParse(userIdStr, out var userId))
            {
                return Unauthorized();
            }

            var isActive = await _authService.IsUserActiveAsync(userId);
            if (!isActive)
            {
                return Forbid();
            }

            var assignedUnitId = await _authService.GetActiveOfficerUnitIdAsync(userId);
            string? assignedUnitCode = null;
            string? assignedUnitNameAr = null;
            string? assignedUnitNameEn = null;
            if (assignedUnitId.HasValue)
            {
                var unitMeta = await HttpContext.RequestServices
                    .GetRequiredService<ZU.IsoSystem.Api.Data.IsoDbContext>()
                    .OrganizationalUnits
                    .AsNoTracking()
                    .Where(u => u.Id == assignedUnitId.Value)
                    .Select(u => new { u.Code, u.NameAr, u.NameEn })
                    .FirstOrDefaultAsync();
                if (unitMeta != null)
                {
                    assignedUnitCode = unitMeta.Code;
                    assignedUnitNameAr = unitMeta.NameAr;
                    assignedUnitNameEn = unitMeta.NameEn;
                }
            }

            return Ok(new
            {
                UserId = userId,
                FullName = User.FindFirstValue(ClaimTypes.Name),
                EmployeeNumber = User.FindFirstValue("employee_number"),
                Roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList(),
                AssignedUnitId = assignedUnitId,
                AssignedUnitCode = assignedUnitCode,
                AssignedUnitNameAr = assignedUnitNameAr,
                AssignedUnitNameEn = assignedUnitNameEn
            });
        }
    }
}

