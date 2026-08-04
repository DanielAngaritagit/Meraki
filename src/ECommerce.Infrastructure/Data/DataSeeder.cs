using ECommerce.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Data;

/// <summary>Seed mínimo para verificar el modelo en Fase 0. El catálogo real se construye en Fase 1.</summary>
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

        var categoriaTecnologia = new Categoria { Nombre = "Tecnología", Slug = "tecnologia" };
        var categoriaHogar = new Categoria { Nombre = "Hogar", Slug = "hogar" };
        context.Categorias.AddRange(categoriaTecnologia, categoriaHogar);

        var marcaGenerica = new Marca { Nombre = "Genérica" };
        context.Marcas.Add(marcaGenerica);

        await context.SaveChangesAsync();

        context.Productos.AddRange(
            new Producto
            {
                SKU = "TEC-0001",
                Nombre = "Audífonos inalámbricos",
                Descripcion = "Audífonos bluetooth con cancelación de ruido.",
                PrecioBase = 150000m,
                PorcentajeIVA = 19m,
                CategoriaId = categoriaTecnologia.Id,
                MarcaId = marcaGenerica.Id,
                StockDisponible = 40,
                StockMinimo = 5
            },
            new Producto
            {
                SKU = "TEC-0002",
                Nombre = "Cargador USB-C 30W",
                Descripcion = "Cargador rápido compatible con la mayoría de dispositivos.",
                PrecioBase = 45000m,
                PorcentajeIVA = 19m,
                CategoriaId = categoriaTecnologia.Id,
                MarcaId = marcaGenerica.Id,
                StockDisponible = 100,
                StockMinimo = 10
            },
            new Producto
            {
                SKU = "HOG-0001",
                Nombre = "Set de vajilla 16 piezas",
                Descripcion = "Vajilla de cerámica para 4 personas.",
                PrecioBase = 220000m,
                PorcentajeIVA = 19m,
                CategoriaId = categoriaHogar.Id,
                MarcaId = marcaGenerica.Id,
                StockDisponible = 15,
                StockMinimo = 3
            },
            new Producto
            {
                SKU = "HOG-0002",
                Nombre = "Lámpara de mesa LED",
                Descripcion = "Lámpara regulable con luz cálida y fría.",
                PrecioBase = 89000m,
                PorcentajeIVA = 19m,
                CategoriaId = categoriaHogar.Id,
                MarcaId = marcaGenerica.Id,
                StockDisponible = 3,
                StockMinimo = 5
            }
        );

        await context.SaveChangesAsync();
    }
}
