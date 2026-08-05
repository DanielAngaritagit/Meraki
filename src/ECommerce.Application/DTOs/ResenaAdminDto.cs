namespace ECommerce.Application.DTOs;

public class ResenaAdminDto
{
    public int Id { get; set; }
    public string ProductoNombre { get; set; } = string.Empty;
    public string UsuarioEmail { get; set; } = string.Empty;
    public int Calificacion { get; set; }
    public string Comentario { get; set; } = string.Empty;
    public DateTime FechaCreacion { get; set; }
}
