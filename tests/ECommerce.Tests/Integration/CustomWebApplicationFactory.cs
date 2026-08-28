using ECommerce.Application.Interfaces;
using ECommerce.Infrastructure.Data;
using ECommerce.Tests.TestDoubles;
using ECommerce.Web.BackgroundServices;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ECommerce.Tests.Integration;

/// <summary>
/// Levanta la app real (Program.cs completo: Identity, roles, seed de catálogo, pipeline HTTP) para
/// probarla por HTTP como lo haría un navegador, sin depender de PostgreSQL ni de Docker: reemplaza
/// el DbContext por el proveedor InMemory (una base nueva y aislada por instancia de esta fábrica) y
/// las integraciones externas (Wompi, correo) por los test doubles que ya usan los tests de servicio.
/// </summary>
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = Guid.NewGuid().ToString();

    public PaymentGatewayFalso PaymentGateway { get; } = new();
    public EmailSenderFalso EmailSender { get; } = new();

    public CustomWebApplicationFactory()
    {
        // GetConnectionString("DefaultConnection") en Program.cs exige un valor no nulo antes de que
        // ConfigureServices reemplace el DbContext más abajo — el valor en sí nunca se usa para
        // conectar a nada real. Se pone por variable de entorno (en vez de ConfigureAppConfiguration)
        // para no depender del paquete Microsoft.Extensions.Configuration.Memory, que este proyecto
        // de tests no referencia.
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", "Host=localhost;Database=solo-para-pasar-la-validacion;Username=x;Password=x");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing" evita que Program.cs intente aplicar migraciones relacionales (no soportadas por
        // el proveedor InMemory) y le indica a la app que use EnsureCreatedAsync en su lugar.
        builder.UseEnvironment("Testing");

        builder.ConfigureServices(services =>
        {
            // No basta con quitar el descriptor de DbContextOptions<ApplicationDbContext>: desde
            // EF Core 7, AddDbContext registra las acciones de configuración (UseNpgsql, en este
            // caso) como una colección que se aplica completa al construir las opciones, así que la
            // configuración de Npgsql de Program.cs sigue aplicándose junto a la nuestra si no se
            // quita también. Se remueve todo lo que EF Core registró para ApplicationDbContext antes
            // de volver a registrarlo desde cero contra InMemory.
            var descriptoresDbContext = services
                .Where(d => d.ServiceType == typeof(ApplicationDbContext)
                         || (d.ServiceType.IsGenericType && d.ServiceType.GetGenericArguments().Contains(typeof(ApplicationDbContext))))
                .ToList();
            foreach (var descriptor in descriptoresDbContext)
                services.Remove(descriptor);

            services.AddDbContext<ApplicationDbContext>(options => options.UseInMemoryDatabase(_dbName));

            RemoverServicio<IPaymentGateway>(services);
            services.AddSingleton<IPaymentGateway>(PaymentGateway);

            RemoverServicio<IEmailSender>(services);
            services.AddSingleton<IEmailSender>(EmailSender);

            // El BackgroundService de liberación de reservas corre con un temporizador propio; en
            // los tests de integración se libera manualmente cuando un caso lo necesita (ver
            // helpers de Integration), no en segundo plano de forma no determinística.
            RemoverServicio<IHostedService>(services, sd => sd.ImplementationType == typeof(ReservaInventarioExpiracionService));
        });
    }

    private static void RemoverServicio<TServicio>(IServiceCollection services, Func<ServiceDescriptor, bool>? filtro = null)
    {
        var descriptores = services
            .Where(d => d.ServiceType == typeof(TServicio) && (filtro is null || filtro(d)))
            .ToList();
        foreach (var descriptor in descriptores)
            services.Remove(descriptor);
    }
}
