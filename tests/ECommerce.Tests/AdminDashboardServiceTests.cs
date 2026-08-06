using ECommerce.Application.DTOs;
using ECommerce.Application.Services;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Repositories;
using ECommerce.Tests.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace ECommerce.Tests;

public class AdminDashboardServiceTests
{
    private const string UsuarioId = "usuario-1";

    private static ApplicationDbContext CrearContexto()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static (ApplicationDbContext ctx, PedidoService pedidoService, AdminDashboardService dashboardService, Categoria categoria, Marca marca, DireccionEnvio direccion)
        CrearEscenarioBase()
    {
        var ctx = CrearContexto();

        var categoria = new Categoria { Nombre = "Tecnología", Slug = "tecnologia" };
        var marca = new Marca { Nombre = "MarcaA" };
        var usuario = new ApplicationUser { Id = UsuarioId, UserName = "cliente@test.com", Email = "cliente@test.com" };
        var direccion = new DireccionEnvio
        {
            UsuarioId = UsuarioId,
            NombreDestinatario = "Cliente",
            Telefono = "3000000000",
            Direccion = "Calle 1",
            Ciudad = "Bucaramanga",
            Departamento = "Santander"
        };

        ctx.Categorias.Add(categoria);
        ctx.Marcas.Add(marca);
        ctx.Users.Add(usuario);
        ctx.DireccionesEnvio.Add(direccion);
        ctx.SaveChanges();

        var unitOfWork = new UnitOfWork(ctx);
        var carritoService = new CarritoService(unitOfWork);
        var inventarioService = new InventarioService(unitOfWork);
        var configuration = new ConfigurationBuilder().Build();
        var pedidoService = new PedidoService(unitOfWork, carritoService, inventarioService, configuration, new EmailSenderFalso(), new PaymentGatewayFalso());
        var dashboardService = new AdminDashboardService(unitOfWork);

        return (ctx, pedidoService, dashboardService, categoria, marca, direccion);
    }

    private static Producto CrearProducto(ApplicationDbContext ctx, Categoria categoria, Marca marca, string sku, int stock = 100)
    {
        var producto = new Producto
        {
            SKU = sku,
            Nombre = $"Producto {sku}",
            Descripcion = "Descripción",
            PrecioBase = 10_000m,
            PorcentajeIVA = 19m,
            Categoria = categoria,
            Marca = marca,
            StockDisponible = stock,
            StockMinimo = 2,
            Activo = true
        };
        ctx.Productos.Add(producto);
        ctx.SaveChanges();
        return producto;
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
    public async Task ObtenerResumenAsync_VentasTotales_ExcluyeCanceladosYReembolsados()
    {
        var (ctx, pedidoService, dashboardService, categoria, marca, direccion) = CrearEscenarioBase();
        var producto = CrearProducto(ctx, categoria, marca, "SKU-1");

        var pedidoPagadoId = await ComprarAsync(ctx, pedidoService, producto, direccion, 1);
        var pedidoCanceladoId = await ComprarAsync(ctx, pedidoService, producto, direccion, 1);
        await pedidoService.CambiarEstadoAsync(new CambiarEstadoRequest { PedidoId = pedidoCanceladoId, NuevoEstado = EstadoPedido.Cancelado });

        var pedidoPagado = await ctx.Pedidos.FindAsync(pedidoPagadoId);

        var resumen = await dashboardService.ObtenerResumenAsync();

        Assert.Equal(pedidoPagado!.Total, resumen.VentasTotales);
        Assert.Equal(1, resumen.CantidadPedidos);
    }

    [Fact]
    public async Task ObtenerResumenAsync_SinPedidosDeVenta_TicketPromedioEsCeroSinDividirPorCero()
    {
        var (_, _, dashboardService, _, _, _) = CrearEscenarioBase();

        var resumen = await dashboardService.ObtenerResumenAsync();

        Assert.Equal(0, resumen.CantidadPedidos);
        Assert.Equal(0m, resumen.TicketPromedio);
        Assert.Equal(0m, resumen.VentasTotales);
    }

    [Fact]
    public async Task ObtenerResumenAsync_ProductosMasVendidos_OrdenaDescendenteYLimitaA5()
    {
        var (ctx, pedidoService, dashboardService, categoria, marca, direccion) = CrearEscenarioBase();

        // 6 productos distintos, cada uno en un pedido separado, con cantidades decrecientes.
        var cantidades = new[] { 10, 9, 8, 7, 6, 5 };
        for (var i = 0; i < cantidades.Length; i++)
        {
            var producto = CrearProducto(ctx, categoria, marca, $"SKU-{i}");
            await ComprarAsync(ctx, pedidoService, producto, direccion, cantidades[i]);
        }

        var resumen = await dashboardService.ObtenerResumenAsync();

        Assert.Equal(5, resumen.ProductosMasVendidos.Count);
        Assert.Equal([10, 9, 8, 7, 6], resumen.ProductosMasVendidos.Select(p => p.CantidadVendida));
        Assert.DoesNotContain(resumen.ProductosMasVendidos, p => p.Nombre == "Producto SKU-5"); // el de cantidad 5 queda fuera del top 5
    }

    [Fact]
    public async Task ObtenerResumenAsync_PedidosPorEstado_CuentaCorrectamente()
    {
        var (ctx, pedidoService, dashboardService, categoria, marca, direccion) = CrearEscenarioBase();
        var producto = CrearProducto(ctx, categoria, marca, "SKU-1");

        var id1 = await ComprarAsync(ctx, pedidoService, producto, direccion, 1);
        var id2 = await ComprarAsync(ctx, pedidoService, producto, direccion, 1);
        await pedidoService.CambiarEstadoAsync(new CambiarEstadoRequest { PedidoId = id2, NuevoEstado = EstadoPedido.Cancelado });

        var resumen = await dashboardService.ObtenerResumenAsync();

        Assert.Equal(1, resumen.PedidosPorEstado.Single(p => p.Estado == EstadoPedido.Pagado).Cantidad);
        Assert.Equal(1, resumen.PedidosPorEstado.Single(p => p.Estado == EstadoPedido.Cancelado).Cantidad);
    }

    [Fact]
    public async Task ObtenerResumenAsync_ProductosStockBajo_CuentaSoloActivosBajoElMinimo()
    {
        var (ctx, _, dashboardService, categoria, marca, _) = CrearEscenarioBase();
        CrearProducto(ctx, categoria, marca, "SKU-BAJO", stock: 1); // StockMinimo=2 -> bajo
        var inactivoBajo = CrearProducto(ctx, categoria, marca, "SKU-INACTIVO", stock: 1);
        inactivoBajo.Activo = false;
        CrearProducto(ctx, categoria, marca, "SKU-OK", stock: 50);
        await ctx.SaveChangesAsync();

        var resumen = await dashboardService.ObtenerResumenAsync();

        Assert.Equal(1, resumen.ProductosStockBajo);
    }
}
