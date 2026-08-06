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

public class FacturaServiceTests
{
    private const string UsuarioId = "usuario-1";

    private static ApplicationDbContext CrearContexto()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static (ApplicationDbContext ctx, PedidoService pedidoService, FacturaService facturaService, Producto producto, DireccionEnvio direccion) CrearEscenarioBase(int stock = 10)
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
        var usuario = new ApplicationUser
        {
            Id = UsuarioId,
            UserName = "cliente@test.com",
            Email = "cliente@test.com",
            Nombres = "Cliente",
            Apellidos = "De Prueba"
        };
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
        ctx.SaveChanges();

        var unitOfWork = new UnitOfWork(ctx);
        var carritoService = new CarritoService(unitOfWork);
        var inventarioService = new InventarioService(unitOfWork);
        var configuration = new ConfigurationBuilder().Build();
        var pedidoService = new PedidoService(unitOfWork, carritoService, inventarioService, configuration, new EmailSenderFalso(), new PaymentGatewayFalso());
        var facturaService = new FacturaService(unitOfWork);

        return (ctx, pedidoService, facturaService, producto, direccion);
    }

    private static async Task<int> ComprarAsync(ApplicationDbContext ctx, PedidoService pedidoService, Producto producto, DireccionEnvio direccion, int cantidad)
    {
        ctx.CarritoItems.Add(new CarritoItem { UsuarioId = UsuarioId, ProductoId = producto.Id, Cantidad = cantidad });
        await ctx.SaveChangesAsync();

        await pedidoService.ObtenerCheckoutAsync(UsuarioId);
        var resultado = await pedidoService.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest
        {
            DireccionEnvioId = direccion.Id
        }, "https://localhost/Pagos/Retorno");

        var pedido = await ctx.Pedidos.FindAsync(resultado.Id!.Value);
        await pedidoService.ProcesarResultadoPagoAsync(pedido!.NumeroPedido, aprobado: true, $"wompi-tx-{resultado.Id}", "CARD");

        return resultado.Id!.Value;
    }

    [Fact]
    public async Task ConfirmarCompraAsync_GeneraFacturasConNumeracionConsecutiva()
    {
        var (ctx, pedidoService, _, producto, direccion) = CrearEscenarioBase(stock: 10);

        var pedidoId1 = await ComprarAsync(ctx, pedidoService, producto, direccion, 1);
        var pedidoId2 = await ComprarAsync(ctx, pedidoService, producto, direccion, 1);

        var factura1 = await ctx.FacturasDocumento.FirstAsync(f => f.PedidoId == pedidoId1);
        var factura2 = await ctx.FacturasDocumento.FirstAsync(f => f.PedidoId == pedidoId2);

        Assert.Equal(1, factura1.NumeroConsecutivo);
        Assert.Equal(2, factura2.NumeroConsecutivo);
        Assert.Equal(factura1.Prefijo, factura2.Prefijo);
    }

    [Fact]
    public async Task GenerarPdfAsync_ParaElDueño_DevuelveBytesNoVacios()
    {
        var (ctx, pedidoService, facturaService, producto, direccion) = CrearEscenarioBase(stock: 10);
        var pedidoId = await ComprarAsync(ctx, pedidoService, producto, direccion, 1);

        var resultado = await facturaService.GenerarPdfAsync(pedidoId, UsuarioId, esAdmin: false);

        Assert.NotNull(resultado);
        Assert.NotEmpty(resultado.Value.Pdf);
        Assert.EndsWith(".pdf", resultado.Value.NombreArchivo);
    }

    [Fact]
    public async Task GenerarPdfAsync_ParaOtroUsuarioNoAdmin_DevuelveNull()
    {
        var (ctx, pedidoService, facturaService, producto, direccion) = CrearEscenarioBase(stock: 10);
        var pedidoId = await ComprarAsync(ctx, pedidoService, producto, direccion, 1);

        var resultado = await facturaService.GenerarPdfAsync(pedidoId, "otro-usuario", esAdmin: false);

        Assert.Null(resultado);
    }

    [Fact]
    public async Task GenerarPdfAsync_ParaOtroUsuarioComoAdmin_DevuelveBytes()
    {
        var (ctx, pedidoService, facturaService, producto, direccion) = CrearEscenarioBase(stock: 10);
        var pedidoId = await ComprarAsync(ctx, pedidoService, producto, direccion, 1);

        var resultado = await facturaService.GenerarPdfAsync(pedidoId, "otro-usuario", esAdmin: true);

        Assert.NotNull(resultado);
        Assert.NotEmpty(resultado.Value.Pdf);
    }
}
