using ECommerce.Application.DTOs;
using ECommerce.Application.DTOs.Admin;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Application.Services;

public class AdminCatalogoService : IAdminCatalogoService
{
    private readonly IUnitOfWork _unitOfWork;

    public AdminCatalogoService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    // ---------------- Productos ----------------

    public async Task<IReadOnlyList<ProductoAdminDto>> ListarProductosAsync(bool soloStockBajo = false, CancellationToken ct = default)
    {
        var query = _unitOfWork.Productos.Query();

        var productos = await query
            .OrderBy(p => p.Nombre)
            .Select(p => new ProductoAdminDto
            {
                Id = p.Id,
                SKU = p.SKU,
                Nombre = p.Nombre,
                Descripcion = p.Descripcion,
                ImagenUrl = p.ImagenUrl,
                PrecioBase = p.PrecioBase,
                PorcentajeIVA = p.PorcentajeIVA,
                CategoriaId = p.CategoriaId,
                CategoriaNombre = p.Categoria.Nombre,
                MarcaId = p.MarcaId,
                MarcaNombre = p.Marca.Nombre,
                StockDisponible = p.StockDisponible,
                StockMinimo = p.StockMinimo,
                StockReservado = p.StockReservado,
                StockBajoMinimo = p.StockDisponible <= p.StockMinimo,
                Activo = p.Activo,
                Version = EF.Property<uint>(p, "xmin")
            })
            .ToListAsync(ct);

        return soloStockBajo ? productos.Where(p => p.StockBajoMinimo).ToList() : productos;
    }

    public async Task<ProductoFormDto?> ObtenerProductoParaEditarAsync(int id, CancellationToken ct = default)
    {
        return await _unitOfWork.Productos.Query()
            .Where(p => p.Id == id)
            .Select(p => new ProductoFormDto
            {
                Id = p.Id,
                SKU = p.SKU,
                Nombre = p.Nombre,
                Descripcion = p.Descripcion,
                ImagenUrl = p.ImagenUrl,
                PrecioBase = p.PrecioBase,
                PorcentajeIVA = p.PorcentajeIVA,
                CategoriaId = p.CategoriaId,
                MarcaId = p.MarcaId,
                StockDisponible = p.StockDisponible,
                StockMinimo = p.StockMinimo,
                Version = EF.Property<uint>(p, "xmin")
            })
            .FirstOrDefaultAsync(ct);
    }

