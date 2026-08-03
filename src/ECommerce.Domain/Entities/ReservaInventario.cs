namespace ECommerce.Domain.Entities;

/// <summary>
/// Hold temporal de stock durante el proceso de checkout (Fase 3). Un BackgroundService libera
/// las reservas vencidas (FechaExpiracion) que no se convirtieron en pedido pagado.
/// </summary>
public class ReservaInventario
{
    public int Id { get; set; }

    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;

    public int Cantidad { get; set; }

    /// <summary>Identificador de sesión de checkout (invitado o autenticado) mientras no existe Pedido aún.</summary>
    public string SesionId { get; set; } = string.Empty;

    public int? PedidoId { get; set; }
    public Pedido? Pedido { get; set; }

    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
    public DateTime FechaExpiracion { get; set; }
}
