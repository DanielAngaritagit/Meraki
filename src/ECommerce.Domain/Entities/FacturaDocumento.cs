using ECommerce.Domain.Enums;

namespace ECommerce.Domain.Entities;

/// <summary>
/// Estructura preliminar de factura electrónica / documento equivalente POS, con los campos que
/// exige la DIAN (Resolución 000042/2020 y 000012/2021). NO genera CUFE válido ni realiza
/// timbrado real: eso requiere integración con un proveedor tecnológico autorizado por la DIAN,
/// fuera del alcance de este proyecto. El campo CUFE queda nulo hasta esa integración.
/// </summary>
public class FacturaDocumento
{
    public int Id { get; set; }

    public int PedidoId { get; set; }
    public Pedido Pedido { get; set; } = null!;

    public TipoDocumentoFacturacion TipoDocumento { get; set; }
    public string Prefijo { get; set; } = string.Empty;
    public long NumeroConsecutivo { get; set; }
    public DateTime FechaEmision { get; set; } = DateTime.UtcNow;

    // Datos del emisor (configurables en appsettings, no hardcodeados)
    public string EmisorRazonSocial { get; set; } = string.Empty;
    public string EmisorNIT { get; set; } = string.Empty;

    // Datos del adquiriente, copiados del usuario al momento de emitir
    public string AdquirienteNombre { get; set; } = string.Empty;
    public TipoDocumentoIdentidad AdquirienteTipoDocumento { get; set; }
    public string AdquirienteNumeroDocumento { get; set; } = string.Empty;

    public decimal Subtotal { get; set; }
    public decimal TotalIVA { get; set; }
    public decimal TotalAPagar { get; set; }
    public string FormaPago { get; set; } = string.Empty;

    /// <summary>Código Único de Facturación Electrónica — nulo hasta integrar proveedor tecnológico autorizado DIAN.</summary>
    public string? CUFE { get; set; }

    public string? UrlPdf { get; set; }
}
