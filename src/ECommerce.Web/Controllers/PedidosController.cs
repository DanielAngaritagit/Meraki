using System.Security.Claims;
using ECommerce.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

[Authorize]
public class PedidosController : Controller
{
    private readonly IPedidoService _pedidoService;

    public PedidosController(IPedidoService pedidoService)
    {
        _pedidoService = pedidoService;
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
}
