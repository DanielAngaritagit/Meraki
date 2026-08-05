namespace ECommerce.Application.DTOs;

public class ProductoDetalleDto
{
    public int Id { get; set; }
    public string SKU { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string? ImagenUrl { get; set; }

    public decimal PrecioBase { get; set; }
    public decimal PorcentajeIVA { get; set; }

    /// <summary>Valor del IVA en pesos (PrecioBase * PorcentajeIVA / 100), desglosado para cumplir Ley 1480.</summary>
    public decimal ValorIVA { get; set; }

    /// <summary>Precio final a pagar por unidad, IVA incluido.</summary>
    public decimal PrecioConIVA { get; set; }

    public string CategoriaNombre { get; set; } = string.Empty;
    public string MarcaNombre { get; set; } = string.Empty;
    public int StockDisponible { get; set; }
    public bool StockBajoMinimo { get; set; }
    public bool Agotado { get; set; }

    public decimal? CalificacionPromedio { get; set; }
    public int CantidadResenas { get; set; }
    public IReadOnlyList<ResenaDto> Resenas { get; set; } = [];

    /// <summary>True si el usuario autenticado compró este producto (pedido Pagado/Enviado/Entregado) y todavía no lo ha reseñado.</summary>
    public bool PuedeResenar { get; set; }
}
