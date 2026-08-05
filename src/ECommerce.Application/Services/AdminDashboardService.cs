using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Application.Services;

public class AdminDashboardService : IAdminDashboardService
{
    private const int DiasVentasPorDia = 30;
    private const int TopProductos = 5;

    private static readonly EstadoPedido[] EstadosVenta =
        [EstadoPedido.Pagado, EstadoPedido.Enviado, EstadoPedido.Entregado];

    private readonly IUnitOfWork _unitOfWork;

    public AdminDashboardService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<DashboardResumenDto> ObtenerResumenAsync(CancellationToken ct = default)
    {
        var pedidosVenta = _unitOfWork.Pedidos.Query().Where(p => EstadosVenta.Contains(p.Estado));

        var ventasTotales = await pedidosVenta.SumAsync(p => (decimal?)p.Total, ct) ?? 0m;
        var cantidadPedidos = await pedidosVenta.CountAsync(ct);
        var ticketPromedio = cantidadPedidos > 0 ? ventasTotales / cantidadPedidos : 0m;

        var productosStockBajo = await _unitOfWork.Productos.Query()
            .CountAsync(p => p.Activo && p.StockDisponible <= p.StockMinimo, ct);

        var ventasPorDia = await ObtenerVentasPorDiaAsync(pedidosVenta, ct);
        var productosMasVendidos = await ObtenerProductosMasVendidosAsync(ct);
        var pedidosPorEstado = await ObtenerPedidosPorEstadoAsync(ct);

        return new DashboardResumenDto
        {
            VentasTotales = ventasTotales,
            CantidadPedidos = cantidadPedidos,
            TicketPromedio = ticketPromedio,
            ProductosStockBajo = productosStockBajo,
            VentasPorDia = ventasPorDia,
            ProductosMasVendidos = productosMasVendidos,
            PedidosPorEstado = pedidosPorEstado
        };
    }

    private static async Task<IReadOnlyList<VentaPorDiaDto>> ObtenerVentasPorDiaAsync(IQueryable<Domain.Entities.Pedido> pedidosVenta, CancellationToken ct)
    {
        var desde = DateTime.UtcNow.Date.AddDays(-(DiasVentasPorDia - 1));

        var porDia = await pedidosVenta
            .Where(p => p.FechaCreacion >= desde)
            .GroupBy(p => p.FechaCreacion.Date)
            .Select(g => new { Fecha = g.Key, Total = g.Sum(p => p.Total) })
            .ToListAsync(ct);

        var totalesPorFecha = porDia.ToDictionary(x => x.Fecha, x => x.Total);

        // Se rellenan los días sin ventas con 0 para que la gráfica de línea no tenga huecos.
        var resultado = new List<VentaPorDiaDto>(DiasVentasPorDia);
        for (var fecha = desde; fecha <= DateTime.UtcNow.Date; fecha = fecha.AddDays(1))
        {
            resultado.Add(new VentaPorDiaDto
            {
                Fecha = fecha,
                Total = totalesPorFecha.GetValueOrDefault(fecha, 0m)
            });
        }

        return resultado;
    }

    private async Task<IReadOnlyList<ProductoMasVendidoDto>> ObtenerProductosMasVendidosAsync(CancellationToken ct)
    {
        return await _unitOfWork.PedidoDetalles.Query()
            .Where(d => EstadosVenta.Contains(d.Pedido.Estado))
            .GroupBy(d => d.NombreProducto)
            .Select(g => new ProductoMasVendidoDto
            {
                Nombre = g.Key,
                CantidadVendida = g.Sum(d => d.Cantidad),
                TotalVendido = g.Sum(d => d.Subtotal)
            })
            .OrderByDescending(p => p.CantidadVendida)
            .Take(TopProductos)
            .ToListAsync(ct);
    }

    private async Task<IReadOnlyList<PedidosPorEstadoDto>> ObtenerPedidosPorEstadoAsync(CancellationToken ct)
    {
        return await _unitOfWork.Pedidos.Query()
            .GroupBy(p => p.Estado)
            .Select(g => new PedidosPorEstadoDto { Estado = g.Key, Cantidad = g.Count() })
            .ToListAsync(ct);
    }
}
