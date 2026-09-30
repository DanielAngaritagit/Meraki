using ECommerce.Application.DTOs.Admin;
using ECommerce.Application.Services;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ECommerce.Tests;

public class AdminCatalogoServiceTests
{
    private static ApplicationDbContext CrearContexto()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static (ApplicationDbContext ctx, AdminCatalogoService service, Categoria categoria, Marca marca) CrearEscenarioBase()
    {
        var ctx = CrearContexto();
        var categoria = new Categoria { Nombre = "Tecnología", Slug = "tecnologia" };
        var marca = new Marca { Nombre = "MarcaA" };
        ctx.Categorias.Add(categoria);
        ctx.Marcas.Add(marca);
        ctx.SaveChanges();

        var service = new AdminCatalogoService(new UnitOfWork(ctx));
        return (ctx, service, categoria, marca);
    }

    private static ProductoFormDto FormularioValido(Categoria categoria, Marca marca, string sku = "SKU-1") => new()
    {
        SKU = sku,
        Nombre = "Producto de prueba",
        Descripcion = "Descripción",
        PrecioBase = 100_000m,
        PorcentajeIVA = 19m,
        CategoriaId = categoria.Id,
        MarcaId = marca.Id,
        StockDisponible = 20,
        StockMinimo = 5
    };

    [Fact]
    public async Task CrearProductoAsync_ConDatosValidos_LoCrea()
    {
        var (ctx, service, categoria, marca) = CrearEscenarioBase();

        var resultado = await service.CrearProductoAsync(FormularioValido(categoria, marca));

        Assert.True(resultado.Exitoso);
        Assert.Equal(1, await ctx.Productos.CountAsync());
    }

    [Fact]
    public async Task CrearProductoAsync_ConSkuDuplicado_Falla()
    {
        var (_, service, categoria, marca) = CrearEscenarioBase();
        await service.CrearProductoAsync(FormularioValido(categoria, marca, "SKU-DUP"));

        var resultado = await service.CrearProductoAsync(FormularioValido(categoria, marca, "SKU-DUP"));

        Assert.False(resultado.Exitoso);
        Assert.Contains("SKU", resultado.MensajeError);
    }

    [Fact]
    public async Task ActualizarProductoAsync_ConVersionActual_ActualizaCorrectamente()
    {
        var (_, service, categoria, marca) = CrearEscenarioBase();
        var creado = await service.CrearProductoAsync(FormularioValido(categoria, marca));

        var formEdicion = await service.ObtenerProductoParaEditarAsync(creado.Id!.Value);
        formEdicion!.Nombre = "Nombre actualizado";
        formEdicion.StockDisponible = 99;

        var resultado = await service.ActualizarProductoAsync(formEdicion);

        Assert.True(resultado.Exitoso);
        var productos = await service.ListarProductosAsync();
        Assert.Equal("Nombre actualizado", productos[0].Nombre);
        Assert.Equal(99, productos[0].StockDisponible);
    }

    [Fact]
    public async Task ActualizarProductoAsync_ConVersionDesactualizada_DevuelveErrorDeConcurrencia()
    {
        var (ctx, service, categoria, marca) = CrearEscenarioBase();
        var creado = await service.CrearProductoAsync(FormularioValido(categoria, marca));

        var formEdicion = await service.ObtenerProductoParaEditarAsync(creado.Id!.Value);

        // Otro proceso modifica el producto por su cuenta. Se fuerza el valor del token de
        // concurrencia porque el proveedor InMemory no simula el auto-incremento real de xmin
        // de PostgreSQL — en Postgres real esto ocurre solo con el UPDATE.
        var productoEnBd = await ctx.Productos.FindAsync(creado.Id!.Value);
        ctx.Entry(productoEnBd!).Property("xmin").CurrentValue = 999u;
        productoEnBd!.StockDisponible = 5;
        await ctx.SaveChangesAsync();

        // El formulario que ya estaba abierto manda la Version vieja.
        formEdicion!.Nombre = "Edición con datos viejos";
        var resultado = await service.ActualizarProductoAsync(formEdicion);

        Assert.False(resultado.Exitoso);
        Assert.Contains("modificado", resultado.MensajeError);
    }

    [Fact]
    public async Task ToggleActivoProductoAsync_AlternaElEstado()
    {
        var (_, service, categoria, marca) = CrearEscenarioBase();
        var creado = await service.CrearProductoAsync(FormularioValido(categoria, marca));

        await service.ToggleActivoProductoAsync(creado.Id!.Value);
        var productos = await service.ListarProductosAsync();
        Assert.False(productos[0].Activo);

        await service.ToggleActivoProductoAsync(creado.Id!.Value);
        productos = await service.ListarProductosAsync();
        Assert.True(productos[0].Activo);
    }

