using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ECommerce.Tests.Integration;

namespace ECommerce.Tests;

/// <summary>
/// Casos de caja gris de Alta prioridad sobre control de acceso por rol (CG-001, CG-002) y
/// antiforgery/CSRF (CG-004, CG-005) — todo por HTTP contra la app real.
/// </summary>
public class AccesoYSeguridadTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AccesoYSeguridadTests(CustomWebApplicationFactory factory) => _factory = factory;

    // CG-001: un cliente autenticado sin rol Admin no puede entrar al panel admin.
    [Fact]
    public async Task ClienteAutenticadoSinRolAdmin_AlEntrarAAdmin_EsRedirigidoSinVerElPanel()
    {
        var (client, _, _) = await _factory.ClienteRegistradoAsync("no-admin");

        var respuesta = await client.GetAsync("/Admin/Productos");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Contains("/Cuenta/Login", respuesta.Headers.Location!.ToString());
    }

    // CG-002: un visitante anónimo tampoco puede entrar al panel admin.
    [Fact]
    public async Task Anonimo_AlEntrarAAdmin_EsRedirigidoALogin()
    {
        var client = _factory.ClienteSinRedireccionAutomatica();

        var respuesta = await client.GetAsync("/Admin/Productos");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Contains("/Cuenta/Login", respuesta.Headers.Location!.ToString());
    }

    // Control positivo de CG-001/CG-002: el admin sembrado por DataSeeder sí entra.
    [Fact]
    public async Task Admin_AlEntrarAAdmin_VeElPanel()
    {
        var client = await _factory.ClienteAdminAsync();

        var respuesta = await client.GetAsync("/Admin/Productos");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    // CG-004: un POST sin el campo __RequestVerificationToken debe rechazarse, aunque la cookie
    // antiforgery de la sesión sí exista (se obtiene visitando la página del formulario primero).
    [Fact]
    public async Task Login_PostSinCampoAntiForgery_EsRechazado()
    {
        var client = _factory.ClienteSinRedireccionAutomatica();
        await client.GetAsync("/Cuenta/Login"); // ida previa: deja la cookie antiforgery puesta

        var formSinToken = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "quien-sea@test.local",
            ["Password"] = "loquesea"
        });

        var respuesta = await client.PostAsync("/Cuenta/Login", formSinToken);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    // CG-005: las llamadas fetch() del carrito mandan el token por el header X-CSRF-TOKEN
    // (Program.cs configura ese HeaderName) en vez del campo oculto de un <form>. Sin ese header,
    // [AutoValidateAntiforgeryToken] en CarritoController debe rechazar la petición.
    [Fact]
    public async Task Carrito_Agregar_SinHeaderXCsrfToken_EsRechazado()
    {
        var (client, _, _) = await _factory.ClienteRegistradoAsync("carrito-sin-csrf");

        using var contenido = new StringContent("{\"ProductoId\":1,\"Cantidad\":1}", Encoding.UTF8);
        contenido.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        var respuesta = await client.PostAsync("/Carrito/Agregar", contenido);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }
}
