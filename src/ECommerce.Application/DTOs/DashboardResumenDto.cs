using ECommerce.Domain.Enums;

namespace ECommerce.Application.DTOs;

public class DashboardResumenDto
{
    public decimal VentasTotales { get; set; }
    public int CantidadPedidos { get; set; }
    public decimal TicketPromedio { get; set; }
    public int ProductosStockBajo { get; set; }

    public IReadOnlyList<VentaPorDiaDto> VentasPorDia { get; set; } = [];
    public IReadOnlyList<ProductoMasVendidoDto> ProductosMasVendidos { get; set; } = [];
    public IReadOnlyList<PedidosPorEstadoDto> PedidosPorEstado { get; set; } = [];
}

public class VentaPorDiaDto
{
    public DateTime Fecha { get; set; }
    public decimal Total { get; set; }
}

public class ProductoMasVendidoDto
{
    public string Nombre { get; set; } = string.Empty;
    public int CantidadVendida { get; set; }
    public decimal TotalVendido { get; set; }
}

public class PedidosPorEstadoDto
{
    public EstadoPedido Estado { get; set; }
    public int Cantidad { get; set; }
}
