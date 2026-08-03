using ECommerce.Domain.Enums;
using Microsoft.AspNetCore.Identity;

namespace ECommerce.Domain.Entities;

public class ApplicationUser : IdentityUser
{
    public string Nombres { get; set; } = string.Empty;
    public string Apellidos { get; set; } = string.Empty;
    public TipoDocumentoIdentidad TipoDocumento { get; set; } = TipoDocumentoIdentidad.CC;
    public string NumeroDocumento { get; set; } = string.Empty;
    public DateTime FechaRegistro { get; set; } = DateTime.UtcNow;

    public ICollection<DireccionEnvio> Direcciones { get; set; } = new List<DireccionEnvio>();
    public ICollection<CarritoItem> ItemsCarrito { get; set; } = new List<CarritoItem>();
    public ICollection<Pedido> Pedidos { get; set; } = new List<Pedido>();
}
