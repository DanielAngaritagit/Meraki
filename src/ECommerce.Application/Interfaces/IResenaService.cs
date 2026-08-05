using ECommerce.Application.DTOs;

namespace ECommerce.Application.Interfaces;

public interface IResenaService
{
    Task<ResultadoOperacion> CrearAsync(string usuarioId, CrearResenaRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<ResenaAdminDto>> ListarTodasAsync(CancellationToken ct = default);

    Task<ResultadoOperacion> EliminarAsync(int resenaId, CancellationToken ct = default);
}
