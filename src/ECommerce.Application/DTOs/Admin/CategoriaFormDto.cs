using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Admin;

public class CategoriaFormDto
{
    public int Id { get; set; }

    [Required(ErrorMessage = "El nombre es obligatorio.")]
    [StringLength(150)]
    public string Nombre { get; set; } = string.Empty;

    [Required(ErrorMessage = "El slug es obligatorio.")]
    [StringLength(150)]
    [RegularExpression("^[a-z0-9]+(-[a-z0-9]+)*$", ErrorMessage = "El slug solo puede tener minúsculas, números y guiones (ej: ropa-hombre).")]
    public string Slug { get; set; } = string.Empty;

    public int? CategoriaPadreId { get; set; }
}
