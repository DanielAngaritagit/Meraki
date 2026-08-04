using ECommerce.Application.DTOs.Admin;
using ECommerce.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

[Authorize(Roles = "Admin")]
[Route("Admin/Marcas")]
public class AdminMarcasController : Controller
{
    private readonly IAdminCatalogoService _adminCatalogoService;

    public AdminMarcasController(IAdminCatalogoService adminCatalogoService)
    {
        _adminCatalogoService = adminCatalogoService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        return View(await _adminCatalogoService.ListarMarcasAsync(ct));
    }

    [HttpGet("Crear")]
    public IActionResult Crear() => View(new MarcaFormDto());

    [HttpPost("Crear")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(MarcaFormDto dto, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(dto);

        var resultado = await _adminCatalogoService.CrearMarcaAsync(dto, ct);
        if (!resultado.Exitoso)
        {
            ModelState.AddModelError(string.Empty, resultado.MensajeError!);
            return View(dto);
        }

        TempData["Mensaje"] = "Marca creada correctamente.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("Editar/{id:int}")]
    public async Task<IActionResult> Editar(int id, CancellationToken ct)
    {
        var dto = await _adminCatalogoService.ObtenerMarcaParaEditarAsync(id, ct);
        if (dto is null) return NotFound();
        return View(dto);
    }

    [HttpPost("Editar/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(int id, MarcaFormDto dto, CancellationToken ct)
    {
        dto.Id = id;
        if (!ModelState.IsValid) return View(dto);

        var resultado = await _adminCatalogoService.ActualizarMarcaAsync(dto, ct);
        if (!resultado.Exitoso)
        {
            ModelState.AddModelError(string.Empty, resultado.MensajeError!);
            return View(dto);
        }

        TempData["Mensaje"] = "Marca actualizada correctamente.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("ToggleActiva/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActiva(int id, CancellationToken ct)
    {
        await _adminCatalogoService.ToggleActivaMarcaAsync(id, ct);
        return RedirectToAction(nameof(Index));
    }
}
