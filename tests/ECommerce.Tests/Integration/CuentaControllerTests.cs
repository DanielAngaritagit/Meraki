using System.Net;
using ECommerce.Tests.Integration;

namespace ECommerce.Tests;

/// <summary>
/// Casos de caja negra de Alta prioridad para /Cuenta (CN-001, CN-002, CN-005, CN-006, CN-009) y el
/// caso de caja gris del open-redirect en el login (CG-006). Prueban la app real por HTTP, con el
/// formulario de verdad (incluyendo el token antiforgery), no llamando al Service directamente.
/// </summary>
public class CuentaControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public CuentaControllerTests(CustomWebApplicationFactory factory) => _factory = factory;

    // CN-001: registro con datos válidos crea la cuenta, inicia sesión automáticamente y redirige.
    [Fact]
    public async Task Registro_ConDatosValidos_CreaLaCuentaYDejaSesionIniciada()
    {
        var client = _factory.ClienteSinRedireccionAutomatica();
        var email = $"registro-ok-{Guid.NewGuid():N}@test.local";

        var respuesta = await client.RegistrarseAsync("Ana", "Pérez", email, "Password123!");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);

        // La sesión ya quedó iniciada por el registro — una ruta [Authorize] debe responder 200, no redirigir a login.
        var contador = await client.GetAsync("/Carrito/Contador");
        Assert.Equal(HttpStatusCode.OK, contador.StatusCode);
    }

    // CN-002: no debe poder registrarse dos veces la misma cuenta (RequireUniqueEmail=true en Program.cs).
    [Fact]
    public async Task Registro_ConEmailYaRegistrado_NoCreaDuplicadoYRedisplayaElFormulario()
    {
        var (_, email, password) = await _factory.ClienteRegistradoAsync("duplicado");

        var segundoIntento = _factory.ClienteSinRedireccionAutomatica();
        var respuesta = await segundoIntento.RegistrarseAsync("Otro", "Usuario", email, password);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode); // redisplaya el formulario con el error, no redirige
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Redirect", respuesta.StatusCode.ToString());
        Assert.Contains("form", cuerpo, StringComparison.OrdinalIgnoreCase);
    }

    // CN-005: login con credenciales correctas.
    [Fact]
    public async Task Login_ConCredencialesCorrectas_IniciaSesionYRedirige()
    {
        var (_, email, password) = await _factory.ClienteRegistradoAsync("login-ok");

        var clienteNuevo = _factory.ClienteSinRedireccionAutomatica();
        var respuesta = await clienteNuevo.LoginAsync(email, password);

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);

        var contador = await clienteNuevo.GetAsync("/Carrito/Contador");
        Assert.Equal(HttpStatusCode.OK, contador.StatusCode);
    }

    // CN-006 (corregido en 8f9003a): PasswordSignInAsync(..., lockoutOnFailure: true). Con los valores
    // por defecto de Identity (5 intentos, 5 minutos), tras 10 intentos fallidos la cuenta queda bloqueada:
    // ni siquiera la password correcta inicia sesión, y se muestra el aviso de bloqueo.
    [Fact]
    public async Task Login_DiezIntentosConPasswordIncorrecta_BloqueaLaCuenta()
    {
        var (_, email, password) = await _factory.ClienteRegistradoAsync("con-lockout");
        var client = _factory.ClienteSinRedireccionAutomatica();

        for (var intento = 1; intento <= 10; intento++)
        {
            var fallido = await client.LoginAsync(email, "PasswordIncorrecta!");
            Assert.Equal(HttpStatusCode.OK, fallido.StatusCode); // redisplaya el form con error
        }

        var conPasswordCorrecta = await client.LoginAsync(email, password);
        Assert.Equal(HttpStatusCode.OK, conPasswordCorrecta.StatusCode); // no redirige: sigue bloqueada
        var cuerpo = await conPasswordCorrecta.Content.ReadAsStringAsync();
        Assert.Contains("bloqueada", cuerpo, StringComparison.OrdinalIgnoreCase);
    }

    // CN-009 (hallazgo): no existe ningún flujo de recuperación de contraseña en CuentaController.
    // Este test es un "tripwire": si algún día se agrega la funcionalidad bajo uno de estos nombres,
    // el test empieza a fallar y hay que actualizarlo — hasta entonces documenta la ausencia.
    [Theory]
    [InlineData("/Cuenta/OlvidoPassword")]
    [InlineData("/Cuenta/OlvideMiContrasena")]
    [InlineData("/Cuenta/RecuperarPassword")]
    [InlineData("/Cuenta/ForgotPassword")]
    public async Task NoExisteNingunFlujoDeRecuperacionDeContrasena(string rutaCandidata)
    {
        var client = _factory.ClienteSinRedireccionAutomatica();
        var respuesta = await client.GetAsync(rutaCandidata);

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    // CN-003: password menor a 8 caracteres — StringLength(MinimumLength=8) en RegistroViewModel.
    [Fact]
    public async Task Registro_ConPasswordMenorA8Caracteres_EsRechazado()
    {
        var client = _factory.ClienteSinRedireccionAutomatica();
        var email = $"password-corta-{Guid.NewGuid():N}@test.local";

        var respuesta = await client.RegistrarseAsync("Ana", "Pérez", email, "abc123");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode); // redisplaya el form, no redirige
    }

    // CN-004: confirmar contraseña distinta — [Compare(nameof(Password))] en RegistroViewModel.
    [Fact]
    public async Task Registro_ConConfirmarPasswordDistinto_EsRechazado()
    {
        var client = _factory.ClienteSinRedireccionAutomatica();
        var email = $"password-no-coincide-{Guid.NewGuid():N}@test.local";

        var respuesta = await client.RegistrarseAsync("Ana", "Pérez", email, "Password123!", confirmarPassword: "OtraPassword456!");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    // CN-007: login con un email que nunca se registró — mensaje genérico, no debe revelar que el email no existe.
    [Fact]
    public async Task Login_ConEmailNoRegistrado_EsRechazadoConMensajeGenerico()
    {
        var client = _factory.ClienteSinRedireccionAutomatica();

        var respuesta = await client.LoginAsync($"nunca-existio-{Guid.NewGuid():N}@test.local", "CualquierPassword123!");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.Contains("incorrectos", cuerpo, StringComparison.OrdinalIgnoreCase); // el mismo mensaje que password errónea, no dice "no existe"
    }

    // CN-008: tras Logout, una ruta [Authorize] vuelve a exigir login.
    [Fact]
    public async Task Logout_InvalidaLaSesion_RutaAutorizadaVuelveARedirigirALogin()
    {
        var (cliente, _, _) = await _factory.ClienteRegistradoAsync("logout");

        var antesDeLogout = await cliente.GetAsync("/Carrito/Contador");
        Assert.Equal(HttpStatusCode.OK, antesDeLogout.StatusCode);

        var logout = await cliente.EnviarFormularioConHeaderCsrfAsync("/Cuenta/Logout", []);
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);

        var despuesDeLogout = await cliente.GetAsync("/Carrito/Contador");
        Assert.Equal(HttpStatusCode.Redirect, despuesDeLogout.StatusCode);
        Assert.Contains("/Cuenta/Login", despuesDeLogout.Headers.Location!.ToString());
    }

    // CG-006: returnUrl externo en el login — Url.IsLocalUrl debe evitar el open-redirect.
    [Fact]
    public async Task Login_ConReturnUrlExterno_NoRedirigeFueraDelSitio()
    {
        var (_, email, password) = await _factory.ClienteRegistradoAsync("open-redirect");

        var clienteNuevo = _factory.ClienteSinRedireccionAutomatica();
        var respuesta = await clienteNuevo.LoginAsync(email, password, returnUrl: "https://sitio-externo-malicioso.example.com/robar-sesion");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        var destino = respuesta.Headers.Location;
        Assert.NotNull(destino);
        Assert.False(destino!.IsAbsoluteUri && destino.Host == "sitio-externo-malicioso.example.com",
            $"El login redirigió a una URL externa: {destino}");
    }

    // Volver del retorno de Google/Microsoft sin una sesión externa válida (URL abierta a mano, cookie
    // vencida o forjada) no debe iniciar sesión: solo redisplaya el login con el error.
    [Fact]
    public async Task LoginExternoRetorno_SinSesionExterna_NoIniciaSesion()
    {
        var client = _factory.ClienteSinRedireccionAutomatica();

        var respuesta = await client.GetAsync("/Cuenta/LoginExternoRetorno");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var contador = await client.GetAsync("/Carrito/Contador");
        Assert.NotEqual(HttpStatusCode.OK, contador.StatusCode);
    }
}
