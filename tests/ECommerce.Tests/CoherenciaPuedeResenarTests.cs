using ECommerce.Application.DTOs;
using ECommerce.Application.Services;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Repositories;
using ECommerce.Tests.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ECommerce.Tests;

/// <summary>
/// CB-023: ProductoService y ResenaService mantienen cada uno su propio arreglo
/// "EstadosCompraValida" ([Pagado, Enviado, Entregado] en ambos, hoy). Si alguno se edita sin tocar
/// el otro, el botón "reseñar" (PuedeResenar) y la validación real del POST (CrearAsync) divergirían
/// silenciosamente. Este test recorre los 7 estados de EstadoPedido y verifica que ambos coincidan.
/// </summary>
public class CoherenciaPuedeResenarTests
{
    private const string UsuarioId = "usuario-1";

    private static ApplicationDbContext CrearContexto()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    [Theory]
    [InlineData(EstadoPedido.Creado)]
    [InlineData(EstadoPedido.PendientePago)]
    [InlineData(EstadoPedido.Pagado)]
    [InlineData(EstadoPedido.Enviado)]
    [InlineData(EstadoPedido.Entregado)]
    [InlineData(EstadoPedido.Cancelado)]
    [InlineData(EstadoPedido.Reembolsado)]
    public async Task PuedeResenarYCrearAsync_CoincidenParaCadaEstadoDePedido(EstadoPedido estadoPedido)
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
        ctx.CarritoItems.Add(new CarritoItem { UsuarioId = UsuarioId, ProductoId = producto.Id, Cantidad = 1 });
        await ctx.SaveChangesAsync();

        var carritoService = new CarritoService(unitOfWork);
        var inventarioService = new InventarioService(unitOfWork);
        var configuration = new ConfigurationBuilder().Build();
        var pedidoService = new PedidoService(unitOfWork, carritoService, inventarioService, configuration, new EmailSenderFalso(), new PaymentGatewayFalso());

        await pedidoService.ObtenerCheckoutAsync(UsuarioId);
        var confirmado = await pedidoService.ConfirmarCompraAsync(UsuarioId, new ConfirmarCheckoutRequest { DireccionEnvioId = direccion.Id }, "https://localhost/Pagos/Retorno");

        var pedido = await ctx.Pedidos.FindAsync(confirmado.Id!.Value);
        pedido!.Estado = estadoPedido; // se fuerza directo: el punto es aislar el estado, no recorrer cada transición real
        await ctx.SaveChangesAsync();

        var productoService = new ProductoService(unitOfWork);
        var resenaService = new ResenaService(unitOfWork);

        var detalle = await productoService.ObtenerDetalleAsync(producto.Id, UsuarioId);
        var intentoDeCrear = await resenaService.CrearAsync(UsuarioId, new CrearResenaRequest { ProductoId = producto.Id, Calificacion = 5, Comentario = "Test" });

        Assert.Equal(detalle!.PuedeResenar, intentoDeCrear.Exitoso);
    }
}
