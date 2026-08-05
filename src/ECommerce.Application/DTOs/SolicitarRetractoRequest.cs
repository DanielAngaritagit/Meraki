namespace ECommerce.Application.DTOs;

public class SolicitarRetractoRequest
{
    public int PedidoId { get; set; }
    public string? Motivo { get; set; }
}
