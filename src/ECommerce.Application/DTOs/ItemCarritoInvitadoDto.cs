namespace ECommerce.Application.DTOs;

/// <summary>Payload que manda carrito.js con el contenido actual del localStorage del invitado.</summary>
public class ItemCarritoInvitadoDto
{
    public int ProductoId { get; set; }
    public int Cantidad { get; set; }
}
