using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ZU.IsoSystem.Api.Data;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api/v1/audit-cycles")]
    public class AuditCyclesController : ControllerBase
    {
        private readonly IsoDbContext _db;

        public AuditCyclesController(IsoDbContext db)
        {
            _db = db;
        }

        [HttpGet]
        public async Task<ActionResult<List<AuditCycleDto>>> GetAuditCycles()
        {
            var cycles = await _db.AuditCycles
                .OrderByDescending(c => c.StartDate)
                .Select(c => new AuditCycleDto
                {
                    Id = c.Id,
                    Code = c.Code,
                    NameAr = c.NameAr,
                    NameEn = c.NameEn,
                    StartDate = c.StartDate,
                    EndDate = c.EndDate,
                    IsActive = c.IsActive
                })
                .ToListAsync();

            return Ok(cycles);
        }
    }
}

