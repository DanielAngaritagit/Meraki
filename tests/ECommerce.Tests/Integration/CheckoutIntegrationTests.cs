using System.Net;
using ECommerce.Infrastructure.Data;
using ECommerce.Tests.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Tests;

/// <summary>Casos de caja negra de Alta prioridad para /Checkout (CN-018, CN-020).</summary>
public class CheckoutIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public CheckoutIntegrationTests(CustomWebApplicationFactory factory) => _factory = factory;

    // CN-018: con el carrito vacío, Checkout redirige al carrito en vez de mostrar el formulario.
    [Fact]
    public async Task Index_ConCarritoVacio_RedirigeAlCarritoSinMostrarElFormulario()
    {
        var (cliente, _, _) = await _factory.ClienteRegistradoAsync("checkout-carrito-vacio");

        var respuesta = await cliente.GetAsync("/Checkout");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Contains("/Carrito", respuesta.Headers.Location!.ToString());
    }

    // CN-019: agregar dirección con campos obligatorios vacíos — rechazado, no crea la dirección.
    [Fact]
    public async Task AgregarDireccion_ConCamposVacios_EsRechazadaYNoLaCrea()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("checkout-direccion-vacia");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);

        var respuesta = await cliente.EnviarFormularioConHeaderCsrfAsync("/Checkout/AgregarDireccion", new Dictionary<string, string>
        {
            ["NombreDestinatario"] = "",
            ["Telefono"] = "",
            ["Direccion"] = "",
            ["Ciudad"] = "",
            ["Departamento"] = ""
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode); // redirige a Index con TempData["ErrorDireccion"]

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await ctx.DireccionesEnvio.AnyAsync(d => d.UsuarioId == usuarioId));
    }

    // CN-020: no se puede confirmar la compra con una dirección que pertenece a otro usuario.
    [Fact]
    public async Task Confirmar_ConDireccionDeOtroUsuario_EsRechazadoYNoCreaElPedido()
    {
        var (clienteA, emailA, _) = await _factory.ClienteRegistradoAsync("checkout-direccion-dueno");
        var usuarioIdA = await _factory.ObtenerUsuarioIdPorEmailAsync(emailA);
        await clienteA.AgregarDireccionAsync();
        var direccionDeA = await _factory.ObtenerUltimaDireccionIdAsync(usuarioIdA);

        var (clienteB, emailB, _) = await _factory.ClienteRegistradoAsync("checkout-direccion-atacante");
        var usuarioIdB = await _factory.ObtenerUsuarioIdPorEmailAsync(emailB);
        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("TEN-0001");
        await clienteB.AgregarAlCarritoAsync(productoId, 1);

        var respuesta = await clienteB.ConfirmarCheckoutAsync(direccionDeA);

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Contains("/Checkout", respuesta.Headers.Location!.ToString());

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await ctx.Pedidos.AnyAsync(p => p.UsuarioId == usuarioIdB), "No debería haberse creado un pedido para B usando la dirección de A.");
    }
}
