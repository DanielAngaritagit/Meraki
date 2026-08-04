using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

[Authorize(Roles = "Admin")]
[Route("Admin/Pedidos")]
public class AdminPedidosController : Controller
{
    private readonly IPedidoService _pedidoService;

    public AdminPedidosController(IPedidoService pedidoService)
    {
        _pedidoService = pedidoService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        return View(await _pedidoService.ListarTodosAsync(ct));
    }

    [HttpGet("Detalle/{id:int}")]
    public async Task<IActionResult> Detalle(int id, CancellationToken ct)
    {
        var pedido = await _pedidoService.ObtenerDetalleAsync(id, usuarioId: string.Empty, esAdmin: true, ct);
        if (pedido is null) return NotFound();
        return View(pedido);
    }

    [HttpPost("CambiarEstado")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CambiarEstado(CambiarEstadoRequest request, CancellationToken ct)
    {
        var resultado = await _pedidoService.CambiarEstadoAsync(request, ct);
        TempData[resultado.Exitoso ? "Mensaje" : "Error"] = resultado.Exitoso
            ? "Estado del pedido actualizado."
            : resultado.MensajeError;

        return RedirectToAction(nameof(Detalle), new { id = request.PedidoId });
    }
}
