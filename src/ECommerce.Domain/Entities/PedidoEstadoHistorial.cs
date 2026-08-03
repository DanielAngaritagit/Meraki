using ECommerce.Domain.Enums;

namespace ECommerce.Domain.Entities;

/// <summary>Auditoría de cada transición de estado del pedido — soporta trazabilidad exigida ante reclamos del consumidor.</summary>
public class PedidoEstadoHistorial
{
    public int Id { get; set; }

    public int PedidoId { get; set; }
    public Pedido Pedido { get; set; } = null!;

    public EstadoPedido EstadoAnterior { get; set; }
    public EstadoPedido EstadoNuevo { get; set; }
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    public string? Observacion { get; set; }
}
