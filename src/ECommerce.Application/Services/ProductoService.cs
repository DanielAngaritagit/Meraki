using System.Globalization;
using System.Text;
using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Application.Services;

public class ProductoService : IProductoService
{
    private const int PageSize = 12;

    private static readonly EstadoPedido[] EstadosCompraValida =
        [EstadoPedido.Pagado, EstadoPedido.Enviado, EstadoPedido.Entregado];

    private readonly IUnitOfWork _unitOfWork;

    public ProductoService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<PagedResult<ProductoListItemDto>> BuscarAsync(CatalogoFiltroDto filtro, CancellationToken ct = default)
    {
        var query = AplicarFiltrosBasicos(_unitOfWork.Productos.Query().Where(p => p.Activo), filtro);

        if (!string.IsNullOrWhiteSpace(filtro.Busqueda))
        {
            var idsCoincidentes = await BuscarIdsPorTextoAsync(query, filtro.Busqueda, ct);
            query = query.Where(p => idsCoincidentes.Contains(p.Id));
        }

        var totalCount = await query.CountAsync(ct);

        var page = filtro.Page < 1 ? 1 : filtro.Page;

        var items = await query
            .OrderBy(p => p.Nombre)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .Select(p => new ProductoListItemDto
            {
                Id = p.Id,
                SKU = p.SKU,
                Nombre = p.Nombre,
                ImagenUrl = p.ImagenUrl,
                PrecioConIVA = Math.Round(p.PrecioBase * (1 + p.PorcentajeIVA / 100m), 0),
                CategoriaNombre = p.Categoria.Nombre,
                MarcaNombre = p.Marca.Nombre,
                StockBajoMinimo = p.StockDisponible <= p.StockMinimo,
                Agotado = p.StockDisponible - p.StockReservado <= 0,
                CalificacionPromedio = p.Resenas.Average(r => (decimal?)r.Calificacion),
                CantidadResenas = p.Resenas.Count
            })
            .ToListAsync(ct);

        return new PagedResult<ProductoListItemDto>
        {
            Items = items,
            Page = page,
            PageSize = PageSize,
            TotalCount = totalCount
        };
    }

    public async Task<ProductoDetalleDto?> ObtenerDetalleAsync(int id, string? usuarioId, CancellationToken ct = default)
    {
        return await _unitOfWork.Productos.Query()
            .Where(p => p.Id == id && p.Activo)
            .Select(p => new ProductoDetalleDto
            {
                Id = p.Id,
                SKU = p.SKU,
                Nombre = p.Nombre,
                Descripcion = p.Descripcion,
                ImagenUrl = p.ImagenUrl,
                PrecioBase = p.PrecioBase,
                PorcentajeIVA = p.PorcentajeIVA,
                ValorIVA = Math.Round(p.PrecioBase * p.PorcentajeIVA / 100m, 0),
                PrecioConIVA = Math.Round(p.PrecioBase * (1 + p.PorcentajeIVA / 100m), 0),
                CategoriaNombre = p.Categoria.Nombre,
                MarcaNombre = p.Marca.Nombre,
                StockDisponible = p.StockDisponible,
                StockBajoMinimo = p.StockDisponible <= p.StockMinimo,
                Agotado = p.StockDisponible - p.StockReservado <= 0,
                CalificacionPromedio = p.Resenas.Average(r => (decimal?)r.Calificacion),
                CantidadResenas = p.Resenas.Count,
                Resenas = p.Resenas
                    .OrderByDescending(r => r.FechaCreacion)
                    .Select(r => new ResenaDto
                    {
                        Id = r.Id,
                        UsuarioNombre = r.Usuario.Nombres + " " + r.Usuario.Apellidos,
                        Calificacion = r.Calificacion,
                        Comentario = r.Comentario,
                        FechaCreacion = r.FechaCreacion
                    }).ToList(),
                PuedeResenar = usuarioId != null
                    && _unitOfWork.PedidoDetalles.Query().Any(d => d.ProductoId == p.Id
                        && d.Pedido.UsuarioId == usuarioId
                        && EstadosCompraValida.Contains(d.Pedido.Estado))
                    && !p.Resenas.Any(r => r.UsuarioId == usuarioId)
            })
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<FiltroOpcionDto>> ObtenerCategoriasAsync(CancellationToken ct = default)
    {
        return await _unitOfWork.Categorias.Query()
            .Where(c => c.Activa)
            .OrderBy(c => c.Nombre)
            .Select(c => new FiltroOpcionDto { Id = c.Id, Nombre = c.Nombre })
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FiltroOpcionDto>> ObtenerMarcasAsync(CancellationToken ct = default)
    {
        return await _unitOfWork.Marcas.Query()
            .Where(m => m.Activa)
            .OrderBy(m => m.Nombre)
            .Select(m => new FiltroOpcionDto { Id = m.Id, Nombre = m.Nombre })
            .ToListAsync(ct);
    }

    private static IQueryable<Producto> AplicarFiltrosBasicos(IQueryable<Producto> query, CatalogoFiltroDto filtro)
    {
        if (filtro.CategoriaId.HasValue)
            query = query.Where(p => p.CategoriaId == filtro.CategoriaId);

        if (filtro.MarcaId.HasValue)
            query = query.Where(p => p.MarcaId == filtro.MarcaId);

        if (filtro.PrecioMin.HasValue)
            query = query.Where(p => p.PrecioBase * (1 + p.PorcentajeIVA / 100m) >= filtro.PrecioMin);

        if (filtro.PrecioMax.HasValue)
            query = query.Where(p => p.PrecioBase * (1 + p.PorcentajeIVA / 100m) <= filtro.PrecioMax);

        return query;
    }

    /// <summary>
    /// La comparación por texto se hace en memoria (tras traer solo Id/Nombre/SKU del subconjunto
    /// ya filtrado por categoría/marca/precio) para poder ignorar tildes — "lampara" debe encontrar
    /// "Lámpara" — algo que Contains() traducido a SQL no resuelve sin la extensión unaccent de
    /// PostgreSQL. Válido para el volumen de catálogo de esta fase; si el catálogo crece mucho,
    /// conviene mover esto a búsqueda en BD (unaccent + pg_trgm).
    /// </summary>
    private static async Task<HashSet<int>> BuscarIdsPorTextoAsync(IQueryable<Producto> query, string busqueda, CancellationToken ct)
    {
        var candidatos = await query
            .Select(p => new { p.Id, p.Nombre, p.SKU })
            .ToListAsync(ct);

        var texto = QuitarTildes(busqueda.Trim().ToLowerInvariant());

        return candidatos
            .Where(p => QuitarTildes(p.Nombre.ToLowerInvariant()).Contains(texto)
                     || QuitarTildes(p.SKU.ToLowerInvariant()).Contains(texto))
            .Select(p => p.Id)
            .ToHashSet();
    }

    private static string QuitarTildes(string texto)
    {
        var normalizado = texto.Normalize(NormalizationForm.FormD);
        var sinTildes = normalizado.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
        return new string(sinTildes.ToArray()).Normalize(NormalizationForm.FormC);
    }
}
