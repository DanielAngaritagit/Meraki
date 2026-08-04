using ECommerce.Application.DTOs.Admin;
using ECommerce.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

[Authorize(Roles = "Admin")]
[Route("Admin/Categorias")]
public class AdminCategoriasController : Controller
{
    private readonly IAdminCatalogoService _adminCatalogoService;

    public AdminCategoriasController(IAdminCatalogoService adminCatalogoService)
    {
        _adminCatalogoService = adminCatalogoService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        return View(await _adminCatalogoService.ListarCategoriasAsync(ct));
    }

    [HttpGet("Crear")]
    public async Task<IActionResult> Crear(CancellationToken ct)
    {
        await CargarOpcionesAsync(ct);
        return View(new CategoriaFormDto());
    }

    [HttpPost("Crear")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(CategoriaFormDto dto, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await CargarOpcionesAsync(ct);
            return View(dto);
        }

        var resultado = await _adminCatalogoService.CrearCategoriaAsync(dto, ct);
        if (!resultado.Exitoso)
        {
            ModelState.AddModelError(string.Empty, resultado.MensajeError!);
            await CargarOpcionesAsync(ct);
            return View(dto);
        }

        TempData["Mensaje"] = "Categoría creada correctamente.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("Editar/{id:int}")]
    public async Task<IActionResult> Editar(int id, CancellationToken ct)
    {
        var dto = await _adminCatalogoService.ObtenerCategoriaParaEditarAsync(id, ct);
        if (dto is null) return NotFound();

        await CargarOpcionesAsync(ct, excluirId: id);
        return View(dto);
    }

    [HttpPost("Editar/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(int id, CategoriaFormDto dto, CancellationToken ct)
    {
        dto.Id = id;

        if (!ModelState.IsValid)
        {
            await CargarOpcionesAsync(ct, excluirId: id);
            return View(dto);
        }

        var resultado = await _adminCatalogoService.ActualizarCategoriaAsync(dto, ct);
        if (!resultado.Exitoso)
        {
            ModelState.AddModelError(string.Empty, resultado.MensajeError!);
            await CargarOpcionesAsync(ct, excluirId: id);
            return View(dto);
        }

        TempData["Mensaje"] = "Categoría actualizada correctamente.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("ToggleActiva/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActiva(int id, CancellationToken ct)
    {
        await _adminCatalogoService.ToggleActivaCategoriaAsync(id, ct);
        return RedirectToAction(nameof(Index));
    }

    private async Task CargarOpcionesAsync(CancellationToken ct, int? excluirId = null)
    {
        var opciones = await _adminCatalogoService.ListarOpcionesCategoriaPadreAsync(ct);
        ViewBag.CategoriasPadre = excluirId.HasValue ? opciones.Where(o => o.Id != excluirId.Value).ToList() : opciones;
    }
}
