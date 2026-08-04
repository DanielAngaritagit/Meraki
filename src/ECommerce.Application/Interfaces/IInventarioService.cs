using ECommerce.Application.DTOs;

namespace ECommerce.Application.Interfaces;

public interface IInventarioService
{
    /// <summary>
    /// Refresca la reserva del usuario (libera cualquier reserva previa suya y crea una nueva) para
    /// los ítems dados. Falla sin reservar nada si algún ítem no tiene stock suficiente.
    /// </summary>
    Task<ResultadoOperacion> ReservarParaCheckoutAsync(string usuarioId, IReadOnlyList<ItemReservaDto> items, int minutosVigencia, CancellationToken ct = default);

    /// <summary>Libera las reservas activas del usuario sin convertirlas en venta (abandono de checkout).</summary>
    Task LiberarReservasDeUsuarioAsync(string usuarioId, CancellationToken ct = default);

    /// <summary>Libera todas las reservas cuya FechaExpiracion ya pasó. Devuelve cuántas se liberaron.</summary>
    Task<int> LiberarReservasExpiradasAsync(CancellationToken ct = default);
}
