using ECommerce.Application.DTOs;

namespace ECommerce.Application.Interfaces;

public interface IProductoService
{
    Task<PagedResult<ProductoListItemDto>> BuscarAsync(CatalogoFiltroDto filtro, CancellationToken ct = default);
    Task<ProductoDetalleDto?> ObtenerDetalleAsync(int id, string? usuarioId, CancellationToken ct = default);
    Task<IReadOnlyList<FiltroOpcionDto>> ObtenerCategoriasAsync(CancellationToken ct = default);
    Task<IReadOnlyList<FiltroOpcionDto>> ObtenerMarcasAsync(CancellationToken ct = default);
}
