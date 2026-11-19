using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ZU.IsoSystem.Api.Models.DTOs;

namespace ZU.IsoSystem.Api.Services
{
    public interface IQualityOfficerService
    {
        Task<List<QualityOfficerItemDto>> GetOfficersOverviewAsync();
        Task<List<AppointmentHistoryDto>> GetAppointmentHistoryAsync(Guid unitId);
        Task<List<CandidateUserDto>> GetCandidatesAsync(Guid unitId);
        Task<AppointmentHistoryDto> AppointOfficerAsync(AppointOfficerRequest request, Guid appointedByUserId);
        Task<AppointmentHistoryDto> RemoveOfficerAsync(RemoveOfficerRequest request, Guid removedByUserId);
    }
}

