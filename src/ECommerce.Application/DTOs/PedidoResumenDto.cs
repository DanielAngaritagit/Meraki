using ECommerce.Domain.Enums;

namespace ECommerce.Application.DTOs;

public class PedidoResumenDto
{
    public int Id { get; set; }
    public string NumeroPedido { get; set; } = string.Empty;
    public DateTime FechaCreacion { get; set; }
    public EstadoPedido Estado { get; set; }
    public decimal Total { get; set; }
    public int CantidadItems { get; set; }

    /// <summary>Solo se usa en el listado admin, para saber quién hizo el pedido.</summary>
    public string? UsuarioEmail { get; set; }
}
