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

public class ProductoServiceTests
{
    private static ApplicationDbContext CrearContexto()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static (ApplicationDbContext ctx, ProductoService service, Categoria catA, Categoria catB, Marca marcaA, Marca marcaB) CrearEscenarioBase()
    {
        var ctx = CrearContexto();

        var catA = new Categoria { Nombre = "Tecnología", Slug = "tecnologia" };
        var catB = new Categoria { Nombre = "Hogar", Slug = "hogar" };
        var marcaA = new Marca { Nombre = "MarcaA" };
        var marcaB = new Marca { Nombre = "MarcaB" };
        ctx.Categorias.AddRange(catA, catB);
        ctx.Marcas.AddRange(marcaA, marcaB);
        ctx.SaveChanges();

        var service = new ProductoService(new UnitOfWork(ctx));
        return (ctx, service, catA, catB, marcaA, marcaB);
    }

    private static Producto NuevoProducto(Categoria cat, Marca marca, string sku, string nombre, decimal precioBase, decimal iva = 19m, bool activo = true)
    {
        return new Producto
        {
            SKU = sku,
            Nombre = nombre,
            Descripcion = nombre,
            PrecioBase = precioBase,
            PorcentajeIVA = iva,
            Categoria = cat,
            Marca = marca,
            StockDisponible = 10,
            StockMinimo = 2,
            Activo = activo
        };
    }

    [Fact]
    public async Task BuscarAsync_FiltraPorCategoria_DevuelveSoloEsaCategoria()
    {
        var (ctx, service, catA, catB, marcaA, _) = CrearEscenarioBase();
        ctx.Productos.AddRange(
            NuevoProducto(catA, marcaA, "A-1", "Audífonos", 100_000m),
            NuevoProducto(catB, marcaA, "B-1", "Lámpara", 80_000m));
        await ctx.SaveChangesAsync();

        var resultado = await service.BuscarAsync(new CatalogoFiltroDto { CategoriaId = catA.Id });

        Assert.Single(resultado.Items);
        Assert.Equal("A-1", resultado.Items[0].SKU);
    }

    [Fact]
    public async Task BuscarAsync_FiltraPorMarca_DevuelveSoloEsaMarca()
    {
        var (ctx, service, catA, _, marcaA, marcaB) = CrearEscenarioBase();
        ctx.Productos.AddRange(
            NuevoProducto(catA, marcaA, "A-1", "Audífonos", 100_000m),
            NuevoProducto(catA, marcaB, "A-2", "Cargador", 50_000m));
        await ctx.SaveChangesAsync();

        var resultado = await service.BuscarAsync(new CatalogoFiltroDto { MarcaId = marcaB.Id });

        Assert.Single(resultado.Items);
        Assert.Equal("A-2", resultado.Items[0].SKU);
    }

    [Fact]
    public async Task BuscarAsync_FiltraPorRangoDePrecioConIVA_ExcluyeFueraDeRango()
    {
        var (ctx, service, catA, _, marcaA, _) = CrearEscenarioBase();
        // Precio con IVA (19%): 100_000 -> 119_000 ; 500_000 -> 595_000
        ctx.Productos.AddRange(
            NuevoProducto(catA, marcaA, "BARATO", "Producto barato", 100_000m),
            NuevoProducto(catA, marcaA, "CARO", "Producto caro", 500_000m));
        await ctx.SaveChangesAsync();

        var resultado = await service.BuscarAsync(new CatalogoFiltroDto { PrecioMin = 200_000m, PrecioMax = 600_000m });

        Assert.Single(resultado.Items);
        Assert.Equal("CARO", resultado.Items[0].SKU);
    }

    [Fact]
    public async Task BuscarAsync_BuscaPorTextoEnNombreOSku_EncuentraCoincidencias()
    {
        var (ctx, service, catA, _, marcaA, _) = CrearEscenarioBase();
        ctx.Productos.AddRange(
            NuevoProducto(catA, marcaA, "TEC-0099", "Audífonos inalámbricos", 100_000m),
            NuevoProducto(catA, marcaA, "HOG-0001", "Lámpara de mesa", 80_000m));
        await ctx.SaveChangesAsync();

        var porNombre = await service.BuscarAsync(new CatalogoFiltroDto { Busqueda = "audífonos" });
        var porSku = await service.BuscarAsync(new CatalogoFiltroDto { Busqueda = "hog-0001" });

        Assert.Single(porNombre.Items);
        Assert.Equal("TEC-0099", porNombre.Items[0].SKU);
        Assert.Single(porSku.Items);
        Assert.Equal("HOG-0001", porSku.Items[0].SKU);
    }

