using ECommerce.Domain.Enums;

namespace ECommerce.Domain.Entities;

public class Pedido
{
    public int Id { get; set; }
    public string NumeroPedido { get; set; } = string.Empty;

    public string UsuarioId { get; set; } = string.Empty;
    public ApplicationUser Usuario { get; set; } = null!;

    public EstadoPedido Estado { get; set; } = EstadoPedido.Creado;

    public int DireccionEnvioId { get; set; }
    public DireccionEnvio DireccionEnvio { get; set; } = null!;

    /// <summary>Suma de (PrecioUnitario * Cantidad) de todos los detalles, sin IVA.</summary>
    public decimal Subtotal { get; set; }

    /// <summary>IVA total desglosado — nunca se muestra oculto dentro del precio (Ley 1480).</summary>
    public decimal IVA { get; set; }

    /// <summary>Costo de envío, siempre independiente del precio del producto (Ley 1480).</summary>
    public decimal CostoEnvio { get; set; }

    public decimal Total { get; set; }

    public string? MedioPago { get; set; }
    public string? ReferenciaPago { get; set; }

    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
    public DateTime FechaActualizacion { get; set; } = DateTime.UtcNow;

    public ICollection<PedidoDetalle> Detalles { get; set; } = new List<PedidoDetalle>();
    public ICollection<PedidoEstadoHistorial> Historial { get; set; } = new List<PedidoEstadoHistorial>();
    public FacturaDocumento? Factura { get; set; }
    public DerechoRetracto? SolicitudRetracto { get; set; }
}
