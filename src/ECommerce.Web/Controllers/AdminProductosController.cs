using ECommerce.Application.DTOs.Admin;
using ECommerce.Application.Interfaces;
using ECommerce.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

[Authorize(Roles = "Admin")]
[Route("Admin/Productos")]
public class AdminProductosController : Controller
{
    private readonly IAdminCatalogoService _adminCatalogoService;

    public AdminProductosController(IAdminCatalogoService adminCatalogoService)
    {
        _adminCatalogoService = adminCatalogoService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(bool soloStockBajo = false, CancellationToken ct = default)
    {
        var vm = new AdminProductosIndexViewModel
        {
            Productos = await _adminCatalogoService.ListarProductosAsync(soloStockBajo, ct),
            SoloStockBajo = soloStockBajo
        };
        return View(vm);
    }

    [HttpGet("Crear")]
    public async Task<IActionResult> Crear(CancellationToken ct)
    {
        await CargarOpcionesAsync(ct);
        return View(new ProductoFormDto { PorcentajeIVA = 19m });
    }

    [HttpPost("Crear")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(ProductoFormDto dto, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await CargarOpcionesAsync(ct);
            return View(dto);
        }

        var resultado = await _adminCatalogoService.CrearProductoAsync(dto, ct);
        if (!resultado.Exitoso)
        {
            ModelState.AddModelError(string.Empty, resultado.MensajeError!);
            await CargarOpcionesAsync(ct);
            return View(dto);
        }

        TempData["Mensaje"] = "Producto creado correctamente.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("Editar/{id:int}")]
    public async Task<IActionResult> Editar(int id, CancellationToken ct)
    {
        var dto = await _adminCatalogoService.ObtenerProductoParaEditarAsync(id, ct);
        if (dto is null) return NotFound();

        await CargarOpcionesAsync(ct);
        return View(dto);
    }

    [HttpPost("Editar/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(int id, ProductoFormDto dto, CancellationToken ct)
    {
        dto.Id = id;

        if (!ModelState.IsValid)
        {
            await CargarOpcionesAsync(ct);
            return View(dto);
        }

        var resultado = await _adminCatalogoService.ActualizarProductoAsync(dto, ct);
        if (!resultado.Exitoso)
        {
            ModelState.AddModelError(string.Empty, resultado.MensajeError!);
            await CargarOpcionesAsync(ct);
            return View(dto);
        }

        TempData["Mensaje"] = "Producto actualizado correctamente.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("ToggleActivo/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActivo(int id, CancellationToken ct)
    {
        await _adminCatalogoService.ToggleActivoProductoAsync(id, ct);
        return RedirectToAction(nameof(Index));
    }

    private async Task CargarOpcionesAsync(CancellationToken ct)
    {
        ViewBag.Categorias = await _adminCatalogoService.ListarOpcionesCategoriaAsync(ct);
        ViewBag.Marcas = await _adminCatalogoService.ListarOpcionesMarcaAsync(ct);
    }
}