    [Fact]
    public async Task BuscarAsync_BuscaSinTildes_EncuentraProductoConTilde()
    {
        var (ctx, service, catA, _, marcaA, _) = CrearEscenarioBase();
        ctx.Productos.Add(NuevoProducto(catA, marcaA, "HOG-0002", "Lámpara de mesa LED", 89_000m));
        await ctx.SaveChangesAsync();

        var resultado = await service.BuscarAsync(new CatalogoFiltroDto { Busqueda = "lampara" });

        Assert.Single(resultado.Items);
        Assert.Equal("HOG-0002", resultado.Items[0].SKU);
    }

    [Fact]
    public async Task BuscarAsync_ExcluyeProductosInactivos()
    {
        var (ctx, service, catA, _, marcaA, _) = CrearEscenarioBase();
        ctx.Productos.AddRange(
            NuevoProducto(catA, marcaA, "ACTIVO", "Producto activo", 100_000m),
            NuevoProducto(catA, marcaA, "INACTIVO", "Producto inactivo", 100_000m, activo: false));
        await ctx.SaveChangesAsync();

        var resultado = await service.BuscarAsync(new CatalogoFiltroDto());

        Assert.Single(resultado.Items);
        Assert.Equal("ACTIVO", resultado.Items[0].SKU);
    }

    [Fact]
    public async Task BuscarAsync_Pagina_DevuelveTotalPagesYPageSizeCorrectos()
    {
        var (ctx, service, catA, _, marcaA, _) = CrearEscenarioBase();
        for (var i = 1; i <= 15; i++)
        {
            ctx.Productos.Add(NuevoProducto(catA, marcaA, $"SKU-{i:D2}", $"Producto {i:D2}", 10_000m * i));
        }
        await ctx.SaveChangesAsync();

        var pagina1 = await service.BuscarAsync(new CatalogoFiltroDto { Page = 1 });
        var pagina2 = await service.BuscarAsync(new CatalogoFiltroDto { Page = 2 });

        Assert.Equal(15, pagina1.TotalCount);
        Assert.Equal(2, pagina1.TotalPages);
        Assert.Equal(12, pagina1.Items.Count);
        Assert.Equal(3, pagina2.Items.Count);
    }

    [Fact]
    public async Task ObtenerDetalleAsync_CalculaDesgloseDeIvaCorrectamente()
    {
        var (ctx, service, catA, _, marcaA, _) = CrearEscenarioBase();
        var producto = NuevoProducto(catA, marcaA, "SKU-IVA", "Producto con IVA", 100_000m, iva: 19m);
        ctx.Productos.Add(producto);
        await ctx.SaveChangesAsync();

        var detalle = await service.ObtenerDetalleAsync(producto.Id, usuarioId: null);

        Assert.NotNull(detalle);
        Assert.Equal(100_000m, detalle!.PrecioBase);
        Assert.Equal(19_000m, detalle.ValorIVA);
        Assert.Equal(119_000m, detalle.PrecioConIVA);
    }

    [Fact]
    public async Task ObtenerDetalleAsync_UsuarioSinSesion_PuedeResenarEsFalso()
    {
        var (ctx, service, catA, _, marcaA, _) = CrearEscenarioBase();
        var producto = NuevoProducto(catA, marcaA, "SKU-R1", "Producto reseñable", 50_000m);
        ctx.Productos.Add(producto);
        await ctx.SaveChangesAsync();

        var detalle = await service.ObtenerDetalleAsync(producto.Id, usuarioId: null);

        Assert.NotNull(detalle);
        Assert.False(detalle!.PuedeResenar);
    }

    [Fact]
    public async Task ObtenerDetalleAsync_UsuarioQueCompro_PuedeResenarEsTrue()
    {
        var (ctx, service, catA, _, marcaA, _) = CrearEscenarioBase();
        var producto = NuevoProducto(catA, marcaA, "SKU-R2", "Producto reseñable", 50_000m);
        ctx.Productos.Add(producto);
        await ctx.SaveChangesAsync();

        var (usuarioId, _) = await CrearCompraAsync(ctx, producto);

        var detalle = await service.ObtenerDetalleAsync(producto.Id, usuarioId);

        Assert.NotNull(detalle);
        Assert.True(detalle!.PuedeResenar);
    }

