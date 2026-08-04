using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Application.Services;

public class InventarioService : IInventarioService
{
    private readonly IUnitOfWork _unitOfWork;

    public InventarioService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<ResultadoOperacion> ReservarParaCheckoutAsync(string usuarioId, IReadOnlyList<ItemReservaDto> items, int minutosVigencia, CancellationToken ct = default)
    {
        if (items.Count == 0) return ResultadoOperacion.Fallo("No hay productos para reservar.");

        var reservasPrevias = await _unitOfWork.ReservasInventario.Query()
            .Where(r => r.SesionId == usuarioId)
            .ToListAsync(ct);

        var cantidadPreviaPorProducto = reservasPrevias
            .GroupBy(r => r.ProductoId)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Cantidad));

        var productoIdsRelevantes = items.Select(i => i.ProductoId)
            .Union(reservasPrevias.Select(r => r.ProductoId))
            .Distinct()
            .ToList();

        var productos = await _unitOfWork.Productos.Query()
            .Where(p => productoIdsRelevantes.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        // Validar stock ANTES de tocar nada — la operación es todo-o-nada.
        foreach (var item in items)
        {
            if (!productos.TryGetValue(item.ProductoId, out var producto) || !producto.Activo)
                return ResultadoOperacion.Fallo("Uno de los productos del carrito ya no está disponible.");

            // Le devolvemos virtualmente lo que este mismo usuario ya tenía reservado de este
            // producto, porque esa reserva previa se va a reemplazar por la nueva, no a sumarse.
            var yaReservadoPorMi = cantidadPreviaPorProducto.GetValueOrDefault(item.ProductoId);
            var disponibleParaMi = producto.StockDisponible - producto.StockReservado + yaReservadoPorMi;

            if (item.Cantidad > disponibleParaMi)
                return ResultadoOperacion.Fallo($"No hay stock suficiente de \"{producto.Nombre}\" ({Math.Max(0, disponibleParaMi)} disponible(s)).");
        }

        foreach (var reservaVieja in reservasPrevias)
        {
            productos[reservaVieja.ProductoId].StockReservado -= reservaVieja.Cantidad;
            _unitOfWork.ReservasInventario.Remove(reservaVieja);
        }

        var expiracion = DateTime.UtcNow.AddMinutes(minutosVigencia);
        foreach (var item in items)
        {
            var producto = productos[item.ProductoId];
            producto.StockReservado += item.Cantidad;
            _unitOfWork.Productos.Update(producto);

            await _unitOfWork.ReservasInventario.AddAsync(new ReservaInventario
            {
                ProductoId = item.ProductoId,
                Cantidad = item.Cantidad,
                SesionId = usuarioId,
                FechaExpiracion = expiracion
            }, ct);
        }

        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito();
    }

    public async Task LiberarReservasDeUsuarioAsync(string usuarioId, CancellationToken ct = default)
    {
        var reservas = await _unitOfWork.ReservasInventario.Query()
            .Where(r => r.SesionId == usuarioId)
            .ToListAsync(ct);

        if (await LiberarListaDeReservasAsync(reservas, ct))
            await _unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<int> LiberarReservasExpiradasAsync(CancellationToken ct = default)
    {
        var ahora = DateTime.UtcNow;
        var vencidas = await _unitOfWork.ReservasInventario.Query()
            .Where(r => r.FechaExpiracion < ahora)
            .ToListAsync(ct);

        if (await LiberarListaDeReservasAsync(vencidas, ct))
            await _unitOfWork.SaveChangesAsync(ct);

        return vencidas.Count;
    }

    /// <summary>Descuenta StockReservado y borra las filas dadas. Devuelve true si había algo que liberar.</summary>
    private async Task<bool> LiberarListaDeReservasAsync(List<ReservaInventario> reservas, CancellationToken ct)
    {
        if (reservas.Count == 0) return false;

        var productoIds = reservas.Select(r => r.ProductoId).Distinct().ToList();
        var productos = await _unitOfWork.Productos.Query()
            .Where(p => productoIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        foreach (var reserva in reservas)
        {
            if (productos.TryGetValue(reserva.ProductoId, out var producto))
            {
                producto.StockReservado = Math.Max(0, producto.StockReservado - reserva.Cantidad);
                _unitOfWork.Productos.Update(producto);
            }
            _unitOfWork.ReservasInventario.Remove(reserva);
        }

        return true;
    }
}
