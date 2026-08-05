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

public class PedidoServiceTests
{
    private const string UsuarioId = "usuario-1";

    private static ApplicationDbContext CrearContexto()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static (ApplicationDbContext ctx, PedidoService service, Producto producto, DireccionEnvio direccion, EmailSenderFalso emailSender) CrearEscenarioBase(int stock = 10, int cantidadEnCarrito = 2)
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
        ctx.SaveChanges();

        if (cantidadEnCarrito > 0)
        {
            ctx.CarritoItems.Add(new CarritoItem { UsuarioId = UsuarioId, ProductoId = producto.Id, Cantidad = cantidadEnCarrito });
            ctx.SaveChanges();
        }

        var unitOfWork = new UnitOfWork(ctx);
        var carritoService = new CarritoService(unitOfWork);
        var inventarioService = new InventarioService(unitOfWork);
        var configuration = new ConfigurationBuilder().Build();
        var emailSender = new EmailSenderFalso();
        var service = new PedidoService(unitOfWork, carritoService, inventarioService, configuration, emailSender);

        return (ctx, service, producto, direccion, emailSender);
    }

    [Fact]
    public async Task ObtenerCheckoutAsync_ConCarritoVacio_DevuelveNull()
    {
        var (_, service, _, _, _) = CrearEscenarioBase(cantidadEnCarrito: 0);

        var checkout = await service.ObtenerCheckoutAsync(UsuarioId);

        Assert.Null(checkout);
    }

    [Fact]
    public async Task ObtenerCheckoutAsync_ReservaElStockYArmaElResumen()
    {
        var (ctx, service, producto, _, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 3);

        var checkout = await service.ObtenerCheckoutAsync(UsuarioId);

        Assert.NotNull(checkout);
        Assert.Null(checkout!.ErrorReserva);
        Assert.Single(checkout.Direcciones);
        var productoActualizado = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(3, productoActualizado!.StockReservado);
    }

    [Fact]
    public async Task ConfirmarCompraAsync_ConCarritoVacio_Falla()
    {
        var (_, service, _, direccion, _) = CrearEscenarioBase(cantidadEnCarrito: 0);

        var resultado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest
        {
            DireccionEnvioId = direccion.Id,
            MedioPago = "Tarjeta de crédito (simulado)"
        });

        Assert.False(resultado.Exitoso);
    }

    [Fact]
    public async Task ConfirmarCompraAsync_Exitoso_CreaPedidoDescuentaStockYVaciaElCarrito()
    {
        var (ctx, service, producto, direccion, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 3);
        await service.ObtenerCheckoutAsync(UsuarioId); // simula la reserva que se crea al entrar a /Checkout

        var resultado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest
        {
            DireccionEnvioId = direccion.Id,
            MedioPago = "PSE (simulado)"
        });

        Assert.True(resultado.Exitoso);

        var productoFinal = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(7, productoFinal!.StockDisponible); // 10 - 3
        Assert.Equal(0, productoFinal.StockReservado); // la reserva se liberó al convertirse en venta

        Assert.Equal(0, await ctx.CarritoItems.CountAsync());
        Assert.Equal(0, await ctx.ReservasInventario.CountAsync());

        var pedido = await ctx.Pedidos.Include(p => p.Detalles).Include(p => p.Historial).FirstAsync();
        Assert.Equal(EstadoPedido.Pagado, pedido.Estado);
        Assert.Single(pedido.Detalles);
        Assert.Equal(3, pedido.Detalles.First().Cantidad);
        Assert.Equal(2, pedido.Historial.Count); // Creado->PendientePago, PendientePago->Pagado
    }

    [Fact]
    public async Task ConfirmarCompraAsync_SiElStockSeAgotaDespuesDeReservar_NoPermiteLaCompra()
    {
        var (ctx, service, producto, direccion, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 3);
        await service.ObtenerCheckoutAsync(UsuarioId);

        // El stock se agota por otra vía justo antes de confirmar (ej. otro pedido lo agotó). El
        // clamp automático de CarritoService.ObtenerParaUsuarioAsync (Fase 2) retira el ítem del
        // carrito cuando StockDisponible llega a 0, y ConfirmarCompraAsync lo rechaza como carrito
        // vacío — el efecto neto es el que importa: no se debe permitir sobrevender.
        var productoDb = await ctx.Productos.FindAsync(producto.Id);
        productoDb!.StockDisponible = 0;
        await ctx.SaveChangesAsync();

        var resultado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest
        {
            DireccionEnvioId = direccion.Id,
            MedioPago = "Tarjeta de crédito (simulado)"
        });

        Assert.False(resultado.Exitoso);
        Assert.Equal(0, await ctx.Pedidos.CountAsync());
    }

    [Fact]
    public async Task CambiarEstadoAsync_TransicionValida_ActualizaEstadoYRegistraHistorial()
    {
        var (ctx, service, _, direccion, _) = CrearEscenarioBase(cantidadEnCarrito: 1);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id, MedioPago = "PSE (simulado)" });

        var resultado = await service.CambiarEstadoAsync(new CambiarEstadoRequest
        {
            PedidoId = confirmado.Id!.Value,
            NuevoEstado = EstadoPedido.Enviado,
            Observacion = "Despachado con transportadora X"
        });

        Assert.True(resultado.Exitoso);
        var pedido = await ctx.Pedidos.Include(p => p.Historial).FirstAsync(p => p.Id == confirmado.Id);
        Assert.Equal(EstadoPedido.Enviado, pedido.Estado);
        Assert.Equal(3, pedido.Historial.Count); // + Pagado->Enviado
    }

    [Fact]
    public async Task CambiarEstadoAsync_TransicionInvalida_Falla()
    {
        var (_, service, _, direccion, _) = CrearEscenarioBase(cantidadEnCarrito: 1);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id, MedioPago = "PSE (simulado)" });

        // El pedido queda en Pagado; saltar directo a Entregado sin pasar por Enviado no es válido.
        var resultado = await service.CambiarEstadoAsync(new CambiarEstadoRequest
        {
            PedidoId = confirmado.Id!.Value,
            NuevoEstado = EstadoPedido.Entregado
        });

        Assert.False(resultado.Exitoso);
    }

    [Fact]
    public async Task ObtenerDetalleAsync_UsuarioQueNoEsDuenio_DevuelveNullSalvoQueSeaAdmin()
    {
        var (_, service, _, direccion, _) = CrearEscenarioBase(cantidadEnCarrito: 1);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id, MedioPago = "PSE (simulado)" });

        var comoOtroUsuario = await service.ObtenerDetalleAsync(confirmado.Id!.Value, "otro-usuario", esAdmin: false);
        var comoAdmin = await service.ObtenerDetalleAsync(confirmado.Id!.Value, "otro-usuario", esAdmin: true);

        Assert.Null(comoOtroUsuario);
        Assert.NotNull(comoAdmin);
    }

    [Fact]
    public async Task CancelarAsync_PedidoPropioCancelable_CambiaEstadoYRestituyeStock()
    {
        var (ctx, service, producto, direccion, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 3);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id, MedioPago = "PSE (simulado)" });

        var stockTrasComprar = (await ctx.Productos.FindAsync(producto.Id))!.StockDisponible;

        var resultado = await service.CancelarAsync(UsuarioId, confirmado.Id!.Value);

        Assert.True(resultado.Exitoso);

        var pedido = await ctx.Pedidos.Include(p => p.Historial).FirstAsync(p => p.Id == confirmado.Id);
        Assert.Equal(EstadoPedido.Cancelado, pedido.Estado);
        Assert.Contains(pedido.Historial, h => h.EstadoNuevo == EstadoPedido.Cancelado);

        var productoFinal = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(stockTrasComprar + 3, productoFinal!.StockDisponible);
    }

    [Fact]
    public async Task CancelarAsync_PedidoDeOtroUsuario_Falla()
    {
        var (ctx, service, _, direccion, _) = CrearEscenarioBase(cantidadEnCarrito: 1);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id, MedioPago = "PSE (simulado)" });

        var resultado = await service.CancelarAsync("otro-usuario", confirmado.Id!.Value);

        Assert.False(resultado.Exitoso);
        var pedido = await ctx.Pedidos.FindAsync(confirmado.Id!.Value);
        Assert.Equal(EstadoPedido.Pagado, pedido!.Estado);
    }

    [Fact]
    public async Task CancelarAsync_PedidoYaEnviado_Falla()
    {
        var (ctx, service, _, direccion, _) = CrearEscenarioBase(cantidadEnCarrito: 1);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id, MedioPago = "PSE (simulado)" });
        await service.CambiarEstadoAsync(new CambiarEstadoRequest { PedidoId = confirmado.Id!.Value, NuevoEstado = EstadoPedido.Enviado });

        var resultado = await service.CancelarAsync(UsuarioId, confirmado.Id!.Value);

        Assert.False(resultado.Exitoso);
        var pedido = await ctx.Pedidos.FindAsync(confirmado.Id!.Value);
        Assert.Equal(EstadoPedido.Enviado, pedido!.Estado);
    }

    [Fact]
    public async Task CambiarEstadoAsync_ACancelado_TambienRestituyeStock()
    {
        var (ctx, service, producto, direccion, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 4);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id, MedioPago = "PSE (simulado)" });

        var stockTrasComprar = (await ctx.Productos.FindAsync(producto.Id))!.StockDisponible;

        var resultado = await service.CambiarEstadoAsync(new CambiarEstadoRequest
        {
            PedidoId = confirmado.Id!.Value,
            NuevoEstado = EstadoPedido.Cancelado,
            Observacion = "Cancelado por el admin a pedido del cliente."
        });

        Assert.True(resultado.Exitoso);
        var productoFinal = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(stockTrasComprar + 4, productoFinal!.StockDisponible);
    }

    [Fact]
    public async Task ConfirmarCompraAsync_EnviaCorreoDeConfirmacionAlComprador()
    {
        var (_, service, _, direccion, emailSender) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 2);
        await service.ObtenerCheckoutAsync(UsuarioId);

        var resultado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id, MedioPago = "PSE (simulado)" });

        Assert.True(resultado.Exitoso);
        Assert.Single(emailSender.Enviados);
        Assert.Equal("cliente@test.com", emailSender.Enviados[0].Destinatario);
        Assert.Contains("confirmación", emailSender.Enviados[0].Asunto, StringComparison.OrdinalIgnoreCase);
    }
}
