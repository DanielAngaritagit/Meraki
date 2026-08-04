# E-Commerce B2C (Colombia 2026)

E-commerce B2C construido con ASP.NET Core (.NET 10) + EF Core + PostgreSQL, siguiendo el patrón por capas Repository/Service. Ver `docs/` (a agregar) y el historial de commits para el contexto de cumplimiento normativo (Ley 1480 de 2011, estructura preliminar DIAN).

## Importante: esto NO corre bajo Apache

Aunque el proyecto vive dentro de `htdocs`, **Apache no ejecuta aplicaciones ASP.NET Core**. ASP.NET Core corre sobre su propio servidor (Kestrel). Para producción real se necesitaría IIS con el ASP.NET Core Module, o Kestrel detrás de un reverse proxy — no Apache.

## Estructura

```
src/
  ECommerce.Domain/          entidades y enums, sin dependencias externas
  ECommerce.Infrastructure/  DbContext (EF Core + PostgreSQL), Migrations, Repositories
  ECommerce.Application/     interfaces de repos (patrón Repository/Unit of Work), Services (fases siguientes)
  ECommerce.Web/             ASP.NET Core MVC, Razor Views + Bootstrap 5
tests/
  ECommerce.Tests/           xUnit
```

## Requisitos

- .NET 10 SDK
- PostgreSQL (local, puerto 5432)

## Configuración local

La cadena de conexión NO está en `appsettings.json` — se gestiona con `dotnet user-secrets` para no exponer credenciales en el repo:

```bash
cd src/ECommerce.Web
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=127.0.0.1;Port=5432;Database=ecommerceb2c;Username=ecommerce_app;Password=<tu-password>"
```

## Correr en local

```bash
dotnet build
dotnet run --project src/ECommerce.Web
```

Al iniciar, la app aplica migraciones pendientes automáticamente (`Database.MigrateAsync`) y carga un seed data mínimo de catálogo si la base está vacía.

## Cuenta admin por defecto

El seed crea el rol `Admin` y una cuenta de desarrollo si no existen:

- Email: `admin@ecommerce.local`
- Password: `Admin123!`

⚠️ **Es una cuenta de arranque para desarrollo, no una credencial de infraestructura.** Cámbiala (o elimina la cuenta y crea una nueva) antes de cualquier despliegue real. El panel de administración está en `/Admin/Productos`, `/Admin/Categorias` y `/Admin/Marcas`, protegido por `[Authorize(Roles = "Admin")]`.

## Migraciones EF Core

```bash
dotnet ef migrations add NombreMigracion --project src/ECommerce.Infrastructure --startup-project src/ECommerce.Web -o Data/Migrations
dotnet ef database update --project src/ECommerce.Infrastructure --startup-project src/ECommerce.Web
```

## Estado del proyecto

**Fase 0 completada**: arquitectura, modelos EF Core (catálogo, carrito, pedidos, inventario con reserva temporal, factura/documento equivalente DIAN preliminar, derecho de retracto), Identity, migración inicial aplicada.

Fases siguientes (catálogo/búsqueda, carrito con AJAX, checkout/inventario/pedidos, dashboard de ventas) se abordan en sesiones posteriores — ver plan del proyecto.
