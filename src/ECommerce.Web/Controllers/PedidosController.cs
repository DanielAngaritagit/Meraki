using System.Security.Claims;
using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

[Authorize]
public class PedidosController : Controller
{
    private readonly IPedidoService _pedidoService;
    private readonly IFacturaService _facturaService;
    private readonly IRetractoService _retractoService;

    public PedidosController(IPedidoService pedidoService, IFacturaService facturaService, IRetractoService retractoService)
    {
        _pedidoService = pedidoService;
        _facturaService = facturaService;
        _retractoService = retractoService;
    }

    private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        return View(await _pedidoService.ObtenerPedidosDeUsuarioAsync(UsuarioId, ct));
    }

    [HttpGet("Pedidos/Detalle/{id:int}")]
    public async Task<IActionResult> Detalle(int id, CancellationToken ct)
    {
        var pedido = await _pedidoService.ObtenerDetalleAsync(id, UsuarioId, esAdmin: false, ct);
        if (pedido is null) return NotFound();
        return View(pedido);
    }

    [HttpGet("Pedidos/Confirmacion/{id:int}")]
    public async Task<IActionResult> Confirmacion(int id, CancellationToken ct)
    {
        var pedido = await _pedidoService.ObtenerDetalleAsync(id, UsuarioId, esAdmin: false, ct);
        if (pedido is null) return NotFound();
        return View(pedido);
    }

    [HttpGet("Pedidos/Factura/{id:int}")]
    public async Task<IActionResult> Factura(int id, CancellationToken ct)
    {
        var resultado = await _facturaService.GenerarPdfAsync(id, UsuarioId, esAdmin: false, ct);
        if (resultado is null) return NotFound();
        return File(resultado.Value.Pdf, "application/pdf", resultado.Value.NombreArchivo);
    }

    [HttpPost("Pedidos/SolicitarRetracto")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SolicitarRetracto(SolicitarRetractoRequest request, CancellationToken ct)
    {
        var resultado = await _retractoService.SolicitarAsync(UsuarioId, request, ct);
        TempData[resultado.Exitoso ? "Mensaje" : "Error"] = resultado.Exitoso
            ? "Solicitud de retracto enviada. Un administrador la revisará pronto."
            : resultado.MensajeError;

        return RedirectToAction(nameof(Detalle), new { id = request.PedidoId });
    }

    [HttpPost("Pedidos/Cancelar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancelar(int pedidoId, CancellationToken ct)
    {
        var resultado = await _pedidoService.CancelarAsync(UsuarioId, pedidoId, ct);
        TempData[resultado.Exitoso ? "Mensaje" : "Error"] = resultado.Exitoso
            ? "Pedido cancelado. El stock fue devuelto al inventario."
            : resultado.MensajeError;

        return RedirectToAction(nameof(Detalle), new { id = pedidoId });
    }
}
