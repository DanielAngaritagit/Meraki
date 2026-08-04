using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Application.Services;

public class CarritoService : ICarritoService
{
    private readonly IUnitOfWork _unitOfWork;

    public CarritoService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<CarritoResumenDto> ObtenerParaUsuarioAsync(string usuarioId, CancellationToken ct = default)
    {
        var items = await _unitOfWork.CarritoItems.Query()
            .Where(c => c.UsuarioId == usuarioId)
            .Include(c => c.Producto)
            .ToListAsync(ct);

        var dtos = new List<CarritoItemDto>();
        var huboAjustes = false;

        foreach (var item in items)
        {
            var producto = item.Producto;

            // Producto desactivado o sin stock: se retira del carrito, no tiene sentido dejarlo.
            if (!producto.Activo || producto.StockDisponible <= 0)
            {
                _unitOfWork.CarritoItems.Remove(item);
                continue;
            }

            var cantidadOriginal = item.Cantidad;
            var cantidadFinal = Math.Min(item.Cantidad, producto.StockDisponible);

            if (cantidadFinal != cantidadOriginal)
            {
                item.Cantidad = cantidadFinal;
                _unitOfWork.CarritoItems.Update(item);
                huboAjustes = true;
            }

            dtos.Add(ArmarItemDto(producto, cantidadFinal, cantidadFinal != cantidadOriginal));
        }

        if (huboAjustes || dtos.Count != items.Count)
            await _unitOfWork.SaveChangesAsync(ct);

        return ArmarResumen(dtos);
    }

    public async Task<CarritoResumenDto> CotizarInvitadoAsync(IReadOnlyList<ItemCarritoInvitadoDto> itemsInvitado, CancellationToken ct = default)
    {
        if (itemsInvitado.Count == 0) return ArmarResumen([]);

        var productoIds = itemsInvitado.Select(i => i.ProductoId).Distinct().ToList();
        var productos = await _unitOfWork.Productos.Query()
            .Where(p => productoIds.Contains(p.Id) && p.Activo)
            .ToDictionaryAsync(p => p.Id, ct);

        var dtos = new List<CarritoItemDto>();
        foreach (var itemInvitado in itemsInvitado)
        {
            if (!productos.TryGetValue(itemInvitado.ProductoId, out var producto)) continue;
            if (producto.StockDisponible <= 0) continue;

            var cantidadFinal = Math.Clamp(itemInvitado.Cantidad, 1, producto.StockDisponible);
            dtos.Add(ArmarItemDto(producto, cantidadFinal, cantidadFinal != itemInvitado.Cantidad));
        }

        return ArmarResumen(dtos);
    }

    public async Task<CarritoResumenDto> AgregarAsync(string usuarioId, int productoId, int cantidad, CancellationToken ct = default)
    {
        var producto = await _unitOfWork.Productos.GetByIdAsync(productoId, ct);
        if (producto is not null && producto.Activo && producto.StockDisponible > 0)
        {
            var existente = await _unitOfWork.CarritoItems.Query()
                .FirstOrDefaultAsync(c => c.UsuarioId == usuarioId && c.ProductoId == productoId, ct);

            if (existente is null)
            {
                await _unitOfWork.CarritoItems.AddAsync(new CarritoItem
                {
                    UsuarioId = usuarioId,
                    ProductoId = productoId,
                    Cantidad = Math.Clamp(cantidad, 1, producto.StockDisponible)
                }, ct);
            }
            else
            {
                existente.Cantidad = Math.Clamp(existente.Cantidad + cantidad, 1, producto.StockDisponible);
                _unitOfWork.CarritoItems.Update(existente);
            }

            await _unitOfWork.SaveChangesAsync(ct);
        }

        return await ObtenerParaUsuarioAsync(usuarioId, ct);
    }

    public async Task<CarritoResumenDto> ActualizarCantidadAsync(string usuarioId, int productoId, int cantidad, CancellationToken ct = default)
    {
        var existente = await _unitOfWork.CarritoItems.Query()
            .FirstOrDefaultAsync(c => c.UsuarioId == usuarioId && c.ProductoId == productoId, ct);

        if (existente is not null)
        {
            if (cantidad <= 0)
            {
                _unitOfWork.CarritoItems.Remove(existente);
            }
            else
            {
                var producto = await _unitOfWork.Productos.GetByIdAsync(productoId, ct);
                existente.Cantidad = producto is null ? cantidad : Math.Clamp(cantidad, 1, producto.StockDisponible);
                _unitOfWork.CarritoItems.Update(existente);
            }

            await _unitOfWork.SaveChangesAsync(ct);
        }

        return await ObtenerParaUsuarioAsync(usuarioId, ct);
    }

