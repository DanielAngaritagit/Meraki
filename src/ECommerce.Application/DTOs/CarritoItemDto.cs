namespace ECommerce.Application.DTOs;

public class CarritoItemDto
{
    public int ProductoId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? ImagenUrl { get; set; }

    /// <summary>Precio unitario con IVA incluido, calculado con el precio actual del producto en BD.</summary>
    public decimal PrecioUnitarioConIVA { get; set; }

    public int Cantidad { get; set; }

    /// <summary>Total de la línea, IVA incluido (PrecioUnitarioConIVA * Cantidad).</summary>
    public decimal Subtotal { get; set; }

    /// <summary>Total de la línea sin IVA — se usa para armar el desglose del CarritoResumenDto.</summary>
    public decimal SubtotalSinIVA { get; set; }

    /// <summary>IVA de la línea (Subtotal - SubtotalSinIVA), respeta el % de IVA propio de cada producto.</summary>
    public decimal ValorIVA { get; set; }

    public int StockDisponible { get; set; }

    /// <summary>True si la cantidad tuvo que recortarse porque superaba el stock disponible.</summary>
    public bool CantidadAjustadaPorStock { get; set; }
}
