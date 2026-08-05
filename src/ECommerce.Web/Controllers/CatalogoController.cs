using System.Security.Claims;
using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using ECommerce.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

public class CatalogoController : Controller
{
    private readonly IProductoService _productoService;
    private readonly IResenaService _resenaService;

    public CatalogoController(IProductoService productoService, IResenaService resenaService)
    {
        _productoService = productoService;
        _resenaService = resenaService;
    }

    private string? UsuarioId => User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] CatalogoFiltroDto filtro, CancellationToken ct)
    {
        var vm = new CatalogoIndexViewModel
        {
            Filtro = filtro,
            Resultado = await _productoService.BuscarAsync(filtro, ct),
            Categorias = await _productoService.ObtenerCategoriasAsync(ct),
            Marcas = await _productoService.ObtenerMarcasAsync(ct)
        };

        return View(vm);
    }

    /// <summary>Endpoint consumido por catalogo.js vía fetch: devuelve solo el grid renderizado, sin layout.</summary>
    [HttpGet]
    public async Task<IActionResult> Grid([FromQuery] CatalogoFiltroDto filtro, CancellationToken ct)
    {
        var resultado = await _productoService.BuscarAsync(filtro, ct);
        return PartialView("_CatalogoGrid", new CatalogoGridViewModel { Filtro = filtro, Resultado = resultado });
    }

    [HttpGet]
    public async Task<IActionResult> Detalle(int id, CancellationToken ct)
    {
        var producto = await _productoService.ObtenerDetalleAsync(id, UsuarioId, ct);
        if (producto is null) return NotFound();

        return View(producto);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resenar(CrearResenaRequest request, CancellationToken ct)
    {
        var resultado = await _resenaService.CrearAsync(UsuarioId!, request, ct);
        TempData[resultado.Exitoso ? "Mensaje" : "Error"] = resultado.Exitoso
            ? "¡Gracias por tu reseña!"
            : resultado.MensajeError;

        return RedirectToAction(nameof(Detalle), new { id = request.ProductoId });
    }
}
