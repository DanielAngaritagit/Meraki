namespace ECommerce.Application.DTOs;

public class CheckoutViewDto
{
    public CarritoResumenDto Carrito { get; set; } = new();
    public IReadOnlyList<DireccionEnvioDto> Direcciones { get; set; } = [];
    public decimal CostoEnvio { get; set; }

    /// <summary>Subtotal + IVA (del carrito) + CostoEnvio.</summary>
    public decimal TotalConEnvio { get; set; }

    /// <summary>Minutos que dura la reserva temporal de stock mientras se completa el checkout.</summary>
    public int MinutosReserva { get; set; }

    /// <summary>Si no es null, la reserva de stock falló (caso raro de carrera) y el checkout no puede confirmarse todavía.</summary>
    public string? ErrorReserva { get; set; }
}
