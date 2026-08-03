using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using ECommerce.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

public class CatalogoController : Controller
{
    private readonly IProductoService _productoService;

    public CatalogoController(IProductoService productoService)
    {
        _productoService = productoService;
    }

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
        var producto = await _productoService.ObtenerDetalleAsync(id, ct);
        if (producto is null) return NotFound();

        return View(producto);
    }
}