    public async Task<CarritoResumenDto> EliminarAsync(string usuarioId, int productoId, CancellationToken ct = default)
    {
        var existente = await _unitOfWork.CarritoItems.Query()
            .FirstOrDefaultAsync(c => c.UsuarioId == usuarioId && c.ProductoId == productoId, ct);

        if (existente is not null)
        {
            _unitOfWork.CarritoItems.Remove(existente);
            await _unitOfWork.SaveChangesAsync(ct);
        }

        return await ObtenerParaUsuarioAsync(usuarioId, ct);
    }

    public async Task<CarritoResumenDto> SincronizarAsync(string usuarioId, IReadOnlyList<ItemCarritoInvitadoDto> itemsInvitado, CancellationToken ct = default)
    {
        if (itemsInvitado.Count == 0) return await ObtenerParaUsuarioAsync(usuarioId, ct);

        var productoIds = itemsInvitado.Select(i => i.ProductoId).Distinct().ToList();
        var productos = await _unitOfWork.Productos.Query()
            .Where(p => productoIds.Contains(p.Id) && p.Activo)
            .ToDictionaryAsync(p => p.Id, ct);

        var existentes = await _unitOfWork.CarritoItems.Query()
            .Where(c => c.UsuarioId == usuarioId && productoIds.Contains(c.ProductoId))
            .ToDictionaryAsync(c => c.ProductoId, ct);

        foreach (var itemInvitado in itemsInvitado)
        {
            if (!productos.TryGetValue(itemInvitado.ProductoId, out var producto)) continue;
            if (producto.StockDisponible <= 0) continue;

            if (existentes.TryGetValue(itemInvitado.ProductoId, out var existente))
            {
                existente.Cantidad = Math.Clamp(existente.Cantidad + itemInvitado.Cantidad, 1, producto.StockDisponible);
                _unitOfWork.CarritoItems.Update(existente);
            }
            else
            {
                await _unitOfWork.CarritoItems.AddAsync(new CarritoItem
                {
                    UsuarioId = usuarioId,
                    ProductoId = itemInvitado.ProductoId,
                    Cantidad = Math.Clamp(itemInvitado.Cantidad, 1, producto.StockDisponible)
                }, ct);
            }
        }

        await _unitOfWork.SaveChangesAsync(ct);
        return await ObtenerParaUsuarioAsync(usuarioId, ct);
    }

    public async Task<int> ContarItemsAsync(string usuarioId, CancellationToken ct = default)
    {
        return await _unitOfWork.CarritoItems.Query()
            .Where(c => c.UsuarioId == usuarioId)
            .SumAsync(c => c.Cantidad, ct);
    }

    private static CarritoItemDto ArmarItemDto(Producto producto, int cantidad, bool ajustada)
    {
        var ivaUnitario = Math.Round(producto.PrecioBase * producto.PorcentajeIVA / 100m, 0);
        var precioConIVA = producto.PrecioBase + ivaUnitario;

        return new CarritoItemDto
        {
            ProductoId = producto.Id,
            Nombre = producto.Nombre,
            ImagenUrl = producto.ImagenUrl,
            PrecioUnitarioConIVA = precioConIVA,
            Cantidad = cantidad,
            Subtotal = precioConIVA * cantidad,
            SubtotalSinIVA = producto.PrecioBase * cantidad,
            ValorIVA = ivaUnitario * cantidad,
            StockDisponible = producto.StockDisponible,
            CantidadAjustadaPorStock = ajustada
        };
    }

    private static CarritoResumenDto ArmarResumen(IReadOnlyList<CarritoItemDto> items)
    {
        return new CarritoResumenDto
        {
            Items = items,
            Subtotal = items.Sum(i => i.SubtotalSinIVA),
            IVA = items.Sum(i => i.ValorIVA),
            Total = items.Sum(i => i.Subtotal),
            CantidadTotalItems = items.Sum(i => i.Cantidad)
        };
    }
}
