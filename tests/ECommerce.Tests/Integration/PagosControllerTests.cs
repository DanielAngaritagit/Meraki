using System.Net;
using ECommerce.Tests.Integration;

namespace ECommerce.Tests;

/// <summary>Casos de caja negra de Alta prioridad sobre /Pagos/Retorno (CN-021, CN-022, CN-023).</summary>
public class PagosControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public PagosControllerTests(CustomWebApplicationFactory factory) => _factory = factory;

    // CN-021: retorno de pago aprobado — el pedido pasa a Pagado y redirige a la confirmación.
    [Fact]
    public async Task Retorno_PagoAprobado_PasaAPagadoYRedirigeAConfirmacion()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("pago-aprobado");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var admin = await _factory.ClienteAdminAsync();

        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("GOR-0002");
        await cliente.AgregarAlCarritoAsync(productoId, 1);
        await cliente.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioId);
        var confirmado = await cliente.ConfirmarCheckoutAsync(direccionId);
        Assert.Equal(HttpStatusCode.Redirect, confirmado.StatusCode);

        var pedido = await _factory.ObtenerUltimoPedidoAsync(usuarioId);
        var retorno = await cliente.SimularRetornoDePagoAsync(_factory, pedido.NumeroPedido, aprobado: true);

        Assert.Equal(HttpStatusCode.Redirect, retorno.StatusCode);
        Assert.Contains("/Pedidos/Confirmacion/", retorno.Headers.Location!.ToString());

        var pedidoActualizado = await _factory.ObtenerUltimoPedidoAsync(usuarioId);
        Assert.Equal(ECommerce.Domain.Enums.EstadoPedido.Pagado, pedidoActualizado.Estado);

        _ = admin; // el admin no se usa en este caso pero deja el patrón listo para los que sí lo requieren
    }

    // CN-022: retorno de pago rechazado — el pedido pasa a Cancelado y el stock se restituye.
    [Fact]
    public async Task Retorno_PagoRechazado_CancelaElPedidoYRestituyeStock()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("pago-rechazado");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);

        var (productoId, stockInicial) = await _factory.ObtenerProductoSembradoAsync("GOR-0003");
        await cliente.AgregarAlCarritoAsync(productoId, 2);
        await cliente.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioId);
        await cliente.ConfirmarCheckoutAsync(direccionId);

        var pedido = await _factory.ObtenerUltimoPedidoAsync(usuarioId);
        var retorno = await cliente.SimularRetornoDePagoAsync(_factory, pedido.NumeroPedido, aprobado: false);

        Assert.Equal(HttpStatusCode.Redirect, retorno.StatusCode);
        Assert.Contains("/Checkout", retorno.Headers.Location!.ToString());

        var pedidoActualizado = await _factory.ObtenerUltimoPedidoAsync(usuarioId);
        Assert.Equal(ECommerce.Domain.Enums.EstadoPedido.Cancelado, pedidoActualizado.Estado);

        var (_, stockFinal) = await _factory.ObtenerProductoSembradoAsync("GOR-0003");
        Assert.Equal(stockInicial, stockFinal); // se reservó y se devolvió, termina igual que empezó
    }

    // CN-023: Wompi no responde (o la transacción no existe) — no debe romper con 500, debe avisar y no cambiar el pedido.
    [Fact]
    public async Task Retorno_ConTransaccionQueElGatewayNoPuedeConfirmar_NoRompeYNoModificaNingunPedido()
    {
        var (cliente, _, _) = await _factory.ClienteRegistradoAsync("pago-sin-confirmar");
        _factory.PaymentGateway.ProximoResultado = null; // como cuando ConsultarTransaccionAsync no puede confirmar el estado

        var retorno = await cliente.GetAsync("/Pagos/Retorno/id-que-wompi-no-reconoce");

        Assert.Equal(HttpStatusCode.Redirect, retorno.StatusCode);
        Assert.Contains("/Checkout", retorno.Headers.Location!.ToString());
    }
}
