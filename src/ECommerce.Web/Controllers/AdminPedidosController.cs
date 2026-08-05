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
    private readonly IFacturaService _facturaService;
    private readonly IRetractoService _retractoService;

    public AdminPedidosController(IPedidoService pedidoService, IFacturaService facturaService, IRetractoService retractoService)
    {
        _pedidoService = pedidoService;
        _facturaService = facturaService;
        _retractoService = retractoService;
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

    [HttpGet("Factura/{id:int}")]
    public async Task<IActionResult> Factura(int id, CancellationToken ct)
    {
        var resultado = await _facturaService.GenerarPdfAsync(id, usuarioId: string.Empty, esAdmin: true, ct);
        if (resultado is null) return NotFound();
        return File(resultado.Value.Pdf, "application/pdf", resultado.Value.NombreArchivo);
    }

    [HttpPost("ResolverRetracto")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResolverRetracto(ResolverRetractoRequest request, CancellationToken ct)
    {
        var resultado = await _retractoService.ResolverAsync(request, ct);
        TempData[resultado.Exitoso ? "Mensaje" : "Error"] = resultado.Exitoso
            ? (request.Aprobar ? "Retracto aprobado: el pedido pasó a Reembolsado y se restituyó el stock." : "Retracto rechazado.")
            : resultado.MensajeError;

        return RedirectToAction(nameof(Detalle), new { id = request.PedidoId });
    }
}
