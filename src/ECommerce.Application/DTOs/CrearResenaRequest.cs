namespace ECommerce.Application.DTOs;

public class CrearResenaRequest
{
    public int ProductoId { get; set; }
    public int Calificacion { get; set; }
    public string? Comentario { get; set; }
}
