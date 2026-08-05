using ECommerce.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

[Authorize(Roles = "Admin")]
[Route("Admin/Resenas")]
public class AdminResenasController : Controller
{
    private readonly IResenaService _resenaService;

    public AdminResenasController(IResenaService resenaService)
    {
        _resenaService = resenaService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        return View(await _resenaService.ListarTodasAsync(ct));
    }

    [HttpPost("Eliminar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Eliminar(int id, CancellationToken ct)
    {
        var resultado = await _resenaService.EliminarAsync(id, ct);
        TempData[resultado.Exitoso ? "Mensaje" : "Error"] = resultado.Exitoso
            ? "Reseña eliminada."
            : resultado.MensajeError;

        return RedirectToAction(nameof(Index));
    }
}
