using System.Text.Json;
using ECommerce.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Web.Controllers;

public class PagosController : Controller
{
    private readonly IPedidoService _pedidoService;
    private readonly IPaymentGateway _paymentGateway;
    private readonly ILogger<PagosController> _logger;

    public PagosController(IPedidoService pedidoService, IPaymentGateway paymentGateway, ILogger<PagosController> logger)
    {
        _pedidoService = pedidoService;
        _paymentGateway = paymentGateway;
        _logger = logger;
    }

    /// <summary>A dónde Wompi redirige el navegador del comprador tras el pago. Nunca confía en el query string solo — siempre reconsulta el estado real por la API.</summary>
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Retorno(string id, CancellationToken ct)
    {
        var transaccion = await _paymentGateway.ConsultarTransaccionAsync(id, ct);
        if (transaccion is null)
        {
            TempData["ErrorConfirmar"] = "No pudimos confirmar el estado de tu pago todavía. Si el dinero fue descontado, contáctanos.";
            return RedirectToAction("Index", "Checkout");
        }

        var aprobado = transaccion.Estado == "APPROVED";
        var resultado = await _pedidoService.ProcesarResultadoPagoAsync(transaccion.Referencia, aprobado, transaccion.Id, transaccion.MedioPago, ct);
        if (!resultado.Exitoso)
        {
            TempData["ErrorConfirmar"] = "No encontramos el pedido asociado a este pago. Contáctanos si el pago fue exitoso.";
            return RedirectToAction("Index", "Checkout");
        }

        if (!aprobado)
        {
            TempData["ErrorConfirmar"] = "Tu pago no fue aprobado. Puedes intentarlo de nuevo.";
            return RedirectToAction("Index", "Checkout");
        }

        return RedirectToAction("Confirmacion", "Pedidos", new { id = resultado.Id });
    }

    /// <summary>
    /// Notificación server-a-server de Wompi (evento "transaction.updated"). Es la fuente de verdad
    /// recomendada por Wompi — el regreso del navegador (Retorno) es solo UX, no validación. Lo llama
    /// el servidor de Wompi, no un navegador con sesión: sin [Authorize], sin antiforgery.
    /// </summary>
    [HttpPost]
    [Route("webhooks/wompi")]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        string cuerpo;
        using (var lector = new StreamReader(Request.Body))
            cuerpo = await lector.ReadToEndAsync(ct);

        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(cuerpo);
        }
        catch (JsonException)
        {
            _logger.LogWarning("Webhook de Wompi con cuerpo que no es JSON válido.");
            return Ok();
        }

        using (documento)
        {
            var raiz = documento.RootElement;
            if (!raiz.TryGetProperty("data", out var data) ||
                !raiz.TryGetProperty("signature", out var firma) ||
                !raiz.TryGetProperty("timestamp", out var timestampEl))
            {
                _logger.LogWarning("Webhook de Wompi con formato inesperado — se ignora.");
                return Ok();
            }

            var checksumRecibido = firma.GetProperty("checksum").GetString() ?? string.Empty;
            var propiedades = firma.GetProperty("properties").EnumerateArray().Select(p => p.GetString() ?? string.Empty).ToList();
            var timestamp = timestampEl.GetInt64();
            var valoresEnOrden = propiedades.Select(ruta => ResolverValorJson(data, ruta));

            if (!_paymentGateway.ValidarFirmaEvento(checksumRecibido, valoresEnOrden, timestamp))
            {
                _logger.LogWarning("Webhook de Wompi con firma inválida — se ignora.");
                return Ok();
            }

            var transaccion = data.GetProperty("transaction");
            var referencia = transaccion.GetProperty("reference").GetString() ?? string.Empty;
            var estado = transaccion.GetProperty("status").GetString() ?? string.Empty;
            var transaccionId = transaccion.GetProperty("id").GetString() ?? string.Empty;
            var medioPago = transaccion.TryGetProperty("payment_method_type", out var medioPagoEl) ? medioPagoEl.GetString() : null;

            await _pedidoService.ProcesarResultadoPagoAsync(referencia, estado == "APPROVED", transaccionId, medioPago, ct);
        }

        return Ok();
    }

    /// <summary>Navega una ruta tipo "transaction.id" dentro del objeto "data" del evento de Wompi.</summary>
    private static string ResolverValorJson(JsonElement data, string ruta)
    {
        var actual = data;
        foreach (var segmento in ruta.Split('.'))
            actual = actual.GetProperty(segmento);

        return actual.ValueKind == JsonValueKind.String ? actual.GetString() ?? string.Empty : actual.GetRawText();
    }
}
