using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using ECommerce.Tests.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Tests;

/// <summary>
/// Casos de caja gris de Alta prioridad para /webhooks/wompi (CG-007, CG-008, CG-009). Es la ruta que
/// llama el servidor de Wompi, no un navegador: sin antiforgery, sin sesión — se prueba con JSON crudo.
/// PaymentGatewayFalso.ProximaFirmaValida decide si "ValidarFirmaEvento" acepta o rechaza el evento,
/// así se puede probar la rama sin tener que calcular un HMAC real.
/// </summary>
public class WebhookWompiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public WebhookWompiTests(CustomWebApplicationFactory factory) => _factory = factory;

    private static StringContent JsonBody(string json)
    {
        var contenido = new StringContent(json, Encoding.UTF8);
        contenido.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return contenido;
    }

    private static string EventoAprobado(string referencia, string transaccionId) => EventoConEstado(referencia, transaccionId, "APPROVED");

    private static string EventoConEstado(string referencia, string transaccionId, string estado) => $$"""
        {
            "data": {
                "transaction": {
                    "id": "{{transaccionId}}",
                    "reference": "{{referencia}}",
                    "status": "{{estado}}",
                    "payment_method_type": "CARD"
                }
            },
            "signature": { "checksum": "no-importa-el-fake-lo-ignora", "properties": ["transaction.id", "transaction.status"] },
            "timestamp": 1234567890
        }
        """;

    private async Task<Domain.Entities.Pedido> RecargarPedidoAsync(int id)
    {
        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await ctx.Pedidos.FirstAsync(p => p.Id == id);
    }

    private async Task<(HttpClient Cliente, ECommerce.Domain.Entities.Pedido Pedido)> ClienteConPedidoPendientePagoAsync(string sufijo)
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync($"webhook-{sufijo}");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("BER-0001");

        await cliente.AgregarAlCarritoAsync(productoId, 1);
        await cliente.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioId);
        await cliente.ConfirmarCheckoutAsync(direccionId);

        return (cliente, await _factory.ObtenerUltimoPedidoAsync(usuarioId));
    }

    // CG-007: firma inválida — el evento se ignora, el pedido no cambia, y aun así responde 200 (por diseño, no revela el motivo).
    [Fact]
    public async Task Webhook_ConFirmaInvalida_NoCambiaElPedidoYRespondeOk()
    {
        var (_, pedido) = await ClienteConPedidoPendientePagoAsync("firma-invalida");
        _factory.PaymentGateway.ProximaFirmaValida = false;

        var client = _factory.ClienteSinRedireccionAutomatica();
        var respuesta = await client.PostAsync("/webhooks/wompi", JsonBody(EventoAprobado(pedido.NumeroPedido, "tx-firma-invalida")));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var pedidoFinal = await RecargarPedidoAsync(pedido.Id);
        Assert.Equal(EstadoPedido.PendientePago, pedidoFinal.Estado);
    }

    // CG-008: JSON malformado o con campos faltantes — no debe tronar con 500.
    [Theory]
    [InlineData("esto no es json")]
    [InlineData("""{"data": {}}""")] // le falta "signature" y "timestamp"
    [InlineData("""{"signature": {"checksum":"x","properties":[]}, "timestamp": 1}""")] // le falta "data"
    public async Task Webhook_ConCuerpoMalformado_RespondeOkSinTronar(string cuerpoInvalido)
    {
        _factory.PaymentGateway.ProximaFirmaValida = true;
        var client = _factory.ClienteSinRedireccionAutomatica();

        var respuesta = await client.PostAsync("/webhooks/wompi", JsonBody(cuerpoInvalido));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    // CG-009: Wompi puede reintentar el mismo evento — la segunda notificación no debe reprocesar el pago.
    [Fact]
    public async Task Webhook_NotificadoDosVecesParaElMismoPedido_NoReprocesaLaSegundaVez()
    {
        var (_, pedido) = await ClienteConPedidoPendientePagoAsync("duplicado");
        _factory.PaymentGateway.ProximaFirmaValida = true;
        var client = _factory.ClienteSinRedireccionAutomatica();

        var primera = await client.PostAsync("/webhooks/wompi", JsonBody(EventoAprobado(pedido.NumeroPedido, "tx-duplicado-1")));
        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
        var correosTrasLaPrimera = _factory.EmailSender.Enviados.Count;
        var pedidoTrasLaPrimera = await RecargarPedidoAsync(pedido.Id);
        Assert.Equal(EstadoPedido.Pagado, pedidoTrasLaPrimera.Estado);

        var segunda = await client.PostAsync("/webhooks/wompi", JsonBody(EventoAprobado(pedido.NumeroPedido, "tx-duplicado-2")));
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);

        var pedidoTrasLaSegunda = await RecargarPedidoAsync(pedido.Id);
        Assert.Equal(EstadoPedido.Pagado, pedidoTrasLaSegunda.Estado); // sigue Pagado, no truena ni retrocede
        Assert.Equal(correosTrasLaPrimera, _factory.EmailSender.Enviados.Count); // no se duplicó la notificación
    }

    // CG-010: cualquier estado distinto de "APPROVED" (comparación exacta de string) se trata como no
    // aprobado — VOIDED, ERROR o PENDING terminan igual: el pedido se cancela y el stock se restituye.
    [Theory]
    [InlineData("VOIDED")]
    [InlineData("ERROR")]
    [InlineData("PENDING")]
    public async Task Webhook_ConEstadoDistintoDeApproved_SeTrataComoNoAprobado(string estado)
    {
        var (_, pedido) = await ClienteConPedidoPendientePagoAsync($"estado-{estado.ToLowerInvariant()}");
        _factory.PaymentGateway.ProximaFirmaValida = true;
        var client = _factory.ClienteSinRedireccionAutomatica();

        var respuesta = await client.PostAsync("/webhooks/wompi", JsonBody(EventoConEstado(pedido.NumeroPedido, $"tx-{estado}", estado)));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var pedidoFinal = await RecargarPedidoAsync(pedido.Id);
        Assert.Equal(EstadoPedido.Cancelado, pedidoFinal.Estado);
    }
}
