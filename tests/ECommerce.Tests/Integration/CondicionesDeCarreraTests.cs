using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using ECommerce.Tests.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Tests;

/// <summary>
/// Casos de caja gris de Alta prioridad sobre condiciones de carrera (CG-011, CG-012). No se puede
/// forzar una carrera real de hilos contra un WebApplicationFactory en un test determinista, así que
/// cada caso reproduce la secuencia de eventos que causaría el problema (retorno + webhook casi
/// juntos; una reserva que expira justo cuando otro comprador está listo) y verifica el resultado.
/// </summary>
public class CondicionesDeCarreraTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public CondicionesDeCarreraTests(CustomWebApplicationFactory factory) => _factory = factory;

    private static StringContent JsonBody(string json)
    {
        var contenido = new StringContent(json, Encoding.UTF8);
        contenido.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return contenido;
    }

    private static string EventoAprobado(string referencia, string transaccionId) => $$"""
        {
            "data": { "transaction": { "id": "{{transaccionId}}", "reference": "{{referencia}}", "status": "APPROVED", "payment_method_type": "CARD" } },
            "signature": { "checksum": "no-importa-el-fake-lo-ignora", "properties": ["transaction.id"] },
            "timestamp": 1234567890
        }
        """;

    // CG-011: el navegador vuelve a /Pagos/Retorno y, casi al mismo tiempo, Wompi notifica por el
    // webhook — la segunda vía que llegue no debe reprocesar el pago ni duplicar la factura/correo.
    [Fact]
    public async Task RetornoYWebhookParaElMismoPedido_SoloUnaViaProcesaElPago()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("carrera-retorno-webhook");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("CAM-0005");

        await cliente.AgregarAlCarritoAsync(productoId, 1);
        await cliente.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioId);
        await cliente.ConfirmarCheckoutAsync(direccionId);
        var pedido = await _factory.ObtenerUltimoPedidoAsync(usuarioId);

        // Vía 1: el navegador vuelve del checkout de Wompi.
        var retorno = await cliente.SimularRetornoDePagoAsync(_factory, pedido.NumeroPedido, aprobado: true);
        Assert.Equal(HttpStatusCode.Redirect, retorno.StatusCode);
        var correosTrasRetorno = _factory.EmailSender.Enviados.Count;

        // Vía 2: casi al mismo tiempo, llega la notificación server-a-server de Wompi para el mismo pedido.
        _factory.PaymentGateway.ProximaFirmaValida = true;
        var anonimo = _factory.ClienteSinRedireccionAutomatica();
        var webhook = await anonimo.PostAsync("/webhooks/wompi", JsonBody(EventoAprobado(pedido.NumeroPedido, "tx-carrera-webhook")));
        Assert.Equal(HttpStatusCode.OK, webhook.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var pedidoFinal = await ctx.Pedidos.FirstAsync(p => p.Id == pedido.Id);
        Assert.Equal(EstadoPedido.Pagado, pedidoFinal.Estado); // sigue Pagado, no hay un segundo procesamiento
        Assert.Equal(correosTrasRetorno, _factory.EmailSender.Enviados.Count); // el webhook duplicado no mandó otro correo
    }

    // CG-012: si la reserva de A vence antes de que confirme, y B alcanza a comprar el stock liberado,
    // A no debe poder completar su compra por encima del stock real disponible.
    [Fact]
    public async Task ReservaQueExpiraDuranteElCheckout_NoPermiteSobreventaAlSegundoComprador()
    {
        var (clienteA, emailA, _) = await _factory.ClienteRegistradoAsync("carrera-reserva-a");
        var usuarioIdA = await _factory.ObtenerUsuarioIdPorEmailAsync(emailA);
        var (productoId, stockTotal) = await _factory.ObtenerProductoSembradoAsync("CAM-0006");

        // A reserva TODO el stock al entrar al checkout (ObtenerCheckoutAsync reserva al vuelo).
        await clienteA.AgregarAlCarritoAsync(productoId, stockTotal);
        var checkoutA = await clienteA.GetAsync("/Checkout");
        Assert.Equal(HttpStatusCode.OK, checkoutA.StatusCode);

        // Se cumple el plazo de la reserva (se fuerza la fecha en vez de esperar los minutos reales)
        // y el BackgroundService la libera — se simula esa liberación llamando al Service directo.
        using (var scope = _factory.Services.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var reservasDeA = await ctx.ReservasInventario.Where(r => r.ProductoId == productoId && r.SesionId == usuarioIdA).ToListAsync();
            Assert.NotEmpty(reservasDeA);
            foreach (var r in reservasDeA) r.FechaExpiracion = DateTime.UtcNow.AddMinutes(-1);
            await ctx.SaveChangesAsync();

            var inventario = scope.ServiceProvider.GetRequiredService<IInventarioService>();
            await inventario.LiberarReservasExpiradasAsync();
        }

        // B llega después y alcanza a comprar todo el stock que A ya no tiene reservado.
        var (clienteB, emailB, _) = await _factory.ClienteRegistradoAsync("carrera-reserva-b");
        var usuarioIdB = await _factory.ObtenerUsuarioIdPorEmailAsync(emailB);
        await clienteB.AgregarAlCarritoAsync(productoId, stockTotal);
        await clienteB.AgregarDireccionAsync();
        var direccionB = await _factory.ObtenerUltimaDireccionIdAsync(usuarioIdB);
        var confirmadoB = await clienteB.ConfirmarCheckoutAsync(direccionB);
        Assert.Equal(HttpStatusCode.Redirect, confirmadoB.StatusCode);

        using var verificacion = _factory.Services.CreateScope();
        var ctxVerificacion = verificacion.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True(await ctxVerificacion.Pedidos.AnyAsync(p => p.UsuarioId == usuarioIdB), "B debería haber podido comprar el stock que A dejó de tener reservado.");

        // A intenta confirmar de todas formas — no debe generar sobreventa (ni pedido, ni excepción sin manejar).
        await clienteA.AgregarDireccionAsync();
        var direccionA = await _factory.ObtenerUltimaDireccionIdAsync(usuarioIdA);
        var confirmadoA = await clienteA.ConfirmarCheckoutAsync(direccionA);

        Assert.Equal(HttpStatusCode.Redirect, confirmadoA.StatusCode);
        Assert.Contains("/Checkout", confirmadoA.Headers.Location!.ToString());
        Assert.False(await ctxVerificacion.Pedidos.AnyAsync(p => p.UsuarioId == usuarioIdA), "A no debería tener un pedido creado: B ya se había llevado el stock.");
    }

    // CG-013: el admin marca el pedido como Enviado justo cuando el cliente intenta cancelarlo. La
    // máquina de estados de PedidoService no permite reordenar estas dos acciones: cualquiera que
    // llegue primero define el estado, y la otra debe fallar sin corromper nada.
    [Fact]
    public async Task AdminMarcaEnviadoMientrasClienteCancela_SoloUnaAccionQuedaAplicada()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("carrera-enviado-cancela");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var admin = await _factory.ClienteAdminAsync();
        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("BER-0002");

        await cliente.AgregarAlCarritoAsync(productoId, 1);
        await cliente.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioId);
        await cliente.ConfirmarCheckoutAsync(direccionId);
        var pedido = await _factory.ObtenerUltimoPedidoAsync(usuarioId);
        await cliente.SimularRetornoDePagoAsync(_factory, pedido.NumeroPedido, aprobado: true); // queda Pagado

        // El admin "gana la carrera": marca Enviado antes de que el cliente cancele.
        var enviado = await admin.CambiarEstadoAdminAsync(pedido.Id, "Enviado");
        Assert.Equal(HttpStatusCode.Redirect, enviado.StatusCode);

        var cancelado = await cliente.EnviarFormularioDesdeAsync($"/Pedidos/Detalle/{pedido.Id}", "/Pedidos/Cancelar",
            new Dictionary<string, string> { ["pedidoId"] = pedido.Id.ToString() });
        Assert.Equal(HttpStatusCode.Redirect, cancelado.StatusCode); // no truena, pero tampoco cancela

        using (var scope = _factory.Services.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pedidoIntermedio = await ctx.Pedidos.FirstAsync(p => p.Id == pedido.Id);
            Assert.Equal(EstadoPedido.Enviado, pedidoIntermedio.Estado); // el cancelar tardío no lo tocó
        }

        // El estado sigue siendo consistente para operaciones futuras: el admin puede seguir avanzando el flujo.
        var entregado = await admin.CambiarEstadoAdminAsync(pedido.Id, "Entregado");
        Assert.Equal(HttpStatusCode.Redirect, entregado.StatusCode);

        using var verificacion = _factory.Services.CreateScope();
        var ctxVerificacion = verificacion.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var pedidoFinal = await ctxVerificacion.Pedidos.FirstAsync(p => p.Id == pedido.Id);
        Assert.Equal(EstadoPedido.Entregado, pedidoFinal.Estado);
    }
}
