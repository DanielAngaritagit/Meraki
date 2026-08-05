namespace ECommerce.Application.DTOs;

public class ProductoListItemDto
{
    public int Id { get; set; }
    public string SKU { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string? ImagenUrl { get; set; }

    /// <summary>Precio final a pagar, IVA incluido — es el que debe mostrarse como precio anunciado (Ley 1480).</summary>
    public decimal PrecioConIVA { get; set; }

    public string CategoriaNombre { get; set; } = string.Empty;
    public string MarcaNombre { get; set; } = string.Empty;
    public bool StockBajoMinimo { get; set; }
    public bool Agotado { get; set; }

    public decimal? CalificacionPromedio { get; set; }
    public int CantidadResenas { get; set; }
}
