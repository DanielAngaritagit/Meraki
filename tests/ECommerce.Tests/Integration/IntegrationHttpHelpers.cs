using System.Text.RegularExpressions;
using ECommerce.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ECommerce.Tests.Integration;

/// <summary>
/// Helpers para probar la app por HTTP como lo haría un navegador real: pasar por el formulario de
/// login/registro de verdad (incluyendo su token antiforgery), en vez de forjar una cookie de sesión
/// a mano. Los tests de caja negra/gris de este proyecto están armados sobre estos helpers.
/// </summary>
public static class IntegrationHttpHelpers
{
    public static HttpClient ClienteSinRedireccionAutomatica(this WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    /// <summary>Extrae el value del input __RequestVerificationToken de una página renderizada por el servidor.</summary>
    public static string ExtraerAntiForgeryToken(string html)
    {
        var input = Regex.Match(html, @"<input[^>]*name=""__RequestVerificationToken""[^>]*>", RegexOptions.IgnoreCase);
        if (!input.Success)
            throw new InvalidOperationException("No se encontró el campo __RequestVerificationToken en la página. ¿La ruta requiere sesión, o cambió el formulario?");

        var value = Regex.Match(input.Value, @"value=""([^""]+)""", RegexOptions.IgnoreCase);
        if (!value.Success)
            throw new InvalidOperationException("El campo __RequestVerificationToken no tiene atributo value.");

        return value.Groups[1].Value;
    }

    public static async Task<string> ObtenerAntiForgeryTokenAsync(this HttpClient client, string url)
    {
        var html = await client.GetStringAsync(url);
        return ExtraerAntiForgeryToken(html);
    }

    public static Task<HttpResponseMessage> RegistrarseAsync(
        this HttpClient client, string nombres, string apellidos, string email, string password, string? confirmarPassword = null, string? returnUrl = null) =>
        EnviarFormularioConTokenAsync(client, "/Cuenta/Registro", new Dictionary<string, string>
        {
            ["Nombres"] = nombres,
            ["Apellidos"] = apellidos,
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmarPassword"] = confirmarPassword ?? password,
            ["ReturnUrl"] = returnUrl ?? string.Empty
        });

    public static Task<HttpResponseMessage> LoginAsync(
        this HttpClient client, string email, string password, bool rememberMe = false, string? returnUrl = null) =>
        EnviarFormularioConTokenAsync(client, "/Cuenta/Login", new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["RememberMe"] = rememberMe ? "true" : "false",
            ["ReturnUrl"] = returnUrl ?? string.Empty
        });

    /// <summary>GET a la página del formulario, extrae el token antiforgery vigente para esa sesión, y
    /// hace el POST con los campos dados más el token — el mismo camino que seguiría un navegador.</summary>
    public static async Task<HttpResponseMessage> EnviarFormularioConTokenAsync(this HttpClient client, string urlFormulario, Dictionary<string, string> campos)
    {
        var token = await client.ObtenerAntiForgeryTokenAsync(urlFormulario);
        var datos = new Dictionary<string, string>(campos) { ["__RequestVerificationToken"] = token };
        return await client.PostAsync(urlFormulario, new FormUrlEncodedContent(datos));
    }

    /// <summary>Registra un usuario nuevo con email único y devuelve el cliente ya autenticado — el
    /// registro exitoso deja la sesión iniciada automáticamente (ver CuentaController.Registro).</summary>
    public static async Task<(HttpClient Client, string Email, string Password)> ClienteRegistradoAsync(
        this WebApplicationFactory<Program> factory, string prefijoEmail = "cliente")
    {
        var client = factory.ClienteSinRedireccionAutomatica();
        var email = $"{prefijoEmail}-{Guid.NewGuid():N}@test.local";
        const string password = "Password123!";

        var respuesta = await client.RegistrarseAsync("Test", "Cliente", email, password);
        if (respuesta.StatusCode != System.Net.HttpStatusCode.Redirect)
            throw new InvalidOperationException($"El registro de {email} no redirigió como se esperaba (status {respuesta.StatusCode}). ¿Cambiaron las validaciones de RegistroViewModel?");

        return (client, email, password);
    }

    /// <summary>Cliente autenticado con la cuenta admin sembrada por DataSeeder al arrancar la app.</summary>
    public static async Task<HttpClient> ClienteAdminAsync(this WebApplicationFactory<Program> factory)
    {
        var client = factory.ClienteSinRedireccionAutomatica();
        var respuesta = await client.LoginAsync(DataSeeder.AdminEmail, DataSeeder.AdminPasswordPorDefecto);
        if (respuesta.StatusCode != System.Net.HttpStatusCode.Redirect)
            throw new InvalidOperationException($"El login de la cuenta admin sembrada no redirigió como se esperaba (status {respuesta.StatusCode}).");

        return client;
    }
}
