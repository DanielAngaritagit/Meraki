using System.Net;
using ECommerce.Infrastructure.Data;
using ECommerce.Tests.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Tests;

/// <summary>CG-014: dos administradores editan el mismo producto casi a la vez — el segundo guarda con
/// un <c>Version</c> (xmin) desactualizado y debe recibir el error de concurrencia, no sobrescribir
/// silenciosamente el cambio del primero.</summary>
public class AdminProductosConcurrenciaTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AdminProductosConcurrenciaTests(CustomWebApplicationFactory factory) => _factory = factory;

    private async Task<(int Id, int CategoriaId, int MarcaId, string SKU, decimal PrecioBase, decimal PorcentajeIVA, int StockDisponible, int StockMinimo, string Descripcion)> LeerProductoAsync(string sku)
    {
        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var p = await ctx.Productos.FirstAsync(x => x.SKU == sku);
        return (p.Id, p.CategoriaId, p.MarcaId, p.SKU, p.PrecioBase, p.PorcentajeIVA, p.StockDisponible, p.StockMinimo, p.Descripcion);
    }

    [Fact]
    public async Task DosAdminsEditanElMismoProducto_ElSegundoRecibeErrorDeConcurrencia()
    {
        var adminA = await _factory.ClienteAdminAsync();
        var adminB = await _factory.ClienteAdminAsync();
        var producto = await LeerProductoAsync("TEN-0005");

        // Ambos "abren" el formulario de edición con el mismo Version de partida.
        var htmlA = await adminA.GetStringAsync($"/Admin/Productos/Editar/{producto.Id}");
        var versionCapturada = System.Text.RegularExpressions.Regex.Match(htmlA, "name=\"Version\"[^>]*value=\"(\\d+)\"").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(versionCapturada), "No se pudo leer el campo Version del formulario.");

        Dictionary<string, string> CamposEdicion(string nombre) => new()
        {
            ["Id"] = producto.Id.ToString(),
            ["Version"] = versionCapturada,
            ["SKU"] = producto.SKU,
            ["Nombre"] = nombre,
            ["Descripcion"] = producto.Descripcion,
            ["PrecioBase"] = producto.PrecioBase.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["PorcentajeIVA"] = producto.PorcentajeIVA.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["CategoriaId"] = producto.CategoriaId.ToString(),
            ["MarcaId"] = producto.MarcaId.ToString(),
            ["StockDisponible"] = producto.StockDisponible.ToString(),
            ["StockMinimo"] = producto.StockMinimo.ToString()
        };

        // Admin A guarda primero — con éxito.
        var guardadoA = await adminA.EnviarFormularioDesdeAsync($"/Admin/Productos/Editar/{producto.Id}", $"/Admin/Productos/Editar/{producto.Id}", CamposEdicion("Editado por Admin A"));
        Assert.Equal(HttpStatusCode.Redirect, guardadoA.StatusCode);

        // El proveedor InMemory no simula el auto-incremento real de xmin de PostgreSQL (a diferencia
        // de Postgres, donde cualquier UPDATE lo cambia solo) — se fuerza el token en un scope propio y
        // fresco, igual que en AdminCatalogoServiceTests.ActualizarProductoAsync_ConVersionDesactualizada_DevuelveErrorDeConcurrencia,
        // para simular que el guardado de A sí cambió la fila. Un scope nuevo evita arrastrar una
        // instancia con datos obsoletos que pisaría el nombre que A ya guardó.
        using (var scopeBump = _factory.Services.CreateScope())
        {
            var ctxBump = scopeBump.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var productoTrasA = await ctxBump.Productos.FindAsync(producto.Id);
            ctxBump.Entry(productoTrasA!).Property("xmin").CurrentValue = 999u;
            await ctxBump.SaveChangesAsync();
        }

        // Admin B guarda después, con el Version que ya quedó obsoleto.
        var guardadoB = await adminB.EnviarFormularioDesdeAsync($"/Admin/Productos/Editar/{producto.Id}", $"/Admin/Productos/Editar/{producto.Id}", CamposEdicion("Editado por Admin B"));

        Assert.Equal(HttpStatusCode.OK, guardadoB.StatusCode); // redisplaya el form con el error, no redirige como si hubiera guardado

        using var verificacion = _factory.Services.CreateScope();
        var ctxVerificacion = verificacion.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var productoFinal = await ctxVerificacion.Productos.FindAsync(producto.Id);
        Assert.Equal("Editado por Admin A", productoFinal!.Nombre); // el cambio de B no se aplicó
    }
}
