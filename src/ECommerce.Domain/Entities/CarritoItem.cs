namespace ECommerce.Domain.Entities;

/// <summary>
/// Carrito persistido en BD, solo para usuarios autenticados. Los invitados usan localStorage
/// en el navegador y se sincronizan aquí al iniciar sesión (Fase 2).
/// </summary>
public class CarritoItem
{
    public int Id { get; set; }
    public string UsuarioId { get; set; } = string.Empty;
    public ApplicationUser Usuario { get; set; } = null!;

    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;

    public int Cantidad { get; set; }
    public DateTime FechaAgregado { get; set; } = DateTime.UtcNow;
}
