using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Admin;

/// <summary>Input de crear/editar producto desde el panel admin.</summary>
public class ProductoFormDto
{
    public int Id { get; set; }

    [Required(ErrorMessage = "El SKU es obligatorio.")]
    [StringLength(50)]
    public string SKU { get; set; } = string.Empty;

    [Required(ErrorMessage = "El nombre es obligatorio.")]
    [StringLength(200)]
    public string Nombre { get; set; } = string.Empty;

    [Required(ErrorMessage = "La descripción es obligatoria.")]
    public string Descripcion { get; set; } = string.Empty;

    // [Url] usa una regla de validación distinta en el cliente (jQuery Validate) que en el servidor
    // (UrlAttribute de .NET): la del cliente exige un dominio con punto y rechaza "localhost", cosa
    // que solo se nota en desarrollo local. [RegularExpression] usa el mismo patrón en los dos lados.
    [RegularExpression(@"^(https?|ftp)://.+", ErrorMessage = "Ingresa una URL válida.")]
    public string? ImagenUrl { get; set; }

    [Range(0, 999_999_999, ErrorMessage = "El precio debe ser mayor o igual a 0.")]
    public decimal PrecioBase { get; set; }

    [Range(0, 100, ErrorMessage = "El porcentaje de IVA debe estar entre 0 y 100.")]
    public decimal PorcentajeIVA { get; set; } = 19m;

    [Range(1, int.MaxValue, ErrorMessage = "Selecciona una categoría.")]
    public int CategoriaId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Selecciona una marca.")]
    public int MarcaId { get; set; }

    [Range(0, int.MaxValue, ErrorMessage = "El stock no puede ser negativo.")]
    public int StockDisponible { get; set; }

    [Range(0, int.MaxValue, ErrorMessage = "El stock mínimo no puede ser negativo.")]
    public int StockMinimo { get; set; }

    /// <summary>Token de concurrencia optimista (xmin de PostgreSQL), viaja como hidden field en el formulario de edición.</summary>
    public uint Version { get; set; }
}
