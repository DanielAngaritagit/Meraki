using ECommerce.Application.DTOs;

namespace ECommerce.Application.Interfaces;

public interface IRetractoService
{
    Task<ResultadoOperacion> SolicitarAsync(string usuarioId, SolicitarRetractoRequest request, CancellationToken ct = default);

    Task<ResultadoOperacion> ResolverAsync(ResolverRetractoRequest request, CancellationToken ct = default);
}
