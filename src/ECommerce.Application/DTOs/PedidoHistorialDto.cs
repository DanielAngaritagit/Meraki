using ECommerce.Domain.Enums;

namespace ECommerce.Application.DTOs;

public class PedidoHistorialDto
{
    public EstadoPedido EstadoAnterior { get; set; }
    public EstadoPedido EstadoNuevo { get; set; }
    public DateTime Fecha { get; set; }
    public string? Observacion { get; set; }
}
