using ECommerce.Application.DTOs;

namespace ECommerce.Web.Models;

public class CatalogoIndexViewModel
{
    public CatalogoFiltroDto Filtro { get; set; } = new();
    public PagedResult<ProductoListItemDto> Resultado { get; set; } = new();
    public IReadOnlyList<FiltroOpcionDto> Categorias { get; set; } = [];
    public IReadOnlyList<FiltroOpcionDto> Marcas { get; set; } = [];
}
