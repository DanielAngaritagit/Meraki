using ECommerce.Application.DTOs;

namespace ECommerce.Application.Interfaces;

public interface IAdminDashboardService
{
    Task<DashboardResumenDto> ObtenerResumenAsync(CancellationToken ct = default);
}
