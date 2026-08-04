namespace ECommerce.Application.DTOs.Admin;

/// <summary>Vista completa de un producto para el panel admin — incluye inactivos y campos internos.</summary>
public class ProductoAdminDto
{
    public int Id { get; set; }
    public string SKU { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string? ImagenUrl { get; set; }
    public decimal PrecioBase { get; set; }
    public decimal PorcentajeIVA { get; set; }
    public int CategoriaId { get; set; }
    public string CategoriaNombre { get; set; } = string.Empty;
    public int MarcaId { get; set; }
    public string MarcaNombre { get; set; } = string.Empty;
    public int StockDisponible { get; set; }
    public int StockMinimo { get; set; }
    public int StockReservado { get; set; }
    public bool StockBajoMinimo { get; set; }
    public bool Activo { get; set; }

    /// <summary>Token de concurrencia optimista (xmin de PostgreSQL) — viaja como hidden field en el form de edición.</summary>
    public uint Version { get; set; }
}
