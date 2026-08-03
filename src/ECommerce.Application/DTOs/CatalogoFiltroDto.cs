namespace ECommerce.Application.DTOs;

public class CatalogoFiltroDto
{
    public string? Busqueda { get; set; }
    public int? CategoriaId { get; set; }
    public int? MarcaId { get; set; }
    public decimal? PrecioMin { get; set; }
    public decimal? PrecioMax { get; set; }
    public int Page { get; set; } = 1;
}
