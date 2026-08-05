namespace ECommerce.Domain.Entities;

public class Producto
{
    public int Id { get; set; }
    public string SKU { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;

    /// <summary>Precio sin IVA. El precio con IVA se calcula en el servicio de aplicación, nunca se persiste duplicado.</summary>
    public decimal PrecioBase { get; set; }

    /// <summary>Porcentaje de IVA aplicable (19 general, 5 reducido, 0 excluido) según Ley 1480 y normativa DIAN vigente.</summary>
    public decimal PorcentajeIVA { get; set; } = 19m;

    public int CategoriaId { get; set; }
    public Categoria Categoria { get; set; } = null!;

    public int MarcaId { get; set; }
    public Marca Marca { get; set; } = null!;

    public int StockDisponible { get; set; }
    public int StockMinimo { get; set; }
    public int StockReservado { get; set; }

    public string? ImagenUrl { get; set; }
    public bool Activo { get; set; } = true;
    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

    public ICollection<Resena> Resenas { get; set; } = new List<Resena>();

    public int StockParaVenta => StockDisponible - StockReservado;
    public bool StockBajoMinimo => StockDisponible <= StockMinimo;
}
