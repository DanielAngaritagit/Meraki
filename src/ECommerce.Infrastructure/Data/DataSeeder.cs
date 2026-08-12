using ECommerce.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Data;

/// <summary>Seed del catálogo real de Meraki Shop (ropa multimarca) — se ejecuta una sola vez, si "Categorias" ya tiene datos no hace nada.</summary>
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

        var categoriaGorras = new Categoria { Nombre = "Gorras", Slug = "gorras" };
        var categoriaCamisetas = new Categoria { Nombre = "Camisetas", Slug = "camisetas" };
        var categoriaBermudas = new Categoria { Nombre = "Bermudas", Slug = "bermudas" };
        var categoriaTenis = new Categoria { Nombre = "Tenis", Slug = "tenis" };
        context.Categorias.AddRange(categoriaGorras, categoriaCamisetas, categoriaBermudas, categoriaTenis);

        // Meraki Shop es "Ropa Multimarca" — cada producto lleva la marca real que revende, no una sola marca propia.
        var marcas = new[] { "Nike", "Adidas", "Hugo Boss", "Off-White", "Hollywood", "Clemson", "Mastery", "Boston", "Chicago", "McQueen", "Meraki Shop" }
            .ToDictionary(n => n, n => new Marca { Nombre = n });
        context.Marcas.AddRange(marcas.Values);

        await context.SaveChangesAsync();

        // Precios de referencia dados por el cliente (gorras ~50.000, camisetas ~60.000, tenis ~200.000),
        // variados por artículo. 0% IVA: emprendimiento pequeño, no responsable de IVA todavía.
        Producto Item(string sku, string nombre, string descripcion, decimal precio, Categoria categoria, string marca) => new()
        {
            SKU = sku,
            Nombre = nombre,
            Descripcion = descripcion,
            PrecioBase = precio,
            PorcentajeIVA = 0m,
            CategoriaId = categoria.Id,
            MarcaId = marcas[marca].Id,
            StockDisponible = 20,
            StockMinimo = 3
        };

        context.Productos.AddRange(
            // Gorras
            Item("GOR-0001", "Gorra Clemson", "Gorra bordada estilo Clemson, ajuste snapback.", 50000m, categoriaGorras, "Clemson"),
            Item("GOR-0002", "Gorra Mastery", "Gorra bordada Mastery, ajuste snapback.", 48000m, categoriaGorras, "Mastery"),
            Item("GOR-0003", "Gorra M Snapback", "Gorra con logo M bordado, ajuste snapback.", 50000m, categoriaGorras, "Meraki Shop"),
            Item("GOR-0004", "Gorra Boston", "Gorra bordada estilo Boston, ajuste snapback.", 45000m, categoriaGorras, "Boston"),
            Item("GOR-0005", "Gorra Chicago", "Gorra bordada estilo Chicago, ajuste snapback.", 48000m, categoriaGorras, "Chicago"),
            Item("GOR-0006", "Gorra Nike Snapback", "Gorra Nike, ajuste snapback.", 52000m, categoriaGorras, "Nike"),

            // Camisetas
            Item("CAM-0001", "Camiseta Hugo Boss", "Camiseta oversize con estampado Hugo Boss.", 60000m, categoriaCamisetas, "Hugo Boss"),
            Item("CAM-0002", "Camiseta Hollywood", "Camiseta negra con estampado Hollywood.", 58000m, categoriaCamisetas, "Hollywood"),
            Item("CAM-0003", "Camiseta Off-White", "Camiseta blanca estilo Off-White.", 65000m, categoriaCamisetas, "Off-White"),
            Item("CAM-0004", "Camiseta Gráfica Rosada", "Camiseta rosada con estampado gráfico.", 55000m, categoriaCamisetas, "Meraki Shop"),
            Item("CAM-0005", "Camiseta Gráfica Negra", "Camiseta negra con estampado gráfico.", 58000m, categoriaCamisetas, "Meraki Shop"),
            Item("CAM-0006", "Camiseta MRKI Oversize", "Camiseta oversize línea propia Meraki Shop.", 60000m, categoriaCamisetas, "Meraki Shop"),

            // Bermudas
            Item("BER-0001", "Bermuda Urbana Negra", "Bermuda urbana negra, corte cómodo.", 55000m, categoriaBermudas, "Meraki Shop"),
            Item("BER-0002", "Bermuda Cargo", "Bermuda cargo con bolsillos laterales.", 58000m, categoriaBermudas, "Meraki Shop"),

            // Tenis
            Item("TEN-0001", "Tenis Nike Air Force 1", "Tenis blancos con suela gum, estilo Air Force 1.", 200000m, categoriaTenis, "Nike"),
            Item("TEN-0002", "Tenis Nike Shox", "Tenis estilo Shox, azul y rosado.", 210000m, categoriaTenis, "Nike"),
            Item("TEN-0003", "Tenis Nike Air Max", "Tenis estilo Air Max, verde azulado.", 195000m, categoriaTenis, "Nike"),
            Item("TEN-0004", "Tenis McQueen", "Tenis chunky estilo McQueen, negro.", 220000m, categoriaTenis, "McQueen"),
            Item("TEN-0005", "Tenis Boost", "Tenis con suela Boost, negro.", 190000m, categoriaTenis, "Adidas")
        );

        await context.SaveChangesAsync();
    }
}
