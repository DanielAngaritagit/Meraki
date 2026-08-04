using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs;

public class DireccionEnvioFormDto
{
    [Required(ErrorMessage = "El nombre del destinatario es obligatorio.")]
    [StringLength(200)]
    public string NombreDestinatario { get; set; } = string.Empty;

    [Required(ErrorMessage = "El teléfono es obligatorio.")]
    [StringLength(30)]
    public string Telefono { get; set; } = string.Empty;

    [Required(ErrorMessage = "La dirección es obligatoria.")]
    [StringLength(300)]
    public string Direccion { get; set; } = string.Empty;

    [Required(ErrorMessage = "La ciudad es obligatoria.")]
    [StringLength(100)]
    public string Ciudad { get; set; } = string.Empty;

    [Required(ErrorMessage = "El departamento es obligatorio.")]
    [StringLength(100)]
    public string Departamento { get; set; } = string.Empty;

    [StringLength(20)]
    public string? CodigoPostal { get; set; }

    [StringLength(300)]
    public string? PuntoReferencia { get; set; }
}
