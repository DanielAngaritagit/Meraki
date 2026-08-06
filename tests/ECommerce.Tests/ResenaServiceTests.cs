using ECommerce.Application.DTOs;
using ECommerce.Application.Services;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Repositories;
using ECommerce.Tests.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace ECommerce.Tests;

public class ResenaServiceTests
{
    private const string UsuarioId = "usuario-1";

    private static ApplicationDbContext CrearContexto()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static async Task<(ApplicationDbContext ctx, ResenaService resenaService, Producto producto)> CrearEscenarioBaseAsync(bool conCompra = true)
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
            StockDisponible = 10,
            StockMinimo = 2,
            Activo = true
        };
        var usuario = new ApplicationUser { Id = UsuarioId, UserName = "cliente@test.com", Email = "cliente@test.com" };
        var direccion = new DireccionEnvio
        {
            UsuarioId = UsuarioId,
            NombreDestinatario = "Cliente Prueba",
            Telefono = "3000000000",
            Direccion = "Calle falsa 123",
            Ciudad = "Bucaramanga",
            Departamento = "Santander"
        };

        ctx.Categorias.Add(categoria);
        ctx.Marcas.Add(marca);
        ctx.Productos.Add(producto);
        ctx.Users.Add(usuario);
        ctx.DireccionesEnvio.Add(direccion);
        await ctx.SaveChangesAsync();

        var unitOfWork = new UnitOfWork(ctx);
        var resenaService = new ResenaService(unitOfWork);

        if (conCompra)
        {
            ctx.CarritoItems.Add(new CarritoItem { UsuarioId = UsuarioId, ProductoId = producto.Id, Cantidad = 1 });
            await ctx.SaveChangesAsync();

            var carritoService = new CarritoService(unitOfWork);
            var inventarioService = new InventarioService(unitOfWork);
            var configuration = new ConfigurationBuilder().Build();
            var pedidoService = new PedidoService(unitOfWork, carritoService, inventarioService, configuration, new EmailSenderFalso(), new PaymentGatewayFalso());

            await pedidoService.ObtenerCheckoutAsync(UsuarioId);
            var resultado = await pedidoService.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id }, "https://localhost/Pagos/Retorno");
            var pedidoCreado = await ctx.Pedidos.FindAsync(resultado.Id!.Value);
            await pedidoService.ProcesarResultadoPagoAsync(pedidoCreado!.NumeroPedido, aprobado: true, $"wompi-tx-{resultado.Id}", "CARD");
        }

        return (ctx, resenaService, producto);
    }

    [Fact]
    public async Task CrearAsync_ConCompraVerificada_Funciona()
    {
        var (ctx, resenaService, producto) = await CrearEscenarioBaseAsync(conCompra: true);

        var resultado = await resenaService.CrearAsync(UsuarioId, new CrearResenaRequest
        {
            ProductoId = producto.Id,
            Calificacion = 5,
            Comentario = "Muy bueno"
        });

        Assert.True(resultado.Exitoso);
        Assert.Equal(1, await ctx.Resenas.CountAsync());
    }

    [Fact]
    public async Task CrearAsync_SinCompraPrevia_Falla()
    {
        var (ctx, resenaService, producto) = await CrearEscenarioBaseAsync(conCompra: false);

        var resultado = await resenaService.CrearAsync(UsuarioId, new CrearResenaRequest
        {
            ProductoId = producto.Id,
            Calificacion = 5,
            Comentario = "Nunca lo compré"
        });

        Assert.False(resultado.Exitoso);
        Assert.Equal(0, await ctx.Resenas.CountAsync());
    }

    [Fact]
    public async Task CrearAsync_ResenaDuplicada_Falla()
    {
        var (ctx, resenaService, producto) = await CrearEscenarioBaseAsync(conCompra: true);
        await resenaService.CrearAsync(UsuarioId, new CrearResenaRequest { ProductoId = producto.Id, Calificacion = 4 });

        var resultado = await resenaService.CrearAsync(UsuarioId, new CrearResenaRequest { ProductoId = producto.Id, Calificacion = 2 });

        Assert.False(resultado.Exitoso);
        Assert.Equal(1, await ctx.Resenas.CountAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task CrearAsync_CalificacionFueraDeRango_Falla(int calificacion)
    {
        var (ctx, resenaService, producto) = await CrearEscenarioBaseAsync(conCompra: true);

        var resultado = await resenaService.CrearAsync(UsuarioId, new CrearResenaRequest { ProductoId = producto.Id, Calificacion = calificacion });

        Assert.False(resultado.Exitoso);
        Assert.Equal(0, await ctx.Resenas.CountAsync());
    }

    [Fact]
    public async Task EliminarAsync_ResenaExistente_LaBorra()
    {
        var (ctx, resenaService, producto) = await CrearEscenarioBaseAsync(conCompra: true);
        var creada = await resenaService.CrearAsync(UsuarioId, new CrearResenaRequest { ProductoId = producto.Id, Calificacion = 3 });

        var resultado = await resenaService.EliminarAsync(creada.Id!.Value);

        Assert.True(resultado.Exitoso);
        Assert.Equal(0, await ctx.Resenas.CountAsync());
    }

    [Fact]
    public async Task EliminarAsync_ResenaInexistente_Falla()
    {
        var (_, resenaService, _) = await CrearEscenarioBaseAsync(conCompra: false);

        var resultado = await resenaService.EliminarAsync(9999);

        Assert.False(resultado.Exitoso);
    }
}
