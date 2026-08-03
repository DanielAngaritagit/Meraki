namespace ECommerce.Domain.Entities;

public class DireccionEnvio
{
    public int Id { get; set; }
    public string UsuarioId { get; set; } = string.Empty;
    public ApplicationUser Usuario { get; set; } = null!;

    public string NombreDestinatario { get; set; } = string.Empty;
    public string Telefono { get; set; } = string.Empty;
    public string Direccion { get; set; } = string.Empty;
    public string Ciudad { get; set; } = string.Empty;
    public string Departamento { get; set; } = string.Empty;
    public string? CodigoPostal { get; set; }
    public string? PuntoReferencia { get; set; }
    public bool EsPredeterminada { get; set; }
}
