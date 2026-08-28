using System.Net;
using ECommerce.Infrastructure.Data;
using ECommerce.Tests.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Tests;

/// <summary>Casos de caja negra de Alta prioridad para /Catalogo/Resenar (CN-032, CN-034).</summary>
public class ResenasIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public ResenasIntegrationTests(CustomWebApplicationFactory factory) => _factory = factory;

    private async Task<int> ContarResenasAsync(int productoId)
    {
        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await ctx.Resenas.CountAsync(r => r.ProductoId == productoId);
    }

    // CN-032: no se puede reseñar un producto que nunca se compró.
    [Fact]
    public async Task Resenar_SinHaberComprado_EsRechazadoYNoCreaLaResena()
    {
        var (cliente, _, _) = await _factory.ClienteRegistradoAsync("resena-sin-compra");
        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("CAM-0001");

        var respuesta = await cliente.EnviarFormularioDesdeAsync($"/Catalogo/Detalle/{productoId}", "/Catalogo/Resenar", new Dictionary<string, string>
        {
            ["ProductoId"] = productoId.ToString(),
            ["Calificacion"] = "5",
            ["Comentario"] = "Excelente, aunque nunca lo compré."
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Equal(0, await ContarResenasAsync(productoId));
    }

    // CN-031: reseñar un producto comprado y entregado — caso positivo, la reseña queda visible.
    [Fact]
    public async Task Resenar_ProductoCompradoYEntregado_PublicaLaResena()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("resena-positiva");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var admin = await _factory.ClienteAdminAsync();
        await _factory.ComprarHastaEntregadoAsync(cliente, admin, usuarioId, sku: "CAM-0003");
        var productoId = (await _factory.ObtenerProductoSembradoAsync("CAM-0003")).Id;

        var respuesta = await cliente.EnviarFormularioDesdeAsync($"/Catalogo/Detalle/{productoId}", "/Catalogo/Resenar", new Dictionary<string, string>
        {
            ["ProductoId"] = productoId.ToString(),
            ["Calificacion"] = "4",
            ["Comentario"] = "Buena calidad, llegó a tiempo."
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Equal(1, await ContarResenasAsync(productoId));

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var resena = await ctx.Resenas.FirstAsync(r => r.ProductoId == productoId);
        Assert.Equal("Buena calidad, llegó a tiempo.", resena.Comentario);
        Assert.Equal(4, resena.Calificacion);
    }

    // CN-033: reseñar el mismo producto dos veces — la segunda es rechazada.
    [Fact]
    public async Task Resenar_MismoProductoDosVeces_LaSegundaEsRechazada()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("resena-duplicada");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var admin = await _factory.ClienteAdminAsync();
        await _factory.ComprarHastaEntregadoAsync(cliente, admin, usuarioId, sku: "CAM-0004");
        var productoId = (await _factory.ObtenerProductoSembradoAsync("CAM-0004")).Id;

        var campos = new Dictionary<string, string> { ["ProductoId"] = productoId.ToString(), ["Calificacion"] = "5", ["Comentario"] = "Excelente" };
        await cliente.EnviarFormularioDesdeAsync($"/Catalogo/Detalle/{productoId}", "/Catalogo/Resenar", campos);

        var segundoIntento = await cliente.EnviarFormularioDesdeAsync($"/Catalogo/Detalle/{productoId}", "/Catalogo/Resenar",
            new Dictionary<string, string> { ["ProductoId"] = productoId.ToString(), ["Calificacion"] = "1", ["Comentario"] = "Cambié de opinión" });

        Assert.Equal(HttpStatusCode.Redirect, segundoIntento.StatusCode);
        Assert.Equal(1, await ContarResenasAsync(productoId)); // sigue siendo solo la primera
    }

    // CG-018: forjar un ProductoId inexistente en CrearResenaRequest — error controlado, no una excepción de referencia nula.
    [Fact]
    public async Task Resenar_ConProductoIdInexistente_NoRompeConExcepcionSinManejar()
    {
        var (cliente, _, _) = await _factory.ClienteRegistradoAsync("resena-producto-inexistente");

        var respuesta = await cliente.EnviarFormularioConHeaderCsrfAsync("/Catalogo/Resenar", new Dictionary<string, string>
        {
            ["ProductoId"] = "999999",
            ["Calificacion"] = "5",
            ["Comentario"] = "Este producto no existe"
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Equal(0, await ContarResenasAsync(999999));
    }

    // CN-034: el select de calificación es 1-5 en el HTML, pero el servidor no debe confiar en eso.
    [Theory]
    [InlineData("0")]
    [InlineData("6")]
    [InlineData("-1")]
    public async Task Resenar_ConCalificacionFueraDeRango_EsRechazadaAunqueElProductoSiSeHayaComprado(string calificacionManipulada)
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync($"resena-fuera-rango-{calificacionManipulada}");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var admin = await _factory.ClienteAdminAsync();

        var pedido = await _factory.ComprarHastaEntregadoAsync(cliente, admin, usuarioId, sku: "CAM-0002");
        var productoId = (await _factory.ObtenerProductoSembradoAsync("CAM-0002")).Id;

        var respuesta = await cliente.EnviarFormularioDesdeAsync($"/Catalogo/Detalle/{productoId}", "/Catalogo/Resenar", new Dictionary<string, string>
        {
            ["ProductoId"] = productoId.ToString(),
            ["Calificacion"] = calificacionManipulada,
            ["Comentario"] = "Calificación manipulada a mano, sin pasar por el <select> del formulario."
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Equal(0, await ContarResenasAsync(productoId));
        _ = pedido;
    }
}
