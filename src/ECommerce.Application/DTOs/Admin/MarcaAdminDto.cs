namespace ECommerce.Application.DTOs.Admin;

public class MarcaAdminDto
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public bool Activa { get; set; }
    public int CantidadProductos { get; set; }
}
