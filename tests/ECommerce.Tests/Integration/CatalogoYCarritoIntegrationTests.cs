using System.Net;
using ECommerce.Infrastructure.Data;
using ECommerce.Tests.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Tests;

/// <summary>Casos de caja negra de Alta prioridad para catálogo y carrito (CN-012, CN-014, CN-015, CN-017).</summary>
public class CatalogoYCarritoIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public CatalogoYCarritoIntegrationTests(CustomWebApplicationFactory factory) => _factory = factory;

    // CN-012: detalle de un producto con id inexistente — 404, no una excepción sin manejar.
    [Fact]
    public async Task Detalle_ConIdDeProductoInexistente_DevuelveNotFound()
    {
        var client = _factory.ClienteSinRedireccionAutomatica();

        var respuesta = await client.GetAsync("/Catalogo/Detalle/999999");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    // CN-010: búsqueda por texto parcial encuentra el producto sembrado.
    [Fact]
    public async Task Index_ConBusquedaDeTextoParcial_EncuentraElProducto()
    {
        var client = _factory.ClienteSinRedireccionAutomatica();

        var respuesta = await client.GetAsync("/Catalogo?Busqueda=Air+Force");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var html = await respuesta.Content.ReadAsStringAsync();
        Assert.Contains("Tenis Nike Air Force 1", html);
    }

    // CN-011: combinar filtros sin intersección — grid vacío, no un error.
    [Fact]
    public async Task Grid_ConFiltrosSinInterseccion_DevuelveVacioSinError()
    {
        var client = _factory.ClienteSinRedireccionAutomatica();

        // Gorras nunca cuestan $500.000+ en el seed — no debería haber intersección.
        var respuesta = await client.GetAsync("/Catalogo/Grid?CategoriaId=1&PrecioMin=500000&PrecioMax=600000");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var html = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Gorra", html);
    }

    // CN-014: invitado cotiza el carrito por /Carrito/Contenido sin necesitar sesión, y sin persistir nada.
    [Fact]
    public async Task Contenido_ComoInvitadoConProductoValido_CotizaSinPersistirEnBd()
    {
        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("BER-0001");
        var invitado = _factory.ClienteSinRedireccionAutomatica();

        var respuesta = await invitado.PostJsonConCsrfHeaderAsync("/Carrito/Contenido", $$"""[{"ProductoId": {{productoId}}, "Cantidad": 1}]""");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var html = await respuesta.Content.ReadAsStringAsync();
        Assert.Contains("Bermuda Urbana Negra", html);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await ctx.CarritoItems.CountAsync()); // nadie iniciу sesión — nada que persistir
    }

    // CN-015: agregar más cantidad de la que hay en stock se recorta al stock disponible, no se rechaza silenciosamente ni se pasa de largo.
    [Fact]
    public async Task Agregar_ConCantidadMayorAlStock_SeAjustaAlStockDisponible()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("carrito-excede-stock");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var (productoId, stock) = await _factory.ObtenerProductoSembradoAsync("TEN-0004");

        var respuesta = await cliente.AgregarAlCarritoAsync(productoId, stock + 50);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = await ctx.CarritoItems.FirstAsync(c => c.UsuarioId == usuarioId && c.ProductoId == productoId);
        Assert.Equal(stock, item.Cantidad); // recortado, nunca por encima del stock real
    }

    // CN-016: actualizar la cantidad a 0 elimina la línea del carrito, no la deja en 0.
    [Fact]
    public async Task ActualizarCantidad_ConCantidadCero_EliminaLaLinea()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("carrito-cantidad-cero");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("CAM-0001");
        await cliente.AgregarAlCarritoAsync(productoId, 2);

        var respuesta = await cliente.PostJsonConCsrfHeaderAsync("/Carrito/ActualizarCantidad", $$"""{"ProductoId": {{productoId}}, "Cantidad": 0}""");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await ctx.CarritoItems.AnyAsync(c => c.UsuarioId == usuarioId && c.ProductoId == productoId));
    }

    // CN-017: el carrito armado como invitado se sincroniza al iniciar sesión (sumando lo que ya hubiera en BD).
    [Fact]
    public async Task Sincronizar_TrasIniciarSesion_PersisteLosItemsDelInvitado()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("carrito-sincroniza");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("TEN-0005");

        var respuesta = await cliente.PostJsonConCsrfHeaderAsync("/Carrito/Sincronizar", $$"""[{"ProductoId": {{productoId}}, "Cantidad": 2}]""");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = await ctx.CarritoItems.FirstOrDefaultAsync(c => c.UsuarioId == usuarioId && c.ProductoId == productoId);
        Assert.NotNull(item);
        Assert.Equal(2, item!.Cantidad);
    }
}
