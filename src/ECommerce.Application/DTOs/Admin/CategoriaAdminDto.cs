namespace ECommerce.Application.DTOs.Admin;

public class CategoriaAdminDto
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public int? CategoriaPadreId { get; set; }
    public string? CategoriaPadreNombre { get; set; }
    public bool Activa { get; set; }
    public int CantidadProductos { get; set; }
}
