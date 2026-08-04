using System.Security.Claims;
using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

[AutoValidateAntiforgeryToken]
public class CarritoController : Controller
{
    private readonly ICarritoService _carritoService;

    public CarritoController(ICarritoService carritoService)
    {
        _carritoService = carritoService;
    }

    private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public IActionResult Index()
    {
        return View();
    }

    /// <summary>
    /// Único endpoint de renderizado del carrito: si el usuario está autenticado, BD es la fuente
    /// de verdad e ignora el body; si es invitado, cotiza contra BD los ítems que manda el JS desde
    /// localStorage, sin persistir nada.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Contenido([FromBody] List<ItemCarritoInvitadoDto>? itemsInvitado, CancellationToken ct)
    {
        var resumen = User.Identity?.IsAuthenticated == true
            ? await _carritoService.ObtenerParaUsuarioAsync(UsuarioId, ct)
            : await _carritoService.CotizarInvitadoAsync(itemsInvitado ?? [], ct);

        return PartialView("_CarritoContenido", resumen);
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Agregar([FromBody] AgregarAlCarritoRequest request, CancellationToken ct)
    {
        var resumen = await _carritoService.AgregarAsync(UsuarioId, request.ProductoId, request.Cantidad, ct);
        return PartialView("_CarritoContenido", resumen);
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> ActualizarCantidad([FromBody] ActualizarCantidadRequest request, CancellationToken ct)
    {
        var resumen = await _carritoService.ActualizarCantidadAsync(UsuarioId, request.ProductoId, request.Cantidad, ct);
        return PartialView("_CarritoContenido", resumen);
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Eliminar([FromBody] EliminarDelCarritoRequest request, CancellationToken ct)
    {
        var resumen = await _carritoService.EliminarAsync(UsuarioId, request.ProductoId, ct);
        return PartialView("_CarritoContenido", resumen);
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Sincronizar([FromBody] List<ItemCarritoInvitadoDto> itemsInvitado, CancellationToken ct)
    {
        var resumen = await _carritoService.SincronizarAsync(UsuarioId, itemsInvitado, ct);
        return PartialView("_CarritoContenido", resumen);
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Contador(CancellationToken ct)
    {
        var cantidad = await _carritoService.ContarItemsAsync(UsuarioId, ct);
        return Json(new { cantidad });
    }
}

public class AgregarAlCarritoRequest
{
    public int ProductoId { get; set; }
    public int Cantidad { get; set; } = 1;
}

public class ActualizarCantidadRequest
{
    public int ProductoId { get; set; }
    public int Cantidad { get; set; }
}

public class EliminarDelCarritoRequest
{
    public int ProductoId { get; set; }
}
