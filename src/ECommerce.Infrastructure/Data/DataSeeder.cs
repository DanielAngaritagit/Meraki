using ECommerce.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Data;

/// <summary>Seed del catálogo real de Deliany (comida rápida) — se ejecuta una sola vez, si "Categorias" ya tiene datos no hace nada.</summary>
public static class DataSeeder
{
    public const string AdminEmail = "admin@ecommerce.local";
    public const string AdminPasswordPorDefecto = "Admin123!";

    /// <summary>
    /// Crea el rol Admin y una cuenta admin de desarrollo si todavía no existen. Es una cuenta de
    /// arranque, no una credencial de infraestructura — se documenta en el README para cambiarla
    /// antes de cualquier despliegue real.
    /// </summary>
    public static async Task SeedRolesYAdminAsync(RoleManager<IdentityRole> roleManager, UserManager<ApplicationUser> userManager)
    {
        if (!await roleManager.RoleExistsAsync("Admin"))
            await roleManager.CreateAsync(new IdentityRole("Admin"));

        var admin = await userManager.FindByEmailAsync(AdminEmail);
        if (admin is null)
        {
            admin = new ApplicationUser
            {
                UserName = AdminEmail,
                Email = AdminEmail,
                EmailConfirmed = true,
                Nombres = "Administrador",
                Apellidos = "Del Sitio"
            };
            await userManager.CreateAsync(admin, AdminPasswordPorDefecto);
        }

        if (!await userManager.IsInRoleAsync(admin, "Admin"))
            await userManager.AddToRoleAsync(admin, "Admin");
    }

