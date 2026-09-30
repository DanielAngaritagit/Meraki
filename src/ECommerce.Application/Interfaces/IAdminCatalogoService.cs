using ECommerce.Application.DTOs;
using ECommerce.Application.DTOs.Admin;

namespace ECommerce.Application.Interfaces;

public interface IAdminCatalogoService
{
    // Productos
    Task<IReadOnlyList<ProductoAdminDto>> ListarProductosAsync(bool soloStockBajo = false, CancellationToken ct = default);
    Task<ProductoFormDto?> ObtenerProductoParaEditarAsync(int id, CancellationToken ct = default);
    Task<ResultadoOperacion> CrearProductoAsync(ProductoFormDto dto, CancellationToken ct = default);
    Task<ResultadoOperacion> ActualizarProductoAsync(ProductoFormDto dto, CancellationToken ct = default);
    Task<ResultadoOperacion> ToggleActivoProductoAsync(int id, CancellationToken ct = default);
    /// <summary>Borra físicamente un producto desactivado que nunca se vendió.</summary>
    Task<ResultadoOperacion> EliminarProductoAsync(int id, CancellationToken ct = default);

    // Categorías
    Task<IReadOnlyList<CategoriaAdminDto>> ListarCategoriasAsync(CancellationToken ct = default);
    Task<CategoriaFormDto?> ObtenerCategoriaParaEditarAsync(int id, CancellationToken ct = default);
    Task<ResultadoOperacion> CrearCategoriaAsync(CategoriaFormDto dto, CancellationToken ct = default);
    Task<ResultadoOperacion> ActualizarCategoriaAsync(CategoriaFormDto dto, CancellationToken ct = default);
    Task<ResultadoOperacion> ToggleActivaCategoriaAsync(int id, CancellationToken ct = default);

    // Marcas
    Task<IReadOnlyList<MarcaAdminDto>> ListarMarcasAsync(CancellationToken ct = default);
    Task<MarcaFormDto?> ObtenerMarcaParaEditarAsync(int id, CancellationToken ct = default);
    Task<ResultadoOperacion> CrearMarcaAsync(MarcaFormDto dto, CancellationToken ct = default);
    Task<ResultadoOperacion> ActualizarMarcaAsync(MarcaFormDto dto, CancellationToken ct = default);
    Task<ResultadoOperacion> ToggleActivaMarcaAsync(int id, CancellationToken ct = default);

    // Opciones para los <select> del formulario de producto (incluyen inactivas, para no romper productos ya asignados a ellas)
    Task<IReadOnlyList<FiltroOpcionDto>> ListarOpcionesCategoriaAsync(CancellationToken ct = default);
    Task<IReadOnlyList<FiltroOpcionDto>> ListarOpcionesMarcaAsync(CancellationToken ct = default);
    Task<IReadOnlyList<FiltroOpcionDto>> ListarOpcionesCategoriaPadreAsync(CancellationToken ct = default);
}
