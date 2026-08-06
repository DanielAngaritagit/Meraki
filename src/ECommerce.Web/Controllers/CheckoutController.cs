using System.Security.Claims;
using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

[Authorize]
public class CheckoutController : Controller
{
    private readonly IPedidoService _pedidoService;

    public CheckoutController(IPedidoService pedidoService)
    {
        _pedidoService = pedidoService;
    }

    private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var checkout = await _pedidoService.ObtenerCheckoutAsync(UsuarioId, ct);
        if (checkout is null)
        {
            TempData["Mensaje"] = "Tu carrito está vacío.";
            return RedirectToAction("Index", "Carrito");
        }

        return View(checkout);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AgregarDireccion(DireccionEnvioFormDto dto, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorDireccion"] = "Revisa los datos de la dirección — hay campos obligatorios sin completar.";
            return RedirectToAction(nameof(Index));
        }

        await _pedidoService.AgregarDireccionAsync(UsuarioId, dto, ct);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirmar(ConfirmarCheckoutRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorConfirmar"] = "Selecciona una dirección de envío.";
            return RedirectToAction(nameof(Index));
        }

        var urlRetorno = Url.Action("Retorno", "Pagos", null, Request.Scheme)!;
        var resultado = await _pedidoService.ConfirmarCompraAsync(UsuarioId, request, urlRetorno, ct);
        if (!resultado.Exitoso)
        {
            TempData["ErrorConfirmar"] = resultado.MensajeError;
            return RedirectToAction(nameof(Index));
        }

        return Redirect(resultado.UrlPago!);
    }
}
