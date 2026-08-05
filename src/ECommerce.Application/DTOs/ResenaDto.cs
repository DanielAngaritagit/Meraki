namespace ECommerce.Application.DTOs;

public class ResenaDto
{
    public int Id { get; set; }
    public string UsuarioNombre { get; set; } = string.Empty;
    public int Calificacion { get; set; }
    public string Comentario { get; set; } = string.Empty;
    public DateTime FechaCreacion { get; set; }
}
