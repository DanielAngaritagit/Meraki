namespace ECommerce.Application.DTOs;

public class CarritoResumenDto
{
    public IReadOnlyList<CarritoItemDto> Items { get; init; } = [];

    /// <summary>Suma de subtotales sin IVA.</summary>
    public decimal Subtotal { get; init; }

    public decimal IVA { get; init; }

    /// <summary>Subtotal + IVA. El envío se calcula aparte en el checkout (Fase 3).</summary>
    public decimal Total { get; init; }

    public int CantidadTotalItems { get; init; }
}
