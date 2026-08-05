using ECommerce.Application.DTOs;

namespace ECommerce.Application.Interfaces;

public interface IPedidoService
{
    /// <summary>Null si el carrito del usuario está vacío (no hay nada que hacer checkout).</summary>
    Task<CheckoutViewDto?> ObtenerCheckoutAsync(string usuarioId, CancellationToken ct = default);

    Task<ResultadoOperacion> AgregarDireccionAsync(string usuarioId, DireccionEnvioFormDto dto, CancellationToken ct = default);

    Task<ResultadoOperacion> ConfirmarCompraAsync(string usuarioId, ConfirmarCheckoutRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<PedidoResumenDto>> ObtenerPedidosDeUsuarioAsync(string usuarioId, CancellationToken ct = default);

    /// <summary>Si esAdmin es false, devuelve null cuando el pedido no le pertenece al usuario.</summary>
    Task<PedidoDetalleDto?> ObtenerDetalleAsync(int pedidoId, string usuarioId, bool esAdmin, CancellationToken ct = default);

    Task<IReadOnlyList<PedidoResumenDto>> ListarTodosAsync(CancellationToken ct = default);

    Task<ResultadoOperacion> CambiarEstadoAsync(CambiarEstadoRequest request, CancellationToken ct = default);

    /// <summary>Cancela un pedido propio del usuario, si el estado actual todavía lo permite (antes de Enviado). Devuelve el stock.</summary>
    Task<ResultadoOperacion> CancelarAsync(string usuarioId, int pedidoId, CancellationToken ct = default);
}
