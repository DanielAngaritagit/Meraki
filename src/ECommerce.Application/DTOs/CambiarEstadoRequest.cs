using ECommerce.Domain.Enums;

namespace ECommerce.Application.DTOs;

public class CambiarEstadoRequest
{
    public int PedidoId { get; set; }
    public EstadoPedido NuevoEstado { get; set; }
    public string? Observacion { get; set; }
}
