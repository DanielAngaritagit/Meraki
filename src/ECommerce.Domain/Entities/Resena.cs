namespace ECommerce.Domain.Entities;

public class Resena
{
    public int Id { get; set; }

    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;

    public string UsuarioId { get; set; } = string.Empty;
    public ApplicationUser Usuario { get; set; } = null!;

    /// <summary>1 a 5 estrellas.</summary>
    public int Calificacion { get; set; }

    public string Comentario { get; set; } = string.Empty;
    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
}
