using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Admin;

public class MarcaFormDto
{
    public int Id { get; set; }

    [Required(ErrorMessage = "El nombre es obligatorio.")]
    [StringLength(150)]
    public string Nombre { get; set; } = string.Empty;
}
