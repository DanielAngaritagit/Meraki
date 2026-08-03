using ECommerce.Application.DTOs;

namespace ECommerce.Web.Models;

/// <summary>
/// Se pasa a la partial _CatalogoGrid: necesita el Filtro además del Resultado para poder
/// construir los links de paginación conservando categoría/marca/precio/búsqueda actuales.
/// </summary>
public class CatalogoGridViewModel
{
    public CatalogoFiltroDto Filtro { get; set; } = new();
    public PagedResult<ProductoListItemDto> Resultado { get; set; } = new();
}
