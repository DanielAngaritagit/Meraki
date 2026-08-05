namespace ECommerce.Application.DTOs;

public class ResolverRetractoRequest
{
    public int PedidoId { get; set; }
    public bool Aprobar { get; set; }
    public string? Observacion { get; set; }
}
