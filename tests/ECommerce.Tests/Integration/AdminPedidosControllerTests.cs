using System.Net;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using ECommerce.Tests.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Tests;

/// <summary>Casos de caja negra de Alta prioridad para el panel Admin de pedidos y retracto (CN-041, CN-042).</summary>
public class AdminPedidosControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AdminPedidosControllerTests(CustomWebApplicationFactory factory) => _factory = factory;

    private async Task<Domain.Entities.Pedido> RecargarPedidoAsync(int id)
    {
        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await ctx.Pedidos.FirstAsync(p => p.Id == id);
    }

    // CN-041: un pedido Entregado no puede "retroceder" a PendientePago desde el panel admin.
    [Fact]
    public async Task CambiarEstado_ATransicionNoPermitidaDesdeEntregado_EsRechazadaYElPedidoNoCambia()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("admin-transicion-invalida");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var admin = await _factory.ClienteAdminAsync();

        var pedido = await _factory.ComprarHastaEntregadoAsync(cliente, admin, usuarioId, sku: "TEN-0001");

        var respuesta = await admin.CambiarEstadoAdminAsync(pedido.Id, "PendientePago");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode); // redirige al detalle con TempData["Error"], no truena

        var pedidoFinal = await RecargarPedidoAsync(pedido.Id);
        Assert.Equal(EstadoPedido.Entregado, pedidoFinal.Estado);
    }

    // CN-042: aprobar una solicitud de retracto pasa el pedido a Reembolsado, restituye stock y notifica por correo.
    [Fact]
    public async Task ResolverRetracto_Aprobado_PasaAReembolsadoRestituyeStockYEnviaCorreo()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("admin-retracto-aprobado");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var admin = await _factory.ClienteAdminAsync();

        var pedido = await _factory.ComprarHastaEntregadoAsync(cliente, admin, usuarioId, sku: "TEN-0002");
        var (_, stockTrasEntrega) = await _factory.ObtenerProductoSembradoAsync("TEN-0002");

        var solicitud = await cliente.EnviarFormularioDesdeAsync($"/Pedidos/Detalle/{pedido.Id}", "/Pedidos/SolicitarRetracto",
            new Dictionary<string, string> { ["PedidoId"] = pedido.Id.ToString(), ["Motivo"] = "No era la talla que esperaba." });
        Assert.Equal(HttpStatusCode.Redirect, solicitud.StatusCode);

        var correosAntes = _factory.EmailSender.Enviados.Count;

        var resuelto = await admin.EnviarFormularioDesdeAsync($"/Admin/Pedidos/Detalle/{pedido.Id}", "/Admin/Pedidos/ResolverRetracto",
            new Dictionary<string, string> { ["PedidoId"] = pedido.Id.ToString(), ["Aprobar"] = "true", ["Observacion"] = "Aprobado, el cliente devuelve el producto sin usar." });
        Assert.Equal(HttpStatusCode.Redirect, resuelto.StatusCode);

        var pedidoFinal = await RecargarPedidoAsync(pedido.Id);
        Assert.Equal(EstadoPedido.Reembolsado, pedidoFinal.Estado);

        var (_, stockTrasRetracto) = await _factory.ObtenerProductoSembradoAsync("TEN-0002");
        Assert.True(stockTrasRetracto > stockTrasEntrega, "El stock debería subir tras aprobar el retracto.");

        Assert.True(_factory.EmailSender.Enviados.Count > correosAntes, "Debería enviarse un correo notificando la resolución del retracto.");
    }

    // CN-043: resolver dos veces la misma solicitud de retracto — la segunda vez debe rechazarse.
    [Fact]
    public async Task ResolverRetracto_SolicitudYaResuelta_LaSegundaVezEsRechazada()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("admin-retracto-doble");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var admin = await _factory.ClienteAdminAsync();
        var pedido = await _factory.ComprarHastaEntregadoAsync(cliente, admin, usuarioId, sku: "TEN-0004");

        await cliente.EnviarFormularioDesdeAsync($"/Pedidos/Detalle/{pedido.Id}", "/Pedidos/SolicitarRetracto",
            new Dictionary<string, string> { ["PedidoId"] = pedido.Id.ToString(), ["Motivo"] = "No me gustó" });

        var primeraResolucion = await admin.EnviarFormularioDesdeAsync($"/Admin/Pedidos/Detalle/{pedido.Id}", "/Admin/Pedidos/ResolverRetracto",
            new Dictionary<string, string> { ["PedidoId"] = pedido.Id.ToString(), ["Aprobar"] = "true" });
        Assert.Equal(HttpStatusCode.Redirect, primeraResolucion.StatusCode);

        var segundaResolucion = await admin.EnviarFormularioDesdeAsync($"/Admin/Pedidos/Detalle/{pedido.Id}", "/Admin/Pedidos/ResolverRetracto",
            new Dictionary<string, string> { ["PedidoId"] = pedido.Id.ToString(), ["Aprobar"] = "false" });

        Assert.Equal(HttpStatusCode.Redirect, segundaResolucion.StatusCode); // redirige igual, con TempData["Error"], no truena

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var retracto = await ctx.DerechosRetracto.FirstAsync(r => r.PedidoId == pedido.Id);
        Assert.Equal(ECommerce.Domain.Enums.EstadoRetracto.Aprobado, retracto.Estado); // la segunda resolución (rechazar) no alcanzó a aplicarse
    }
}
