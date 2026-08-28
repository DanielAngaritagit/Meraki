using System.Net;
using ECommerce.Infrastructure.Data;
using ECommerce.Tests.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Tests;

/// <summary>Casos de caja negra de Media prioridad para el panel Admin de catálogo (CN-035 a CN-039).</summary>
public class AdminCatalogoIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AdminCatalogoIntegrationTests(CustomWebApplicationFactory factory) => _factory = factory;

    // CN-035: crear categoría con un slug que ya usa otra categoría activa.
    [Fact]
    public async Task CrearCategoria_ConSlugDuplicado_EsRechazadaYNoDuplica()
    {
        var admin = await _factory.ClienteAdminAsync();

        var respuesta = await admin.EnviarFormularioDesdeAsync("/Admin/Categorias/Crear", "/Admin/Categorias/Crear", new Dictionary<string, string>
        {
            ["Nombre"] = "Gorras Copia",
            ["Slug"] = "gorras" // ya existe en el seed
        });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode); // redisplaya el form con el error, no redirige

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await ctx.Categorias.CountAsync(c => c.Slug == "gorras"));
    }

    // CN-036: editar una categoría y ponerla como su propio padre.
    [Fact]
    public async Task EditarCategoria_ComoSuPropioPadre_EsRechazado()
    {
        var admin = await _factory.ClienteAdminAsync();

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var categoria = await ctx.Categorias.FirstAsync(c => c.Slug == "camisetas");

        var respuesta = await admin.EnviarFormularioDesdeAsync($"/Admin/Categorias/Editar/{categoria.Id}", $"/Admin/Categorias/Editar/{categoria.Id}", new Dictionary<string, string>
        {
            ["Nombre"] = categoria.Nombre,
            ["Slug"] = categoria.Slug,
            ["CategoriaPadreId"] = categoria.Id.ToString()
        });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

        var categoriaFinal = await ctx.Categorias.FindAsync(categoria.Id);
        Assert.Null(categoriaFinal!.CategoriaPadreId);
    }

    // CN-037: crear una marca con un nombre que ya existe.
    [Fact]
    public async Task CrearMarca_ConNombreDuplicado_EsRechazadaYNoDuplica()
    {
        var admin = await _factory.ClienteAdminAsync();

        var respuesta = await admin.EnviarFormularioDesdeAsync("/Admin/Marcas/Crear", "/Admin/Marcas/Crear", new Dictionary<string, string>
        {
            ["Nombre"] = "Nike" // ya existe en el seed
        });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await ctx.Marcas.CountAsync(m => m.Nombre == "Nike"));
    }

    // CN-038: crear un producto con un SKU que ya existe.
    [Fact]
    public async Task CrearProducto_ConSkuDuplicado_EsRechazadoYNoDuplica()
    {
        var admin = await _factory.ClienteAdminAsync();
        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var categoria = await ctx.Categorias.FirstAsync();
        var marca = await ctx.Marcas.FirstAsync();

        var respuesta = await admin.EnviarFormularioDesdeAsync("/Admin/Productos/Crear", "/Admin/Productos/Crear", new Dictionary<string, string>
        {
            ["SKU"] = "GOR-0001", // ya existe en el seed
            ["Nombre"] = "Producto duplicado",
            ["Descripcion"] = "Intento de SKU duplicado",
            ["PrecioBase"] = "50000",
            ["PorcentajeIVA"] = "19",
            ["CategoriaId"] = categoria.Id.ToString(),
            ["MarcaId"] = marca.Id.ToString(),
            ["StockDisponible"] = "10",
            ["StockMinimo"] = "1"
        });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(1, await ctx.Productos.CountAsync(p => p.SKU == "GOR-0001"));
    }

    // CN-039: producto con precio negativo o IVA fuera de 0-100 — rechazado por [Range] antes de tocar el Service.
    [Theory]
    [InlineData("-1", "19")]
    [InlineData("50000", "150")]
    public async Task CrearProducto_ConPrecioOIvaFueraDeRango_EsRechazado(string precioBase, string porcentajeIva)
    {
        var admin = await _factory.ClienteAdminAsync();
        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var categoria = await ctx.Categorias.FirstAsync();
        var marca = await ctx.Marcas.FirstAsync();
        var sku = $"TEST-{Guid.NewGuid():N}"[..12];

        var respuesta = await admin.EnviarFormularioDesdeAsync("/Admin/Productos/Crear", "/Admin/Productos/Crear", new Dictionary<string, string>
        {
            ["SKU"] = sku,
            ["Nombre"] = "Producto fuera de rango",
            ["Descripcion"] = "Precio o IVA inválido",
            ["PrecioBase"] = precioBase,
            ["PorcentajeIVA"] = porcentajeIva,
            ["CategoriaId"] = categoria.Id.ToString(),
            ["MarcaId"] = marca.Id.ToString(),
            ["StockDisponible"] = "10",
            ["StockMinimo"] = "1"
        });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.False(await ctx.Productos.AnyAsync(p => p.SKU == sku));
    }
}
