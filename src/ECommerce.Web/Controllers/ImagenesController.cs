using ECommerce.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Web.Controllers;

/// <summary>
/// Sirve las fotos de producto guardadas en la base de datos. Pública (el catálogo las muestra a
/// cualquier visitante). La foto de un Id nunca cambia —cambiar la foto crea un Id nuevo—, así que el
/// navegador puede guardarla en caché por un año sin volver a pedirla.
/// </summary>
[Route("imagenes")]
public class ImagenesController : Controller
{
    private readonly IUnitOfWork _unitOfWork;

    public ImagenesController(IUnitOfWork unitOfWork) => _unitOfWork = unitOfWork;

    [HttpGet("{id:int}")]
    [ResponseCache(Duration = 31536000, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> Obtener(int id, CancellationToken ct)
    {
        var imagen = await _unitOfWork.ImagenesProducto.Query()
            .AsNoTracking()
            .Where(i => i.Id == id)
            .Select(i => new { i.Contenido, i.ContentType })
            .FirstOrDefaultAsync(ct);

        if (imagen is null) return NotFound();
        return File(imagen.Contenido, imagen.ContentType);
    }
}