    public async Task<ResultadoOperacion> CrearProductoAsync(ProductoFormDto dto, CancellationToken ct = default)
    {
        var skuDuplicado = await _unitOfWork.Productos.Query().AnyAsync(p => p.SKU == dto.SKU, ct);
        if (skuDuplicado) return ResultadoOperacion.Fallo("Ya existe un producto con ese SKU.");

        var producto = new Producto
        {
            SKU = dto.SKU,
            Nombre = dto.Nombre,
            Descripcion = dto.Descripcion,
            ImagenUrl = string.IsNullOrWhiteSpace(dto.ImagenUrl) ? null : dto.ImagenUrl,
            PrecioBase = dto.PrecioBase,
            PorcentajeIVA = dto.PorcentajeIVA,
            CategoriaId = dto.CategoriaId,
            MarcaId = dto.MarcaId,
            StockDisponible = dto.StockDisponible,
            StockMinimo = dto.StockMinimo,
            Activo = true
        };

        await _unitOfWork.Productos.AddAsync(producto, ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito(producto.Id);
    }

    public async Task<ResultadoOperacion> ActualizarProductoAsync(ProductoFormDto dto, CancellationToken ct = default)
    {
        var producto = await _unitOfWork.Productos.GetByIdAsync(dto.Id, ct);
        if (producto is null) return ResultadoOperacion.Fallo("El producto no existe.");

        var skuDuplicado = await _unitOfWork.Productos.Query().AnyAsync(p => p.SKU == dto.SKU && p.Id != dto.Id, ct);
        if (skuDuplicado) return ResultadoOperacion.Fallo("Ya existe otro producto con ese SKU.");

        _unitOfWork.EstablecerVersionOriginalProducto(producto, dto.Version);

        producto.SKU = dto.SKU;
        producto.Nombre = dto.Nombre;
        producto.Descripcion = dto.Descripcion;
        producto.ImagenUrl = string.IsNullOrWhiteSpace(dto.ImagenUrl) ? null : dto.ImagenUrl;
        producto.PrecioBase = dto.PrecioBase;
        producto.PorcentajeIVA = dto.PorcentajeIVA;
        producto.CategoriaId = dto.CategoriaId;
        producto.MarcaId = dto.MarcaId;
        producto.StockDisponible = dto.StockDisponible;
        producto.StockMinimo = dto.StockMinimo;

        _unitOfWork.Productos.Update(producto);

        try
        {
            await _unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ResultadoOperacion.Fallo("El producto fue modificado por otro proceso mientras lo editabas. Recarga la página e intenta de nuevo.");
        }

        return ResultadoOperacion.Exito(producto.Id);
    }

    public async Task<ResultadoOperacion> ToggleActivoProductoAsync(int id, CancellationToken ct = default)
    {
        var producto = await _unitOfWork.Productos.GetByIdAsync(id, ct);
        if (producto is null) return ResultadoOperacion.Fallo("El producto no existe.");

        producto.Activo = !producto.Activo;
        _unitOfWork.Productos.Update(producto);
        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito(producto.Id);
    }

    /// <summary>
    /// Borrado físico, solo para productos desactivados y sin ventas. Si el producto aparece en algún
    /// pedido no se borra: sus facturas, el historial y el derecho de retracto dependen de él (por eso
    /// la FK de PedidoDetalle es Restrict). Lo que sí se limpia antes son las referencias que no son
    /// historial: ítems de carrito, reservas de inventario y reseñas.
    /// </summary>
    public async Task<ResultadoOperacion> EliminarProductoAsync(int id, CancellationToken ct = default)
    {
        var producto = await _unitOfWork.Productos.GetByIdAsync(id, ct);
        if (producto is null) return ResultadoOperacion.Fallo("El producto no existe.");
        if (producto.Activo) return ResultadoOperacion.Fallo("Desactiva el producto antes de eliminarlo.");

        var tieneVentas = await _unitOfWork.PedidoDetalles.Query().AnyAsync(d => d.ProductoId == id, ct);
        if (tieneVentas)
            return ResultadoOperacion.Fallo($"\"{producto.Nombre}\" no se puede eliminar porque aparece en pedidos (sus facturas y el historial dependen de él). Queda desactivado y no se muestra en la tienda.");

        foreach (var item in await _unitOfWork.CarritoItems.ListAsync(c => c.ProductoId == id, ct))
            _unitOfWork.CarritoItems.Remove(item);
        foreach (var reserva in await _unitOfWork.ReservasInventario.ListAsync(r => r.ProductoId == id, ct))
            _unitOfWork.ReservasInventario.Remove(reserva);
        foreach (var resena in await _unitOfWork.Resenas.ListAsync(r => r.ProductoId == id, ct))
            _unitOfWork.Resenas.Remove(resena);

        _unitOfWork.Productos.Remove(producto);
        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito(id);
    }

    // ---------------- Categorías ----------------

    public async Task<IReadOnlyList<CategoriaAdminDto>> ListarCategoriasAsync(CancellationToken ct = default)
    {
        return await _unitOfWork.Categorias.Query()
            .OrderBy(c => c.Nombre)
            .Select(c => new CategoriaAdminDto
            {
                Id = c.Id,
                Nombre = c.Nombre,
                Slug = c.Slug,
                CategoriaPadreId = c.CategoriaPadreId,
                CategoriaPadreNombre = c.CategoriaPadre != null ? c.CategoriaPadre.Nombre : null,
                Activa = c.Activa,
                CantidadProductos = c.Productos.Count
            })
            .ToListAsync(ct);
    }

    public async Task<CategoriaFormDto?> ObtenerCategoriaParaEditarAsync(int id, CancellationToken ct = default)
    {
        return await _unitOfWork.Categorias.Query()
            .Where(c => c.Id == id)
            .Select(c => new CategoriaFormDto
            {
                Id = c.Id,
                Nombre = c.Nombre,
                Slug = c.Slug,
                CategoriaPadreId = c.CategoriaPadreId
            })
            .FirstOrDefaultAsync(ct);
    }

    public async Task<ResultadoOperacion> CrearCategoriaAsync(CategoriaFormDto dto, CancellationToken ct = default)
    {
        var slugDuplicado = await _unitOfWork.Categorias.Query().AnyAsync(c => c.Slug == dto.Slug, ct);
        if (slugDuplicado) return ResultadoOperacion.Fallo("Ya existe una categoría con ese slug.");

        var categoria = new Categoria
        {
            Nombre = dto.Nombre,
            Slug = dto.Slug,
            CategoriaPadreId = dto.CategoriaPadreId,
            Activa = true
        };

        await _unitOfWork.Categorias.AddAsync(categoria, ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito(categoria.Id);
    }

    public async Task<ResultadoOperacion> ActualizarCategoriaAsync(CategoriaFormDto dto, CancellationToken ct = default)
    {
        var categoria = await _unitOfWork.Categorias.GetByIdAsync(dto.Id, ct);
        if (categoria is null) return ResultadoOperacion.Fallo("La categoría no existe.");

        if (dto.CategoriaPadreId == dto.Id)
            return ResultadoOperacion.Fallo("Una categoría no puede ser su propia categoría padre.");

        var slugDuplicado = await _unitOfWork.Categorias.Query().AnyAsync(c => c.Slug == dto.Slug && c.Id != dto.Id, ct);
        if (slugDuplicado) return ResultadoOperacion.Fallo("Ya existe otra categoría con ese slug.");

        categoria.Nombre = dto.Nombre;
        categoria.Slug = dto.Slug;
        categoria.CategoriaPadreId = dto.CategoriaPadreId;

        _unitOfWork.Categorias.Update(categoria);
        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito(categoria.Id);
    }

    public async Task<ResultadoOperacion> ToggleActivaCategoriaAsync(int id, CancellationToken ct = default)
    {
        var categoria = await _unitOfWork.Categorias.GetByIdAsync(id, ct);
        if (categoria is null) return ResultadoOperacion.Fallo("La categoría no existe.");

        categoria.Activa = !categoria.Activa;
        _unitOfWork.Categorias.Update(categoria);
        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito(categoria.Id);
    }

    // ---------------- Marcas ----------------

    public async Task<IReadOnlyList<MarcaAdminDto>> ListarMarcasAsync(CancellationToken ct = default)
    {
        return await _unitOfWork.Marcas.Query()
            .OrderBy(m => m.Nombre)
            .Select(m => new MarcaAdminDto
            {
                Id = m.Id,
                Nombre = m.Nombre,
                Activa = m.Activa,
                CantidadProductos = m.Productos.Count
            })
            .ToListAsync(ct);
    }

    public async Task<MarcaFormDto?> ObtenerMarcaParaEditarAsync(int id, CancellationToken ct = default)
    {
        return await _unitOfWork.Marcas.Query()
            .Where(m => m.Id == id)
            .Select(m => new MarcaFormDto { Id = m.Id, Nombre = m.Nombre })
            .FirstOrDefaultAsync(ct);
    }

    public async Task<ResultadoOperacion> CrearMarcaAsync(MarcaFormDto dto, CancellationToken ct = default)
    {
        var nombreDuplicado = await _unitOfWork.Marcas.Query().AnyAsync(m => m.Nombre == dto.Nombre, ct);
        if (nombreDuplicado) return ResultadoOperacion.Fallo("Ya existe una marca con ese nombre.");

        var marca = new Marca { Nombre = dto.Nombre, Activa = true };
        await _unitOfWork.Marcas.AddAsync(marca, ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito(marca.Id);
    }

    public async Task<ResultadoOperacion> ActualizarMarcaAsync(MarcaFormDto dto, CancellationToken ct = default)
    {
        var marca = await _unitOfWork.Marcas.GetByIdAsync(dto.Id, ct);
        if (marca is null) return ResultadoOperacion.Fallo("La marca no existe.");

        var nombreDuplicado = await _unitOfWork.Marcas.Query().AnyAsync(m => m.Nombre == dto.Nombre && m.Id != dto.Id, ct);
        if (nombreDuplicado) return ResultadoOperacion.Fallo("Ya existe otra marca con ese nombre.");

        marca.Nombre = dto.Nombre;
        _unitOfWork.Marcas.Update(marca);
        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito(marca.Id);
    }

    public async Task<ResultadoOperacion> ToggleActivaMarcaAsync(int id, CancellationToken ct = default)
    {
        var marca = await _unitOfWork.Marcas.GetByIdAsync(id, ct);
        if (marca is null) return ResultadoOperacion.Fallo("La marca no existe.");

        marca.Activa = !marca.Activa;
        _unitOfWork.Marcas.Update(marca);
        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito(marca.Id);
    }

    // ---------------- Opciones para <select> ----------------

    public async Task<IReadOnlyList<FiltroOpcionDto>> ListarOpcionesCategoriaAsync(CancellationToken ct = default)
    {
        return await _unitOfWork.Categorias.Query()
            .OrderBy(c => c.Nombre)
            .Select(c => new FiltroOpcionDto { Id = c.Id, Nombre = c.Nombre + (c.Activa ? "" : " (inactiva)") })
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FiltroOpcionDto>> ListarOpcionesMarcaAsync(CancellationToken ct = default)
    {
        return await _unitOfWork.Marcas.Query()
            .OrderBy(m => m.Nombre)
            .Select(m => new FiltroOpcionDto { Id = m.Id, Nombre = m.Nombre + (m.Activa ? "" : " (inactiva)") })
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FiltroOpcionDto>> ListarOpcionesCategoriaPadreAsync(CancellationToken ct = default)
    {
        return await _unitOfWork.Categorias.Query()
            .OrderBy(c => c.Nombre)
            .Select(c => new FiltroOpcionDto { Id = c.Id, Nombre = c.Nombre })
            .ToListAsync(ct);
    }
}
