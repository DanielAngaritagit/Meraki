using System.Net;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using ECommerce.Tests.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Tests;

/// <summary>Casos de caja negra de Alta prioridad para /Pedidos (CN-025, CN-026, CN-027).</summary>
public class PedidosControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public PedidosControllerTests(CustomWebApplicationFactory factory) => _factory = factory;

    // CN-025: no se puede ver el pedido de otro usuario por id — ni error revelador, 404 llano.
    [Fact]
    public async Task Detalle_DePedidoDeOtroUsuario_DevuelveNotFound()
    {
        var (clienteA, emailA, _) = await _factory.ClienteRegistradoAsync("dueno-pedido");
        var usuarioIdA = await _factory.ObtenerUsuarioIdPorEmailAsync(emailA);

        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("GOR-0004");
        await clienteA.AgregarAlCarritoAsync(productoId, 1);
        await clienteA.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioIdA);
        await clienteA.ConfirmarCheckoutAsync(direccionId);
        var pedido = await _factory.ObtenerUltimoPedidoAsync(usuarioIdA);

        var (clienteB, _, _) = await _factory.ClienteRegistradoAsync("intruso");
        var respuesta = await clienteB.GetAsync($"/Pedidos/Detalle/{pedido.Id}");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    // CN-026: el dueño puede cancelar su propio pedido mientras está en PendientePago; se restituye el stock.
    [Fact]
    public async Task Cancelar_PedidoPropioEnPendientePago_LoCancelaYRestituyeStock()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("cancela-pendiente");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);

        var (productoId, stockInicial) = await _factory.ObtenerProductoSembradoAsync("GOR-0005");
        await cliente.AgregarAlCarritoAsync(productoId, 2);
        await cliente.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioId);
        await cliente.ConfirmarCheckoutAsync(direccionId);
        var pedido = await _factory.ObtenerUltimoPedidoAsync(usuarioId);

        var cancelado = await cliente.EnviarFormularioDesdeAsync($"/Pedidos/Detalle/{pedido.Id}", "/Pedidos/Cancelar",
            new Dictionary<string, string> { ["pedidoId"] = pedido.Id.ToString() });

        Assert.Equal(HttpStatusCode.Redirect, cancelado.StatusCode);

        var pedidoFinal = await _factory.ObtenerUltimoPedidoAsync(usuarioId);
        Assert.Equal(EstadoPedido.Cancelado, pedidoFinal.Estado);

        var (_, stockFinal) = await _factory.ObtenerProductoSembradoAsync("GOR-0005");
        Assert.Equal(stockInicial, stockFinal);
    }

    // CN-027: un pedido ya Enviado no se puede cancelar desde la vista del cliente.
    [Fact]
    public async Task Cancelar_PedidoYaEnviado_EsRechazadoYElPedidoSigueEnviado()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("cancela-enviado");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var admin = await _factory.ClienteAdminAsync();

        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("GOR-0006");
        await cliente.AgregarAlCarritoAsync(productoId, 1);
        await cliente.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioId);
        await cliente.ConfirmarCheckoutAsync(direccionId);
        var pedido = await _factory.ObtenerUltimoPedidoAsync(usuarioId);
        await cliente.SimularRetornoDePagoAsync(_factory, pedido.NumeroPedido, aprobado: true);
        await admin.CambiarEstadoAdminAsync(pedido.Id, "Enviado");

        var cancelado = await cliente.EnviarFormularioDesdeAsync($"/Pedidos/Detalle/{pedido.Id}", "/Pedidos/Cancelar",
            new Dictionary<string, string> { ["pedidoId"] = pedido.Id.ToString() });

        Assert.Equal(HttpStatusCode.Redirect, cancelado.StatusCode); // redirige de vuelta al detalle con TempData["Error"], no revienta

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var pedidoFinal = await ctx.Pedidos.FirstAsync(p => p.Id == pedido.Id);
        Assert.Equal(EstadoPedido.Enviado, pedidoFinal.Estado);
    }

    // CN-024: el dueño sí puede ver el detalle de su propio pedido.
    [Fact]
    public async Task Detalle_DePedidoPropio_MuestraElDetalle()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("detalle-propio");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("GOR-0001");
        await cliente.AgregarAlCarritoAsync(productoId, 1);
        await cliente.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioId);
        await cliente.ConfirmarCheckoutAsync(direccionId);
        var pedido = await _factory.ObtenerUltimoPedidoAsync(usuarioId);

        var respuesta = await cliente.GetAsync($"/Pedidos/Detalle/{pedido.Id}");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var html = await respuesta.Content.ReadAsStringAsync();
        Assert.Contains(pedido.NumeroPedido, html);
    }

    // CN-028: pedir la factura de un pedido que nunca se pagó — no hay Factura asociada, 404.
    [Fact]
    public async Task Factura_DePedidoNoPagado_DevuelveNotFound()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("factura-no-pagado");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("GOR-0002");
        await cliente.AgregarAlCarritoAsync(productoId, 1);
        await cliente.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioId);
        await cliente.ConfirmarCheckoutAsync(direccionId); // queda en PendientePago — nunca se paga
        var pedido = await _factory.ObtenerUltimoPedidoAsync(usuarioId);

        var respuesta = await cliente.GetAsync($"/Pedidos/Factura/{pedido.Id}");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    // CN-029: solicitar retracto después de vencido el plazo de 5 días hábiles.
    [Fact]
    public async Task SolicitarRetracto_FueraDePlazo_EsRechazado()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("retracto-fuera-plazo");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var admin = await _factory.ClienteAdminAsync();
        var pedido = await _factory.ComprarHastaEntregadoAsync(cliente, admin, usuarioId, sku: "GOR-0003");

        using (var scope = _factory.Services.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var entregaHistorial = await ctx.PedidoEstadoHistorial.FirstAsync(h => h.PedidoId == pedido.Id && h.EstadoNuevo == EstadoPedido.Entregado);
            entregaHistorial.Fecha = DateTime.UtcNow.AddDays(-10); // muy por fuera de los 5 días hábiles
            await ctx.SaveChangesAsync();
        }

        var respuesta = await cliente.EnviarFormularioConHeaderCsrfAsync("/Pedidos/SolicitarRetracto", new Dictionary<string, string>
        {
            ["PedidoId"] = pedido.Id.ToString(),
            ["Motivo"] = "Ya no lo quiero"
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);

        using var verificacion = _factory.Services.CreateScope();
        var ctxVerificacion = verificacion.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await ctxVerificacion.Set<Domain.Entities.DerechoRetracto>().AnyAsync(r => r.PedidoId == pedido.Id));
    }

    // CN-030: solicitar retracto de un pedido que todavía no fue entregado (solo Enviado).
    [Fact]
    public async Task SolicitarRetracto_DePedidoNoEntregado_EsRechazado()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("retracto-no-entregado");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var admin = await _factory.ClienteAdminAsync();

        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("GOR-0004");
        await cliente.AgregarAlCarritoAsync(productoId, 1);
        await cliente.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioId);
        await cliente.ConfirmarCheckoutAsync(direccionId);
        var pedido = await _factory.ObtenerUltimoPedidoAsync(usuarioId);
        await cliente.SimularRetornoDePagoAsync(_factory, pedido.NumeroPedido, aprobado: true);
        await admin.CambiarEstadoAdminAsync(pedido.Id, "Enviado"); // se queda en Enviado, no Entregado

        var respuesta = await cliente.EnviarFormularioConHeaderCsrfAsync("/Pedidos/SolicitarRetracto", new Dictionary<string, string>
        {
            ["PedidoId"] = pedido.Id.ToString(),
            ["Motivo"] = "Me arrepentí"
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await ctx.DerechosRetracto.AnyAsync(r => r.PedidoId == pedido.Id));
    }
}
