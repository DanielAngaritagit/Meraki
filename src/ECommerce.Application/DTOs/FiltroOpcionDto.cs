namespace ECommerce.Application.DTOs;

/// <summary>Par Id/Nombre para poblar los <select> de categoría y marca en el sidebar de filtros.</summary>
public class FiltroOpcionDto
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
}