    [Fact]
    public async Task ObtenerDetalleAsync_UsuarioQueYaReseño_PuedeResenarEsFalsoYSeVeLaResena()
    {
        var (ctx, service, catA, _, marcaA, _) = CrearEscenarioBase();
        var producto = NuevoProducto(catA, marcaA, "SKU-R3", "Producto reseñable", 50_000m);
        ctx.Productos.Add(producto);
        await ctx.SaveChangesAsync();

        var (usuarioId, _) = await CrearCompraAsync(ctx, producto);
        ctx.Resenas.Add(new Resena { ProductoId = producto.Id, UsuarioId = usuarioId, Calificacion = 5, Comentario = "Excelente" });
        await ctx.SaveChangesAsync();

        var detalle = await service.ObtenerDetalleAsync(producto.Id, usuarioId);

        Assert.NotNull(detalle);
        Assert.False(detalle!.PuedeResenar);
        Assert.Equal(1, detalle.CantidadResenas);
        Assert.Equal(5m, detalle.CalificacionPromedio);
        Assert.Single(detalle.Resenas);
    }

    [Fact]
    public async Task BuscarAsync_CalculaPromedioYConteoDeResenas()
    {
        var (ctx, service, catA, _, marcaA, _) = CrearEscenarioBase();
        var producto = NuevoProducto(catA, marcaA, "SKU-R4", "Producto con reseñas", 50_000m);
        ctx.Productos.Add(producto);
        await ctx.SaveChangesAsync();

        var usuario1 = new ApplicationUser { Id = "u1", UserName = "u1@test.com", Email = "u1@test.com" };
        var usuario2 = new ApplicationUser { Id = "u2", UserName = "u2@test.com", Email = "u2@test.com" };
        ctx.Users.AddRange(usuario1, usuario2);
        ctx.Resenas.AddRange(
            new Resena { ProductoId = producto.Id, UsuarioId = "u1", Calificacion = 4, Comentario = "Bien" },
            new Resena { ProductoId = producto.Id, UsuarioId = "u2", Calificacion = 2, Comentario = "Regular" });
        await ctx.SaveChangesAsync();

        var resultado = await service.BuscarAsync(new CatalogoFiltroDto());

        var item = resultado.Items.Single(i => i.SKU == "SKU-R4");
        Assert.Equal(2, item.CantidadResenas);
        Assert.Equal(3m, item.CalificacionPromedio);
    }

    /// <summary>Arma una compra real (vía PedidoService) para poder probar "compra verificada" — deja el pedido en Pagado.</summary>
    private static async Task<(string UsuarioId, int PedidoId)> CrearCompraAsync(ApplicationDbContext ctx, Producto producto, int cantidad = 1)
    {
        const string usuarioId = "usuario-resena";
        var usuario = new ApplicationUser { Id = usuarioId, UserName = "resena@test.com", Email = "resena@test.com" };
        var direccion = new DireccionEnvio
        {
            UsuarioId = usuarioId,
            NombreDestinatario = "Cliente Reseña",
            Telefono = "3000000000",
            Direccion = "Calle falsa 123",
            Ciudad = "Bucaramanga",
            Departamento = "Santander"
        };
        ctx.Users.Add(usuario);
        ctx.DireccionesEnvio.Add(direccion);
        await ctx.SaveChangesAsync();

        ctx.CarritoItems.Add(new CarritoItem { UsuarioId = usuarioId, ProductoId = producto.Id, Cantidad = cantidad });
        await ctx.SaveChangesAsync();

        var unitOfWork = new UnitOfWork(ctx);
        var carritoService = new CarritoService(unitOfWork);
        var inventarioService = new InventarioService(unitOfWork);
        var configuration = new ConfigurationBuilder().Build();
        var pedidoService = new PedidoService(unitOfWork, carritoService, inventarioService, configuration, new EmailSenderFalso(), new PaymentGatewayFalso());

        await pedidoService.ObtenerCheckoutAsync(usuarioId);
        var resultado = await pedidoService.ConfirmarCompraAsync(usuarioId, new ConfirmarCheckoutRequest
        {
            DireccionEnvioId = direccion.Id
        }, "https://localhost/Pagos/Retorno");

        var pedido = await ctx.Pedidos.FindAsync(resultado.Id!.Value);
        await pedidoService.ProcesarResultadoPagoAsync(pedido!.NumeroPedido, aprobado: true, $"wompi-tx-{resultado.Id}", "CARD");

        return (usuarioId, resultado.Id!.Value);
    }
}
