using ECommerce.Domain.Enums;

namespace ECommerce.Application.DTOs;

public class PedidoDetalleDto
{
    public int Id { get; set; }
    public string NumeroPedido { get; set; } = string.Empty;
    public EstadoPedido Estado { get; set; }
    public DateTime FechaCreacion { get; set; }

    public decimal Subtotal { get; set; }
    public decimal IVA { get; set; }
    public decimal CostoEnvio { get; set; }
    public decimal Total { get; set; }

    public string? MedioPago { get; set; }
    public string? ReferenciaPago { get; set; }

    public DireccionEnvioDto DireccionEnvio { get; set; } = new();
    public IReadOnlyList<PedidoLineaDto> Lineas { get; set; } = [];
    public IReadOnlyList<PedidoHistorialDto> Historial { get; set; } = [];

    /// <summary>Solo se usa en el detalle admin.</summary>
    public string? UsuarioEmail { get; set; }

    /// <summary>Transiciones de estado válidas desde el estado actual — controla qué botones mostrar en el panel admin.</summary>
    public IReadOnlyList<EstadoPedido> TransicionesPermitidas { get; set; } = [];

    /// <summary>Fecha límite para ejercer el derecho de retracto — solo se calcula si el pedido llegó a Entregado.</summary>
    public DateTime? FechaLimiteRetracto { get; set; }

    /// <summary>Null si nunca se ha solicitado el retracto de este pedido.</summary>
    public DerechoRetractoDto? SolicitudRetracto { get; set; }
}
