using ECommerce.Application.DTOs;
using ECommerce.Application.Services;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ECommerce.Tests;

public class CarritoServiceTests
{
    private const string UsuarioId = "usuario-1";

    private static ApplicationDbContext CrearContexto()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static (ApplicationDbContext ctx, CarritoService service, Producto producto) CrearEscenarioBase(int stock = 10)
    {
        var ctx = CrearContexto();

        var categoria = new Categoria { Nombre = "Tecnología", Slug = "tecnologia" };
        var marca = new Marca { Nombre = "MarcaA" };
        var producto = new Producto
        {
            SKU = "SKU-1",
            Nombre = "Producto de prueba",
            Descripcion = "Descripción",
            PrecioBase = 100_000m,
            PorcentajeIVA = 19m,
            Categoria = categoria,
            Marca = marca,
            StockDisponible = stock,
            StockMinimo = 2,
            Activo = true
        };
        ctx.Categorias.Add(categoria);
        ctx.Marcas.Add(marca);
        ctx.Productos.Add(producto);
        ctx.SaveChanges();

        var service = new CarritoService(new UnitOfWork(ctx));
        return (ctx, service, producto);
    }

    [Fact]
    public async Task AgregarAsync_RespetaElStockDisponible()
    {
        var (_, service, producto) = CrearEscenarioBase(stock: 5);

        var resumen = await service.AgregarAsync(UsuarioId, producto.Id, 100);

        Assert.Single(resumen.Items);
        Assert.Equal(5, resumen.Items[0].Cantidad);
    }

    [Fact]
    public async Task ObtenerParaUsuarioAsync_SiElStockBajaDespuesDeAgregar_AjustaLaCantidadYLoSeñala()
    {
        var (ctx, service, producto) = CrearEscenarioBase(stock: 10);
        await service.AgregarAsync(UsuarioId, producto.Id, 8);

        // El stock cae por otra vía (otra venta, ajuste de inventario) después de que ya estaba en el carrito.
        producto.StockDisponible = 3;
        await ctx.SaveChangesAsync();

        var resumen = await service.ObtenerParaUsuarioAsync(UsuarioId);

        Assert.Single(resumen.Items);
        Assert.Equal(3, resumen.Items[0].Cantidad);
        Assert.True(resumen.Items[0].CantidadAjustadaPorStock);
    }

    [Fact]
    public async Task AgregarAsync_DosVeces_SumaLaCantidadEnLaMismaLinea()
    {
        var (_, service, producto) = CrearEscenarioBase(stock: 10);

        await service.AgregarAsync(UsuarioId, producto.Id, 2);
        var resumen = await service.AgregarAsync(UsuarioId, producto.Id, 3);

        Assert.Single(resumen.Items);
        Assert.Equal(5, resumen.Items[0].Cantidad);
    }

    [Fact]
    public async Task ActualizarCantidadAsync_ConCeroOMenos_EliminaElItem()
    {
        var (_, service, producto) = CrearEscenarioBase();
        await service.AgregarAsync(UsuarioId, producto.Id, 3);

        var resumen = await service.ActualizarCantidadAsync(UsuarioId, producto.Id, 0);

        Assert.Empty(resumen.Items);
    }

    [Fact]
    public async Task EliminarAsync_QuitaElItemDelCarrito()
    {
        var (_, service, producto) = CrearEscenarioBase();
        await service.AgregarAsync(UsuarioId, producto.Id, 2);

        var resumen = await service.EliminarAsync(UsuarioId, producto.Id);

        Assert.Empty(resumen.Items);
    }

    [Fact]
    public async Task SincronizarAsync_SumaCantidadesSiElProductoYaEstabaEnElCarritoDeBD()
    {
        var (_, service, producto) = CrearEscenarioBase(stock: 10);
        await service.AgregarAsync(UsuarioId, producto.Id, 2);

        var itemsInvitado = new List<ItemCarritoInvitadoDto>
        {
            new() { ProductoId = producto.Id, Cantidad = 3 }
        };
        var resumen = await service.SincronizarAsync(UsuarioId, itemsInvitado);

        Assert.Single(resumen.Items);
        Assert.Equal(5, resumen.Items[0].Cantidad);
    }

    [Fact]
    public async Task SincronizarAsync_CreaElItemSiNoExistiaEnBD()
    {
        var (_, service, producto) = CrearEscenarioBase(stock: 10);

        var itemsInvitado = new List<ItemCarritoInvitadoDto>
        {
            new() { ProductoId = producto.Id, Cantidad = 4 }
        };
        var resumen = await service.SincronizarAsync(UsuarioId, itemsInvitado);

        Assert.Single(resumen.Items);
        Assert.Equal(4, resumen.Items[0].Cantidad);
    }

    [Fact]
    public async Task CotizarInvitadoAsync_NoModificaLaBaseDeDatos()
    {
        var (ctx, service, producto) = CrearEscenarioBase(stock: 10);

        var itemsInvitado = new List<ItemCarritoInvitadoDto>
        {
            new() { ProductoId = producto.Id, Cantidad = 3 }
        };
        var resumen = await service.CotizarInvitadoAsync(itemsInvitado);

        Assert.Single(resumen.Items);
        Assert.Equal(0, await ctx.CarritoItems.CountAsync());
    }

    [Fact]
    public async Task ArmarResumen_CalculaSubtotalIvaYTotalCorrectamente()
    {
        // Producto de 100_000 con 19% IVA: IVA unitario = 19_000, precio con IVA = 119_000
        var (_, service, producto) = CrearEscenarioBase(stock: 10);

        var resumen = await service.AgregarAsync(UsuarioId, producto.Id, 2);

        Assert.Equal(200_000m, resumen.Subtotal);
        Assert.Equal(38_000m, resumen.IVA);
        Assert.Equal(238_000m, resumen.Total);
        Assert.Equal(2, resumen.CantidadTotalItems);
    }

    [Fact]
    public async Task ObtenerParaUsuarioAsync_QuitaProductosDesactivadosYPersisteElCambio()
    {
        var (ctx, service, producto) = CrearEscenarioBase();
        await service.AgregarAsync(UsuarioId, producto.Id, 2);

        producto.Activo = false;
        await ctx.SaveChangesAsync();

        var resumen = await service.ObtenerParaUsuarioAsync(UsuarioId);

        Assert.Empty(resumen.Items);
        Assert.Equal(0, await ctx.CarritoItems.CountAsync());
    }
}
