using ECommerce.Application.DTOs;

namespace ECommerce.Application.Interfaces;

public interface IPedidoService
{
    /// <summary>Null si el carrito del usuario está vacío (no hay nada que hacer checkout).</summary>
    Task<CheckoutViewDto?> ObtenerCheckoutAsync(string usuarioId, CancellationToken ct = default);

    Task<ResultadoOperacion> AgregarDireccionAsync(string usuarioId, DireccionEnvioFormDto dto, CancellationToken ct = default);

    /// <summary>Arma el pedido y lo deja en PendientePago; UrlPago (en el ResultadoOperacion) es a dónde redirigir al comprador para pagar de verdad.</summary>
    Task<ResultadoOperacion> ConfirmarCompraAsync(string usuarioId, ConfirmarCheckoutRequest request, string urlRetorno, CancellationToken ct = default);

    /// <summary>
    /// Aplica el resultado real de un pago de Wompi (aprobado o rechazado) a un pedido en PendientePago.
    /// Idempotente: si el pedido ya no está en PendientePago, no hace nada (evita duplicar efectos
    /// cuando el webhook y el regreso del navegador llegan los dos).
    /// </summary>
    Task<ResultadoOperacion> ProcesarResultadoPagoAsync(string numeroPedido, bool aprobado, string referenciaTransaccion, string? medioPago, CancellationToken ct = default);

    Task<IReadOnlyList<PedidoResumenDto>> ObtenerPedidosDeUsuarioAsync(string usuarioId, CancellationToken ct = default);

    /// <summary>Si esAdmin es false, devuelve null cuando el pedido no le pertenece al usuario.</summary>
    Task<PedidoDetalleDto?> ObtenerDetalleAsync(int pedidoId, string usuarioId, bool esAdmin, CancellationToken ct = default);

    Task<IReadOnlyList<PedidoResumenDto>> ListarTodosAsync(CancellationToken ct = default);

    Task<ResultadoOperacion> CambiarEstadoAsync(CambiarEstadoRequest request, CancellationToken ct = default);

    /// <summary>Cancela un pedido propio del usuario, si el estado actual todavía lo permite (antes de Enviado). Devuelve el stock.</summary>
    Task<ResultadoOperacion> CancelarAsync(string usuarioId, int pedidoId, CancellationToken ct = default);
}
