using ECommerce.Domain.Enums;

namespace ECommerce.Application.DTOs;

public class DerechoRetractoDto
{
    public int Id { get; set; }
    public DateTime FechaSolicitud { get; set; }
    public string Motivo { get; set; } = string.Empty;
    public EstadoRetracto Estado { get; set; }
    public DateTime FechaLimite { get; set; }
    public DateTime? FechaResolucion { get; set; }
    public string? Observacion { get; set; }
}
