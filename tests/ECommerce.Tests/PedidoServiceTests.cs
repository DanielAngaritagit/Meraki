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

    private const string UrlRetorno = "https://localhost/Pagos/Retorno";

    private static (ApplicationDbContext ctx, PedidoService service, Producto producto, DireccionEnvio direccion, EmailSenderFalso emailSender, PaymentGatewayFalso paymentGateway) CrearEscenarioBase(int stock = 10, int cantidadEnCarrito = 2)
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
        var paymentGateway = new PaymentGatewayFalso();
        var service = new PedidoService(unitOfWork, carritoService, inventarioService, configuration, emailSender, paymentGateway);

        return (ctx, service, producto, direccion, emailSender, paymentGateway);
    }

    /// <summary>Simula el flujo completo comprador→Wompi aprobado, para tests que solo necesitan un pedido ya en Pagado.</summary>
    private static async Task<ResultadoOperacion> ConfirmarYPagarAsync(ApplicationDbContext ctx, PedidoService service, string usuarioId, ConfirmarCheckoutRequest request, bool aprobado = true)
    {
        var resultado = await service.ConfirmarCompraAsync(usuarioId, request, UrlRetorno);
        if (!resultado.Exitoso) return resultado;

        var pedido = await ctx.Pedidos.FindAsync(resultado.Id!.Value);
        return await service.ProcesarResultadoPagoAsync(pedido!.NumeroPedido, aprobado, "wompi-tx-test", "CARD");
    }

    [Fact]
    public async Task ObtenerCheckoutAsync_ConCarritoVacio_DevuelveNull()
    {
        var (_, service, _, _, _, _) = CrearEscenarioBase(cantidadEnCarrito: 0);

        var checkout = await service.ObtenerCheckoutAsync(UsuarioId);

        Assert.Null(checkout);
    }

    [Fact]
    public async Task ObtenerCheckoutAsync_ReservaElStockYArmaElResumen()
    {
        var (ctx, service, producto, _, _, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 3);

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
        var (_, service, _, direccion, _, _) = CrearEscenarioBase(cantidadEnCarrito: 0);

        var resultado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest
        {
            DireccionEnvioId = direccion.Id
        }, UrlRetorno);

        Assert.False(resultado.Exitoso);
    }

    [Fact]
    public async Task ConfirmarCompraAsync_Exitoso_CreaPedidoDescuentaStockYVaciaElCarritoYQuedaPendientePago()
    {
        var (ctx, service, producto, direccion, _, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 3);
        await service.ObtenerCheckoutAsync(UsuarioId); // simula la reserva que se crea al entrar a /Checkout

        var resultado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest
        {
            DireccionEnvioId = direccion.Id
        }, UrlRetorno);

        Assert.True(resultado.Exitoso);
        Assert.False(string.IsNullOrWhiteSpace(resultado.UrlPago)); // hay que redirigir al comprador a Wompi

        var productoFinal = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(7, productoFinal!.StockDisponible); // 10 - 3 (se descuenta al confirmar, no al pagar)
        Assert.Equal(0, productoFinal.StockReservado); // la reserva se liberó al convertirse en pedido

        Assert.Equal(0, await ctx.CarritoItems.CountAsync());
        Assert.Equal(0, await ctx.ReservasInventario.CountAsync());

        var pedido = await ctx.Pedidos.Include(p => p.Detalles).Include(p => p.Historial).FirstAsync();
        Assert.Equal(EstadoPedido.PendientePago, pedido.Estado); // el pago real todavía no se ha confirmado
        Assert.Single(pedido.Detalles);
        Assert.Equal(3, pedido.Detalles.First().Cantidad);
        Assert.Single(pedido.Historial); // Creado->PendientePago
        Assert.Null(pedido.Factura); // la factura se emite al momento del pago, no antes
    }

    [Fact]
    public async Task ConfirmarCompraAsync_SiElStockSeAgotaDespuesDeReservar_NoPermiteLaCompra()
    {
        var (ctx, service, producto, direccion, _, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 3);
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
            DireccionEnvioId = direccion.Id
        }, UrlRetorno);

        Assert.False(resultado.Exitoso);
        Assert.Equal(0, await ctx.Pedidos.CountAsync());
    }

    [Fact]
    public async Task CambiarEstadoAsync_TransicionValida_ActualizaEstadoYRegistraHistorial()
    {
        var (ctx, service, _, direccion, _, _) = CrearEscenarioBase(cantidadEnCarrito: 1);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await ConfirmarYPagarAsync(ctx, service, UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id });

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
        var (ctx, service, _, direccion, _, _) = CrearEscenarioBase(cantidadEnCarrito: 1);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await ConfirmarYPagarAsync(ctx, service, UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id });

        // El pedido queda en Pagado; saltar directo a Entregado sin pasar por Enviado no es válido.
        var resultado = await service.CambiarEstadoAsync(new CambiarEstadoRequest
        {
            PedidoId = confirmado.Id!.Value,
            NuevoEstado = EstadoPedido.Entregado
        });

        Assert.False(resultado.Exitoso);
    }

    // CB-001: caso puntual del catálogo de transiciones prohibidas — Entregado no admite volver a Cancelado.
    [Fact]
    public async Task CambiarEstadoAsync_DeEntregadoACancelado_EsRechazado()
    {
        var (ctx, service, _, direccion, _, _) = CrearEscenarioBase(cantidadEnCarrito: 1);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await ConfirmarYPagarAsync(ctx, service, UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id });
        await service.CambiarEstadoAsync(new CambiarEstadoRequest { PedidoId = confirmado.Id!.Value, NuevoEstado = EstadoPedido.Enviado });
        await service.CambiarEstadoAsync(new CambiarEstadoRequest { PedidoId = confirmado.Id!.Value, NuevoEstado = EstadoPedido.Entregado });

        var resultado = await service.CambiarEstadoAsync(new CambiarEstadoRequest
        {
            PedidoId = confirmado.Id!.Value,
            NuevoEstado = EstadoPedido.Cancelado
        });

        Assert.False(resultado.Exitoso);
        var pedidoFinal = await ctx.Pedidos.FindAsync(confirmado.Id!.Value);
        Assert.Equal(EstadoPedido.Entregado, pedidoFinal!.Estado);
    }

    // CB-004: los tres estados terminales (Cancelado, Reembolsado, Entregado) no admiten ninguna
    // transición de salida — TransicionesPermitidas los mapea a un arreglo vacío. Reembolsado solo
    // se alcanza hoy vía RetractoService (no vía CambiarEstadoAsync), así que se fuerza directo en
    // el contexto para probar la máquina de estados igual.
    [Theory]
    [InlineData(EstadoPedido.Cancelado)]
    [InlineData(EstadoPedido.Reembolsado)]
    [InlineData(EstadoPedido.Entregado)]
    public async Task CambiarEstadoAsync_DesdeEstadoTerminal_NoPermiteNingunaTransicion(EstadoPedido estadoTerminal)
    {
        var (ctx, service, _, direccion, _, _) = CrearEscenarioBase(cantidadEnCarrito: 1);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await ConfirmarYPagarAsync(ctx, service, UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id });

        var pedido = await ctx.Pedidos.FindAsync(confirmado.Id!.Value);
        pedido!.Estado = estadoTerminal;
        await ctx.SaveChangesAsync();

        var resultado = await service.CambiarEstadoAsync(new CambiarEstadoRequest
        {
            PedidoId = confirmado.Id!.Value,
            NuevoEstado = EstadoPedido.PendientePago
        });

        Assert.False(resultado.Exitoso);
        var pedidoFinal = await ctx.Pedidos.FindAsync(confirmado.Id!.Value);
        Assert.Equal(estadoTerminal, pedidoFinal!.Estado);
    }

    [Fact]
    public async Task ObtenerDetalleAsync_UsuarioQueNoEsDuenio_DevuelveNullSalvoQueSeaAdmin()
    {
        var (ctx, service, _, direccion, _, _) = CrearEscenarioBase(cantidadEnCarrito: 1);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await ConfirmarYPagarAsync(ctx, service, UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id });

        var comoOtroUsuario = await service.ObtenerDetalleAsync(confirmado.Id!.Value, "otro-usuario", esAdmin: false);
        var comoAdmin = await service.ObtenerDetalleAsync(confirmado.Id!.Value, "otro-usuario", esAdmin: true);

        Assert.Null(comoOtroUsuario);
        Assert.NotNull(comoAdmin);
    }

    [Fact]
    public async Task CancelarAsync_PedidoPropioCancelable_CambiaEstadoYRestituyeStock()
    {
        var (ctx, service, producto, direccion, _, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 3);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await ConfirmarYPagarAsync(ctx, service, UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id });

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
        var (ctx, service, _, direccion, _, _) = CrearEscenarioBase(cantidadEnCarrito: 1);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await ConfirmarYPagarAsync(ctx, service, UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id });

        var resultado = await service.CancelarAsync("otro-usuario", confirmado.Id!.Value);

        Assert.False(resultado.Exitoso);
        var pedido = await ctx.Pedidos.FindAsync(confirmado.Id!.Value);
        Assert.Equal(EstadoPedido.Pagado, pedido!.Estado);
    }

    [Fact]
    public async Task CancelarAsync_PedidoYaEnviado_Falla()
    {
        var (ctx, service, _, direccion, _, _) = CrearEscenarioBase(cantidadEnCarrito: 1);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await ConfirmarYPagarAsync(ctx, service, UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id });
        await service.CambiarEstadoAsync(new CambiarEstadoRequest { PedidoId = confirmado.Id!.Value, NuevoEstado = EstadoPedido.Enviado });

        var resultado = await service.CancelarAsync(UsuarioId, confirmado.Id!.Value);

        Assert.False(resultado.Exitoso);
        var pedido = await ctx.Pedidos.FindAsync(confirmado.Id!.Value);
        Assert.Equal(EstadoPedido.Enviado, pedido!.Estado);
    }

    [Fact]
    public async Task CambiarEstadoAsync_ACancelado_TambienRestituyeStock()
    {
        var (ctx, service, producto, direccion, _, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 4);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await ConfirmarYPagarAsync(ctx, service, UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id });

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
    public async Task ProcesarResultadoPagoAsync_Aprobado_TransicionaAPagadoGuardaReferenciaYEnviaCorreo()
    {
        var (ctx, service, _, direccion, emailSender, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 2);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id }, UrlRetorno);
        var pedidoCreado = await ctx.Pedidos.FindAsync(confirmado.Id!.Value);

        var resultado = await service.ProcesarResultadoPagoAsync(pedidoCreado!.NumeroPedido, aprobado: true, "wompi-tx-123", "CARD");

        Assert.True(resultado.Exitoso);
        var pedido = await ctx.Pedidos.Include(p => p.Factura).FirstAsync(p => p.Id == confirmado.Id);
        Assert.Equal(EstadoPedido.Pagado, pedido.Estado);
        Assert.Equal("wompi-tx-123", pedido.ReferenciaPago);
        Assert.Equal("CARD", pedido.MedioPago);
        Assert.NotNull(pedido.Factura);

        Assert.Single(emailSender.Enviados);
        Assert.Equal("cliente@test.com", emailSender.Enviados[0].Destinatario);
        Assert.Contains("confirmación", emailSender.Enviados[0].Asunto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProcesarResultadoPagoAsync_Rechazado_TransicionaACanceladoYRestituyeStock()
    {
        var (ctx, service, producto, direccion, emailSender, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 3);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id }, UrlRetorno);
        var pedidoCreado = await ctx.Pedidos.FindAsync(confirmado.Id!.Value);
        var stockTrasConfirmar = (await ctx.Productos.FindAsync(producto.Id))!.StockDisponible;

        var resultado = await service.ProcesarResultadoPagoAsync(pedidoCreado!.NumeroPedido, aprobado: false, "wompi-tx-456", null);

        Assert.True(resultado.Exitoso);
        var pedido = await ctx.Pedidos.FirstAsync(p => p.Id == confirmado.Id);
        Assert.Equal(EstadoPedido.Cancelado, pedido.Estado);

        var productoFinal = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(stockTrasConfirmar + 3, productoFinal!.StockDisponible);
        Assert.Empty(emailSender.Enviados); // no se envía correo de confirmación de compra si el pago fue rechazado
    }

    [Fact]
    public async Task ProcesarResultadoPagoAsync_LlamadoDosVecesConElMismoResultado_EsIdempotente()
    {
        var (ctx, service, _, direccion, emailSender, _) = CrearEscenarioBase(stock: 10, cantidadEnCarrito: 2);
        await service.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await service.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id }, UrlRetorno);
        var pedidoCreado = await ctx.Pedidos.FindAsync(confirmado.Id!.Value);

        await service.ProcesarResultadoPagoAsync(pedidoCreado!.NumeroPedido, aprobado: true, "wompi-tx-789", "PSE");
        await service.ProcesarResultadoPagoAsync(pedidoCreado.NumeroPedido, aprobado: true, "wompi-tx-789", "PSE");

        Assert.Single(emailSender.Enviados); // el segundo llamado no debe duplicar el correo
        var pedido = await ctx.Pedidos.Include(p => p.Historial).FirstAsync(p => p.Id == confirmado.Id);
        Assert.Equal(2, pedido.Historial.Count); // Creado->PendientePago, PendientePago->Pagado (no se agrega un tercero)
    }

    [Fact]
    public async Task ProcesarResultadoPagoAsync_PedidoInexistente_Falla()
    {
        var (_, service, _, _, _, _) = CrearEscenarioBase(cantidadEnCarrito: 0);

        var resultado = await service.ProcesarResultadoPagoAsync("PED-NO-EXISTE", aprobado: true, "wompi-tx-000", "CARD");

        Assert.False(resultado.Exitoso);
    }
}
