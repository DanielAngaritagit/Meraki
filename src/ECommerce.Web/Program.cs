using ECommerce.Application.Interfaces;
using ECommerce.Application.Services;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Email;
using ECommerce.Infrastructure.Payments;
using ECommerce.Infrastructure.Repositories;
using ECommerce.Web.BackgroundServices;
using ECommerce.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("No se encontró la cadena de conexión 'DefaultConnection'. Configúrala con 'dotnet user-secrets' en desarrollo.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false;
        options.Password.RequiredLength = 8;
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders()
    .AddClaimsPrincipalFactory<ApplicationUserClaimsPrincipalFactory>();

// Login con Google/Microsoft: cada proveedor se activa solo si tiene ClientId Y ClientSecret configurados
// (con uno solo, el handler falla al validar sus opciones y tumba TODAS las páginas con 500).
var autenticacion = builder.Services.AddAuthentication();
if (!string.IsNullOrEmpty(builder.Configuration["Authentication:Google:ClientId"]) && !string.IsNullOrEmpty(builder.Configuration["Authentication:Google:ClientSecret"]))
{
    autenticacion.AddGoogle(options =>
    {
        options.ClientId = builder.Configuration["Authentication:Google:ClientId"]!;
        options.ClientSecret = builder.Configuration["Authentication:Google:ClientSecret"]!;
    });
}
if (!string.IsNullOrEmpty(builder.Configuration["Authentication:Microsoft:ClientId"]) && !string.IsNullOrEmpty(builder.Configuration["Authentication:Microsoft:ClientSecret"]))
{
    autenticacion.AddMicrosoftAccount(options =>
    {
        options.ClientId = builder.Configuration["Authentication:Microsoft:ClientId"]!;
        options.ClientSecret = builder.Configuration["Authentication:Microsoft:ClientSecret"]!;
        // Solo cuentas personales (Outlook/Hotmail/Live): ahí el correo ES la cuenta y Microsoft lo verificó.
        // Con el endpoint "common" una cuenta corporativa de Entra puede traer un correo que su admin escribió
        // a mano (ataque "nOAuth") y terminaríamos entregándole la cuenta de otra persona con ese correo.
        options.AuthorizationEndpoint = "https://login.microsoftonline.com/consumers/oauth2/v2.0/authorize";
        options.TokenEndpoint = "https://login.microsoftonline.com/consumers/oauth2/v2.0/token";
    });
}

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Cuenta/Login";
    options.AccessDeniedPath = "/Cuenta/Login";
});

builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped<IProductoService, ProductoService>();
builder.Services.AddScoped<ICarritoService, CarritoService>();
builder.Services.AddScoped<IAdminCatalogoService, AdminCatalogoService>();
builder.Services.AddScoped<IAdminDashboardService, AdminDashboardService>();
builder.Services.AddScoped<IInventarioService, InventarioService>();
builder.Services.AddScoped<IPedidoService, PedidoService>();
builder.Services.AddScoped<IFacturaService, FacturaService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IRetractoService, RetractoService>();
builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
builder.Services.AddScoped<IResenaService, ResenaService>();
builder.Services.AddHostedService<ReservaInventarioExpiracionService>();

builder.Services.AddHttpClient<IPaymentGateway, WompiPaymentGateway>();

builder.Services.AddHttpClient();
builder.Services.AddScoped<ImagenProductoImportService>();

builder.Services.Configure<AnthropicSettings>(builder.Configuration.GetSection("Anthropic"));
builder.Services.AddScoped<ChatAssistantService>();

// Los fetch() de carrito.js mandan el token en este header (no hay <form> de por medio en esas
// llamadas), en vez del campo oculto que usa el binding por defecto.
builder.Services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");

// Limita el chat a la IA para que un mismo cliente no pueda saturar la API de Anthropic
// (y su costo) ni usar el endpoint como vector de denegación de servicio.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("chat", httpContext =>
    {
        var clave = httpContext.User.Identity?.IsAuthenticated == true
            ? httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "anonimo"
            : httpContext.Connection.RemoteIpAddress?.ToString() ?? "desconocido";

        return RateLimitPartition.GetFixedWindowLimiter(clave, _ => new FixedWindowRateLimiterOptions
        {
            Window = TimeSpan.FromMinutes(1),
            PermitLimit = 10,
            QueueLimit = 0,
        });
    });
});

var app = builder.Build();

// Aplica migraciones pendientes y carga el seed data mínimo al iniciar (solo Fase 0 / desarrollo).
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    // En "Testing" el WebApplicationFactory de los tests de integración registra el DbContext sobre
    // el proveedor InMemory, que no soporta migraciones relacionales — se crea el esquema directo
    // del modelo en su lugar. Fuera de "Testing" (Development/Production) el flujo real sigue igual.
    if (app.Environment.IsEnvironment("Testing"))
        await db.Database.EnsureCreatedAsync();
    else
        await db.Database.MigrateAsync();

    await DataSeeder.SeedAsync(db);

    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    await DataSeeder.SeedRolesYAdminAsync(roleManager, userManager);

    // Una sola vez: pasa a la base las fotos que la versión anterior guardaba en disco (en Render ese
    // disco ya se borró, así que allá no encuentra nada y no hace nada).
    var imagenes = scope.ServiceProvider.GetRequiredService<ImagenProductoImportService>();
    var migradas = await imagenes.MigrarImagenesDeDiscoAsync();
    if (migradas > 0) app.Logger.LogInformation("Se migraron {Cantidad} fotos de producto del disco a la base de datos.", migradas);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

// MapStaticAssets() (abajo) sirve archivos a partir de un manifest generado en build/publish, así
// que no cubre archivos escritos en wwwroot en tiempo de ejecución (ej. imágenes de producto
// importadas desde Google). UseStaticFiles() sí sirve cualquier archivo presente en disco.
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Catalogo}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();

// Marcador requerido por WebApplicationFactory<Program> para los tests de integración —
// con top-level statements la clase Program es interna por defecto y no es accesible desde fuera.
public partial class Program { }
