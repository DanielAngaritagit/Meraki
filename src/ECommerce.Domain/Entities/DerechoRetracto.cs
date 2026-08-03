using ECommerce.Domain.Enums;

namespace ECommerce.Domain.Entities;

/// <summary>
/// Solicitud de derecho de retracto (Art. 47, Ley 1480 de 2011): el consumidor puede retractarse
/// dentro de los 5 días hábiles siguientes a la entrega en ventas a distancia/e-commerce.
/// </summary>
public class DerechoRetracto
{
    public int Id { get; set; }

    public int PedidoId { get; set; }
    public Pedido Pedido { get; set; } = null!;

    public DateTime FechaSolicitud { get; set; } = DateTime.UtcNow;
    public string Motivo { get; set; } = string.Empty;
    public EstadoRetracto Estado { get; set; } = EstadoRetracto.Solicitado;

    /// <summary>Fecha límite legal para ejercer el retracto: entrega + 5 días hábiles.</summary>
    public DateTime FechaLimite { get; set; }

    public DateTime? FechaResolucion { get; set; }
    public string? Observacion { get; set; }
}