    public static async Task SeedAsync(ApplicationDbContext context)
    {
        if (await context.Categorias.AnyAsync()) return;

        var categoriaHamburguesas = new Categoria { Nombre = "Hamburguesas", Slug = "hamburguesas" };
        var categoriaPerros = new Categoria { Nombre = "Perros", Slug = "perros" };
        var categoriaPapaslocas = new Categoria { Nombre = "Papaslocas", Slug = "papaslocas" };
        var categoriaSalchis = new Categoria { Nombre = "Salchis", Slug = "salchis" };
        var categoriaOtros = new Categoria { Nombre = "Otros", Slug = "otros" };
        var categoriaDesgranados = new Categoria { Nombre = "Desgranados", Slug = "desgranados" };
        context.Categorias.AddRange(categoriaHamburguesas, categoriaPerros, categoriaPapaslocas, categoriaSalchis, categoriaOtros, categoriaDesgranados);

        var marcaDeliany = new Marca { Nombre = "Deliany" };
        context.Marcas.Add(marcaDeliany);

        await context.SaveChangesAsync();

        // Precios de la carta = precio final que paga el cliente (0% IVA, sin recargo adicional).
        Producto Item(string sku, string nombre, string descripcion, decimal precio, Categoria categoria) => new()
        {
            SKU = sku,
            Nombre = nombre,
            Descripcion = descripcion,
            PrecioBase = precio,
            PorcentajeIVA = 0m,
            CategoriaId = categoria.Id,
            MarcaId = marcaDeliany.Id,
            StockDisponible = 100,
            StockMinimo = 10
        };

        context.Productos.AddRange(
            // Hamburguesas
            Item("HAM-0001", "Clásica", "Pan casero, medallón de carne, cebolla grillete, queso, tomate, lechuga y salsas (tártara y mostaza).", 17000m, categoriaHamburguesas),
            Item("HAM-0002", "Doble Carne", "Pan casero, doble medallón de carne, chorizo, cebolla grillete, queso, tomate, lechuga y salsas (tártara y mostaza).", 23000m, categoriaHamburguesas),
            Item("HAM-0003", "Especial de la Casa", "Pan casero, medallón de carne, pollo desmechado en salsa de la casa, tocineta, cebolla grillete, queso, tomate, lechuga y salsas (tártara y mostaza).", 25000m, categoriaHamburguesas),
            Item("HAM-0004", "Maxi Burger", "Pan casero, doble medallón de carne, pollo desmechado en salsa de la casa, tocineta, chorizo, cebolla grillete, queso cheddar, tomate, lechuga y salsas (tártara y mostaza).", 30000m, categoriaHamburguesas),
            Item("HAM-0005", "Angus Deliany", "Pan casero, 150 g de carne Angus certificada, tocineta, cebolla grillete, queso, tomate, lechuga y salsas (tártara y mostaza).", 35000m, categoriaHamburguesas),
            Item("HAM-0006", "La Arriera", "Pan casero, un medallón de carne, carne desmechada, maíz, chorizo, maduro, cebolla grillete, queso, tomate, lechuga y salsas.", 27000m, categoriaHamburguesas),

            // Perros
            Item("PER-0001", "Tradicional", "Pan casero, salchicha Zenú, papa ripio, queso semisalado y salsas (tártara y tomate).", 14000m, categoriaPerros),
            Item("PER-0002", "Especial", "Pan casero, salchicha americana, pollo desmechado en salsa de la casa, papa ripio, queso doble crema y salsas (tártara y tomate).", 20000m, categoriaPerros),
            Item("PER-0003", "Choriperro", "Pan casero, chorizo, tocineta, papa ripio, queso doble crema y salsas (tártara y tomate).", 20000m, categoriaPerros),
            Item("PER-0004", "El Salvaje", "Pan casero, salchicha americana, cabano, pollo en salsa de la casa, carne desmechada, tocineta, papa ripio, queso doble crema y salsas (tártara y tomate).", 25000m, categoriaPerros),

            // Papaslocas
            Item("PAP-0001", "Tradicional", "Carne de res, pechuga, salchicha Zenú, papa francesa, maíz, tomate, lechuga, queso crema y salsas (tártara y tomate).", 28000m, categoriaPapaslocas),
            Item("PAP-0002", "La Llanera", "Carne desmechada en salsa, chorizo, maduro, papa francesa, maíz, queso doble crema y salsas (tártara y tomate).", 28000m, categoriaPapaslocas),
            Item("PAP-0003", "La Favorita", "Pechuga en salsa de la casa, cabano, tocineta, papa francesa, maíz, queso doble crema y salsas (tártara y tomate).", 28000m, categoriaPapaslocas),
            Item("PAP-0004", "De la Casa", "Carne de res, pechuga, salchicha Zenú, chicharrón, costilla BBQ, papa francesa, maíz, queso doble crema y salsas (tártara y tomate).", 35000m, categoriaPapaslocas),
            Item("PAP-0005", "Tradicional Junior Personal", "Carne de res, pechuga, salchicha Zenú, papa francesa, maíz, tomate, lechuga, queso doble crema y salsas (tártara y tomate).", 23000m, categoriaPapaslocas),

            // Salchis
            Item("SAL-0001", "Salchipapa", "Salchicha Zenú, papa francesa, queso semisalado y salsas (tártara y tomate).", 16000m, categoriaSalchis),
            Item("SAL-0002", "Choripapa", "Chorizo, papa francesa, queso semisalado y salsas (tártara y tomate).", 18000m, categoriaSalchis),
            Item("SAL-0003", "Salchiespecial", "Chorizo, salchicha Zenú, butifarra, papa francesa, lechuga, queso fundido y salsas (tártara, piña y tomate).", 22000m, categoriaSalchis),

            // Otros
            Item("OTR-0001", "Pechuga", "Pechuga, papa francesa, ensalada y salsas.", 24000m, categoriaOtros),
            Item("OTR-0002", "Chatas", "Chatas, papa francesa, ensalada y salsas.", 25000m, categoriaOtros),

            // Desgranados
            Item("DES-0001", "Desgranado de Pollo", "Pollo desmechado, queso fundido, maíz y tocineta.", 23000m, categoriaDesgranados),
            Item("DES-0002", "Desgranado de Pollo con Papas", "Pollo desmechado, queso fundido, maíz y tocineta, con papas.", 25000m, categoriaDesgranados),
            Item("DES-0003", "Desgranado Mixto", "Pechuga, carne, queso fundido, maíz y tocineta.", 25000m, categoriaDesgranados),
            Item("DES-0004", "Desgranado Mixto con Papas", "Pechuga, carne, queso fundido, maíz y tocineta, con papas.", 27000m, categoriaDesgranados)
        );

        await context.SaveChangesAsync();
    }
}