    [Fact]
    public async Task EliminarProductoAsync_DesactivadoSinVentas_LoBorraConSusItemsDeCarrito()
    {
        var (ctx, service, categoria, marca) = CrearEscenarioBase();
        var creado = await service.CrearProductoAsync(FormularioValido(categoria, marca));
        var id = creado.Id!.Value;
        await service.ToggleActivoProductoAsync(id);
        ctx.CarritoItems.Add(new CarritoItem { UsuarioId = "u1", ProductoId = id, Cantidad = 1 });
        await ctx.SaveChangesAsync();

        var resultado = await service.EliminarProductoAsync(id);

        Assert.True(resultado.Exitoso);
        Assert.Equal(0, await ctx.Productos.CountAsync());
        Assert.Equal(0, await ctx.CarritoItems.CountAsync());
    }

    [Fact]
    public async Task EliminarProductoAsync_Activo_FallaYNoBorra()
    {
        var (ctx, service, categoria, marca) = CrearEscenarioBase();
        var creado = await service.CrearProductoAsync(FormularioValido(categoria, marca));

        var resultado = await service.EliminarProductoAsync(creado.Id!.Value);

        Assert.False(resultado.Exitoso);
        Assert.Equal(1, await ctx.Productos.CountAsync());
    }

    [Fact]
    public async Task EliminarProductoAsync_ConPedidos_FallaYNoBorra()
    {
        var (ctx, service, categoria, marca) = CrearEscenarioBase();
        var creado = await service.CrearProductoAsync(FormularioValido(categoria, marca));
        var id = creado.Id!.Value;
        await service.ToggleActivoProductoAsync(id);
        var pedido = new Pedido { NumeroPedido = "P-1", UsuarioId = "u1" };
        pedido.Detalles.Add(new PedidoDetalle { ProductoId = id, NombreProducto = "Producto de prueba", Cantidad = 1, PrecioUnitario = 100_000m });
        ctx.Pedidos.Add(pedido);
        await ctx.SaveChangesAsync();

        var resultado = await service.EliminarProductoAsync(id);

        Assert.False(resultado.Exitoso);
        Assert.Contains("pedidos", resultado.MensajeError);
        Assert.Equal(1, await ctx.Productos.CountAsync());
    }

    [Fact]
    public async Task EliminarProductoAsync_Inexistente_Falla()
    {
        var (_, service, _, _) = CrearEscenarioBase();

        var resultado = await service.EliminarProductoAsync(999);

        Assert.False(resultado.Exitoso);
    }

    [Fact]
    public async Task ListarProductosAsync_ConFiltroStockBajo_SoloDevuelveLosQueEstanBajoElMinimo()
    {
        var (_, service, categoria, marca) = CrearEscenarioBase();
        var form1 = FormularioValido(categoria, marca, "SKU-BAJO");
        form1.StockDisponible = 1;
        form1.StockMinimo = 5;
        await service.CrearProductoAsync(form1);

        var form2 = FormularioValido(categoria, marca, "SKU-OK");
        form2.StockDisponible = 50;
        form2.StockMinimo = 5;
        await service.CrearProductoAsync(form2);

        var resultado = await service.ListarProductosAsync(soloStockBajo: true);

        Assert.Single(resultado);
        Assert.Equal("SKU-BAJO", resultado[0].SKU);
    }

    [Fact]
    public async Task CrearCategoriaAsync_ConSlugDuplicado_Falla()
    {
        var (_, service, _, _) = CrearEscenarioBase();
        await service.CrearCategoriaAsync(new CategoriaFormDto { Nombre = "Ropa", Slug = "ropa" });

        var resultado = await service.CrearCategoriaAsync(new CategoriaFormDto { Nombre = "Otra ropa", Slug = "ropa" });

        Assert.False(resultado.Exitoso);
    }

    [Fact]
    public async Task ActualizarCategoriaAsync_ConCategoriaPadreIgualASiMisma_Falla()
    {
        var (_, service, _, _) = CrearEscenarioBase();
        var creada = await service.CrearCategoriaAsync(new CategoriaFormDto { Nombre = "Ropa", Slug = "ropa" });

        var resultado = await service.ActualizarCategoriaAsync(new CategoriaFormDto
        {
            Id = creada.Id!.Value,
            Nombre = "Ropa",
            Slug = "ropa",
            CategoriaPadreId = creada.Id!.Value
        });

        Assert.False(resultado.Exitoso);
    }

    [Fact]
    public async Task CrearMarcaAsync_ConNombreDuplicado_Falla()
    {
        var (_, service, _, _) = CrearEscenarioBase();
        await service.CrearMarcaAsync(new MarcaFormDto { Nombre = "Nike" });

        var resultado = await service.CrearMarcaAsync(new MarcaFormDto { Nombre = "Nike" });

        Assert.False(resultado.Exitoso);
    }

    [Fact]
    public async Task ToggleActivaMarcaAsync_AlternaElEstado()
    {
        var (_, service, _, _) = CrearEscenarioBase();
        var creada = await service.CrearMarcaAsync(new MarcaFormDto { Nombre = "Nike" });

        await service.ToggleActivaMarcaAsync(creada.Id!.Value);
        var marcas = await service.ListarMarcasAsync();
        Assert.False(marcas.Single(m => m.Id == creada.Id).Activa);
    }
}
