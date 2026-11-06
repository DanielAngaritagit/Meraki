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

public class RetractoServiceTests
{
    private const string UsuarioId = "usuario-1";

    private static ApplicationDbContext CrearContexto()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static async Task<(ApplicationDbContext ctx, RetractoService retractoService, Producto producto, int PedidoId, EmailSenderFalso emailSender)> CrearPedidoEntregadoAsync(int stock = 10, int cantidad = 2, TimeProvider? reloj = null)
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
        await ctx.SaveChangesAsync();

        ctx.CarritoItems.Add(new CarritoItem { UsuarioId = UsuarioId, ProductoId = producto.Id, Cantidad = cantidad });
        await ctx.SaveChangesAsync();

        var unitOfWork = new UnitOfWork(ctx);
        var carritoService = new CarritoService(unitOfWork);
        var inventarioService = new InventarioService(unitOfWork);
        var configuration = new ConfigurationBuilder().Build();
        var pedidoService = new PedidoService(unitOfWork, carritoService, inventarioService, configuration, new EmailSenderFalso(), new PaymentGatewayFalso());
        var emailSender = new EmailSenderFalso();
        var retractoService = new RetractoService(unitOfWork, configuration, emailSender, reloj);

        await pedidoService.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await pedidoService.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest
        {
            DireccionEnvioId = direccion.Id
        }, "https://localhost/Pagos/Retorno");
        var pedidoId = confirmado.Id!.Value;
        var pedidoCreado = await ctx.Pedidos.FindAsync(pedidoId);
        await pedidoService.ProcesarResultadoPagoAsync(pedidoCreado!.NumeroPedido, aprobado: true, $"wompi-tx-{pedidoId}", "CARD");

        await pedidoService.CambiarEstadoAsync(new CambiarEstadoRequest { PedidoId = pedidoId, NuevoEstado = EstadoPedido.Enviado });
        await pedidoService.CambiarEstadoAsync(new CambiarEstadoRequest { PedidoId = pedidoId, NuevoEstado = EstadoPedido.Entregado });

        return (ctx, retractoService, producto, pedidoId, emailSender);
    }

    [Fact]
    public async Task SolicitarAsync_DentroDePlazoTrasEntregado_Ok()
    {
        var (ctx, retractoService, _, pedidoId, emailSender) = await CrearPedidoEntregadoAsync();

        var resultado = await retractoService.SolicitarAsync(UsuarioId, new SolicitarRetractoRequest
        {
            PedidoId = pedidoId,
            Motivo = "No era lo que esperaba"
        });

        Assert.True(resultado.Exitoso);
        Assert.Equal(1, await ctx.DerechosRetracto.CountAsync());
        Assert.Single(emailSender.Enviados);
    }

    [Fact]
    public async Task SolicitarAsync_FueraDePlazo_Falla()
    {
        var (ctx, retractoService, _, pedidoId, _) = await CrearPedidoEntregadoAsync();

        // Simula que la entrega ocurrió hace 10 días (fuera de los 5 días hábiles del plazo legal).
        var entregaHistorial = await ctx.PedidoEstadoHistorial
            .FirstAsync(h => h.PedidoId == pedidoId && h.EstadoNuevo == EstadoPedido.Entregado);
        entregaHistorial.Fecha = DateTime.UtcNow.AddDays(-10);
        await ctx.SaveChangesAsync();

        var resultado = await retractoService.SolicitarAsync(UsuarioId, new SolicitarRetractoRequest { PedidoId = pedidoId });

        Assert.False(resultado.Exitoso);
        Assert.Equal(0, await ctx.DerechosRetracto.CountAsync());
    }

    /// <summary>Encuentra, por aproximaciones sucesivas, una fecha de entrega tal que
    /// <c>PlazoRetractoCalculator.CalcularFechaLimite(entrega)</c> caiga exactamente en <paramref name="objetivo"/>.
    /// El cálculo salta fines de semana en pasos de día completo, así que no es una resta directa de
    /// 5 días. Ojo: el límite siempre cae en día hábil, así que <paramref name="objetivo"/> debe ser un día
    /// hábil — con un sábado o domingo no hay solución (por eso los tests de borde usan <see cref="AhoraFijo"/>).</summary>
    private static DateTime EntregaParaQueElLimiteCaigaEn(DateTime objetivo)
    {
        var entrega = objetivo.AddDays(-7);
        for (var intento = 0; intento < 5; intento++)
        {
            var limiteActual = ECommerce.Application.Common.PlazoRetractoCalculator.CalcularFechaLimite(entrega);
            var diferencia = objetivo - limiteActual;
            if (diferencia == TimeSpan.Zero) break;
            entrega = entrega.Add(diferencia);
        }
        return entrega;
    }

    // CB-012: el corte es "> fechaLimite", no ">=" — justo antes del límite todavía se puede solicitar,
    // justo después ya no. Se ubica la entrega de forma que el límite calculado caiga a ±3s de "ahora".
    // "Ahora" es un miércoles fijo: con el reloj real, un CI corriendo en fin de semana no tiene un
    // límite posible a ±3s (siempre cae en día hábil) y el test fallaba los sábados y domingos.
    private static readonly DateTime AhoraFijo = new(2026, 10, 7, 15, 0, 0, DateTimeKind.Utc); // miércoles

    [Fact]
    public async Task SolicitarAsync_JustoAntesDelLimite_Acepta()
    {
        var (ctx, retractoService, _, pedidoId, _) = await CrearPedidoEntregadoAsync(reloj: new RelojFijo(AhoraFijo));
        var entregaHistorial = await ctx.PedidoEstadoHistorial.FirstAsync(h => h.PedidoId == pedidoId && h.EstadoNuevo == EstadoPedido.Entregado);
        entregaHistorial.Fecha = EntregaParaQueElLimiteCaigaEn(AhoraFijo.AddSeconds(3));
        await ctx.SaveChangesAsync();

        var resultado = await retractoService.SolicitarAsync(UsuarioId, new SolicitarRetractoRequest { PedidoId = pedidoId });

        Assert.True(resultado.Exitoso);
    }

    [Fact]
    public async Task SolicitarAsync_JustoDespuesDelLimite_Rechaza()
    {
        var (ctx, retractoService, _, pedidoId, _) = await CrearPedidoEntregadoAsync(reloj: new RelojFijo(AhoraFijo));
        var entregaHistorial = await ctx.PedidoEstadoHistorial.FirstAsync(h => h.PedidoId == pedidoId && h.EstadoNuevo == EstadoPedido.Entregado);
        entregaHistorial.Fecha = EntregaParaQueElLimiteCaigaEn(AhoraFijo.AddSeconds(-3));
        await ctx.SaveChangesAsync();

        var resultado = await retractoService.SolicitarAsync(UsuarioId, new SolicitarRetractoRequest { PedidoId = pedidoId });

        Assert.False(resultado.Exitoso);
    }

    [Fact]
    public async Task SolicitarAsync_SiYaExisteUnaSolicitud_Falla()
    {
        var (ctx, retractoService, _, pedidoId, _) = await CrearPedidoEntregadoAsync();
        await retractoService.SolicitarAsync(UsuarioId, new SolicitarRetractoRequest { PedidoId = pedidoId });

        var resultado = await retractoService.SolicitarAsync(UsuarioId, new SolicitarRetractoRequest { PedidoId = pedidoId });

        Assert.False(resultado.Exitoso);
        Assert.Equal(1, await ctx.DerechosRetracto.CountAsync());
    }

    [Fact]
    public async Task ResolverAsync_Aprobando_CambiaPedidoAReembolsadoYRestituyeStock()
    {
        var (ctx, retractoService, producto, pedidoId, emailSender) = await CrearPedidoEntregadoAsync(stock: 10, cantidad: 3);
        await retractoService.SolicitarAsync(UsuarioId, new SolicitarRetractoRequest { PedidoId = pedidoId });
        emailSender.Enviados.Clear(); // solo nos interesa el correo que dispara ResolverAsync, no el de SolicitarAsync

        var stockAntes = (await ctx.Productos.FindAsync(producto.Id))!.StockDisponible;

        var resultado = await retractoService.ResolverAsync(new ResolverRetractoRequest
        {
            PedidoId = pedidoId,
            Aprobar = true,
            Observacion = "Producto en buen estado"
        });

        Assert.True(resultado.Exitoso);

        var pedido = await ctx.Pedidos.Include(p => p.Historial).FirstAsync(p => p.Id == pedidoId);
        Assert.Equal(EstadoPedido.Reembolsado, pedido.Estado);
        Assert.Contains(pedido.Historial, h => h.EstadoNuevo == EstadoPedido.Reembolsado);

        var productoFinal = await ctx.Productos.FindAsync(producto.Id);
        Assert.Equal(stockAntes + 3, productoFinal!.StockDisponible);

        var retracto = await ctx.DerechosRetracto.FirstAsync(r => r.PedidoId == pedidoId);
        Assert.Equal(EstadoRetracto.Aprobado, retracto.Estado);
        Assert.NotNull(retracto.FechaResolucion);

        Assert.Single(emailSender.Enviados);
        Assert.Contains("aprobado", emailSender.Enviados[0].Asunto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResolverAsync_Rechazando_NoCambiaElEstadoDelPedido()
    {
        var (ctx, retractoService, _, pedidoId, emailSender) = await CrearPedidoEntregadoAsync();
        await retractoService.SolicitarAsync(UsuarioId, new SolicitarRetractoRequest { PedidoId = pedidoId });
        emailSender.Enviados.Clear();

        var resultado = await retractoService.ResolverAsync(new ResolverRetractoRequest
        {
            PedidoId = pedidoId,
            Aprobar = false,
            Observacion = "El producto ya fue usado"
        });

        Assert.True(resultado.Exitoso);

        var pedido = await ctx.Pedidos.FindAsync(pedidoId);
        Assert.Equal(EstadoPedido.Entregado, pedido!.Estado);

        var retracto = await ctx.DerechosRetracto.FirstAsync(r => r.PedidoId == pedidoId);
        Assert.Equal(EstadoRetracto.Rechazado, retracto.Estado);

        Assert.Single(emailSender.Enviados);
        Assert.Contains("rechazado", emailSender.Enviados[0].Asunto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResolverAsync_SolicitudYaResuelta_Falla()
    {
        var (ctx, retractoService, _, pedidoId, _) = await CrearPedidoEntregadoAsync();
        await retractoService.SolicitarAsync(UsuarioId, new SolicitarRetractoRequest { PedidoId = pedidoId });
        await retractoService.ResolverAsync(new ResolverRetractoRequest { PedidoId = pedidoId, Aprobar = true });

        var resultado = await retractoService.ResolverAsync(new ResolverRetractoRequest { PedidoId = pedidoId, Aprobar = false });

        Assert.False(resultado.Exitoso);
    }

    [Fact]
    public async Task ResolverAsync_SinSolicitudPrevia_Falla()
    {
        var (_, retractoService, _, pedidoId, _) = await CrearPedidoEntregadoAsync();

        var resultado = await retractoService.ResolverAsync(new ResolverRetractoRequest { PedidoId = pedidoId, Aprobar = true });

        Assert.False(resultado.Exitoso);
    }
}
