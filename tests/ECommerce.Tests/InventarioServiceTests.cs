using ECommerce.Application.DTOs;
using ECommerce.Application.Services;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ECommerce.Tests;

public class InventarioServiceTests
{
    private const string UsuarioId = "usuario-1";
    private const string OtroUsuarioId = "usuario-2";

    private static ApplicationDbContext CrearContexto()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static (ApplicationDbContext ctx, InventarioService service, Producto producto) CrearEscenarioBase(int stock = 10)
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

        var service = new InventarioService(new UnitOfWork(ctx));
        return (ctx, service, producto);
    }

    [Fact]
    public async Task ReservarParaCheckoutAsync_ConStockSuficiente_IncrementaStockReservado()
    {
        var (ctx, service, producto) = CrearEscenarioBase(stock: 10);

        var resultado = await service.ReservarParaCheckoutAsync(
            UsuarioId, [new ItemReservaDto { ProductoId = producto.Id, Cantidad = 4 }], minutosVigencia: 15);

        Assert.True(resultado.Exitoso);
        var productoActualizado = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(4, productoActualizado!.StockReservado);
        Assert.Equal(1, await ctx.ReservasInventario.CountAsync());
    }

    [Fact]
    public async Task ReservarParaCheckoutAsync_SinStockSuficiente_FallaYNoReservaNada()
    {
        var (ctx, service, producto) = CrearEscenarioBase(stock: 3);

        var resultado = await service.ReservarParaCheckoutAsync(
            UsuarioId, [new ItemReservaDto { ProductoId = producto.Id, Cantidad = 10 }], minutosVigencia: 15);

        Assert.False(resultado.Exitoso);
        var productoActualizado = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(0, productoActualizado!.StockReservado);
        Assert.Equal(0, await ctx.ReservasInventario.CountAsync());
    }

    [Fact]
    public async Task ReservarParaCheckoutAsync_ConReservaPreviaDelMismoUsuario_LaReemplazaSinDuplicar()
    {
        var (ctx, service, producto) = CrearEscenarioBase(stock: 5);

        await service.ReservarParaCheckoutAsync(UsuarioId, [new ItemReservaDto { ProductoId = producto.Id, Cantidad = 5 }], 15);
        // Recargar la misma cantidad otra vez (ej. el usuario refresca /Checkout) no debe fallar
        // por "no hay stock", porque debe devolvérsele lo que ya tenía reservado antes de validar.
        var resultado = await service.ReservarParaCheckoutAsync(UsuarioId, [new ItemReservaDto { ProductoId = producto.Id, Cantidad = 5 }], 15);

        Assert.True(resultado.Exitoso);
        var productoActualizado = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(5, productoActualizado!.StockReservado);
        Assert.Equal(1, await ctx.ReservasInventario.CountAsync());
    }

    [Fact]
    public async Task ReservarParaCheckoutAsync_NoAfectaReservasDeOtroUsuario()
    {
        var (ctx, service, producto) = CrearEscenarioBase(stock: 10);
        await service.ReservarParaCheckoutAsync(OtroUsuarioId, [new ItemReservaDto { ProductoId = producto.Id, Cantidad = 3 }], 15);

        var resultado = await service.ReservarParaCheckoutAsync(UsuarioId, [new ItemReservaDto { ProductoId = producto.Id, Cantidad = 7 }], 15);

        Assert.True(resultado.Exitoso);
        var productoActualizado = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(10, productoActualizado!.StockReservado);
        Assert.Equal(2, await ctx.ReservasInventario.CountAsync());
    }

    [Fact]
    public async Task LiberarReservasDeUsuarioAsync_DevuelveElStockYBorraLaReserva()
    {
        var (ctx, service, producto) = CrearEscenarioBase(stock: 10);
        await service.ReservarParaCheckoutAsync(UsuarioId, [new ItemReservaDto { ProductoId = producto.Id, Cantidad = 4 }], 15);

        await service.LiberarReservasDeUsuarioAsync(UsuarioId);

        var productoActualizado = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(0, productoActualizado!.StockReservado);
        Assert.Equal(0, await ctx.ReservasInventario.CountAsync());
    }

    [Fact]
    public async Task LiberarReservasExpiradasAsync_SoloLiberaLasVencidas()
    {
        var (ctx, service, producto) = CrearEscenarioBase(stock: 10);

        // Reserva vigente (no debe tocarse).
        await service.ReservarParaCheckoutAsync(UsuarioId, [new ItemReservaDto { ProductoId = producto.Id, Cantidad = 3 }], 15);

        // Reserva vencida de otro usuario, insertada directo para simular el paso del tiempo.
        var productoRecargado = await ctx.Productos.FindAsync(producto.Id);
        productoRecargado!.StockReservado += 2;
        ctx.ReservasInventario.Add(new ReservaInventario
        {
            ProductoId = producto.Id,
            Cantidad = 2,
            SesionId = OtroUsuarioId,
            FechaExpiracion = DateTime.UtcNow.AddMinutes(-5)
        });
        await ctx.SaveChangesAsync();

        var liberadas = await service.LiberarReservasExpiradasAsync();

        Assert.Equal(1, liberadas);
        var productoFinal = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(3, productoFinal!.StockReservado); // solo queda la reserva vigente
        Assert.Equal(1, await ctx.ReservasInventario.CountAsync());
    }
}
