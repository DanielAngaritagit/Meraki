using ECommerce.Application.DTOs;

namespace ECommerce.Application.Interfaces;

public interface ICarritoService
{
    Task<CarritoResumenDto> ObtenerParaUsuarioAsync(string usuarioId, CancellationToken ct = default);
    Task<CarritoResumenDto> CotizarInvitadoAsync(IReadOnlyList<ItemCarritoInvitadoDto> itemsInvitado, CancellationToken ct = default);
    Task<CarritoResumenDto> AgregarAsync(string usuarioId, int productoId, int cantidad, CancellationToken ct = default);
    Task<CarritoResumenDto> ActualizarCantidadAsync(string usuarioId, int productoId, int cantidad, CancellationToken ct = default);
    Task<CarritoResumenDto> EliminarAsync(string usuarioId, int productoId, CancellationToken ct = default);
    Task<CarritoResumenDto> SincronizarAsync(string usuarioId, IReadOnlyList<ItemCarritoInvitadoDto> itemsInvitado, CancellationToken ct = default);
    Task<int> ContarItemsAsync(string usuarioId, CancellationToken ct = default);
}
