using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Tests.Integration;

/// <summary>
/// Orquesta, por HTTP, el recorrido completo carrito → checkout → pago → Enviado → Entregado. Varios
/// casos de caja negra/gris (pedidos, reseñas, retracto, admin) necesitan un pedido en un estado
/// concreto para poder probarse — replicar ese recorrido a mano en cada test sería puro ruido, así
/// que vive una sola vez aquí.
/// </summary>
public static class FlujoDeCompraHelpers
{
    /// <summary>Extrae el token del meta "csrf-token" que _Layout.cshtml renderiza en toda página — es
    /// el mismo valor que carrito.js manda en el header X-CSRF-TOKEN para sus llamadas fetch.</summary>
    public static async Task<string> ObtenerTokenCsrfDeMetaAsync(this HttpClient client, string urlCualquierPagina = "/")
    {
        var html = await client.GetStringAsync(urlCualquierPagina);
        var match = Regex.Match(html, @"name=""csrf-token""\s+content=""([^""]+)""", RegexOptions.IgnoreCase);
        if (!match.Success)
            throw new InvalidOperationException($"No se encontró el meta csrf-token en {urlCualquierPagina}.");
        return match.Groups[1].Value;
    }

    /// <summary>Envía un form-urlencoded con el token antiforgery por el header X-CSRF-TOKEN (que
    /// Program.cs habilita globalmente) en vez de por el campo oculto de un formulario — útil cuando
    /// no hay una página conveniente con el formulario real de destino para tomar el token (ej. un
    /// endpoint que un atacante llamaría directo, sin pasar por la UI).</summary>
    public static async Task<HttpResponseMessage> EnviarFormularioConHeaderCsrfAsync(this HttpClient client, string url, Dictionary<string, string> campos)
    {
        var token = await client.ObtenerTokenCsrfDeMetaAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(campos) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }

    public static async Task<HttpResponseMessage> PostJsonConCsrfHeaderAsync(this HttpClient client, string url, string jsonBody)
    {
        var token = await client.ObtenerTokenCsrfDeMetaAsync();
        using var contenido = new StringContent(jsonBody, Encoding.UTF8);
        contenido.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = contenido };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }

    /// <summary>GET a una página que contenga el formulario (para tomar su token antiforgery) y POST a
    /// otra URL — necesario porque Checkout/AgregarDireccion y Checkout/Confirmar son acciones POST
    /// que viven bajo el formulario renderizado en GET /Checkout, no bajo su propia URL.</summary>
    public static async Task<HttpResponseMessage> EnviarFormularioDesdeAsync(
        this HttpClient client, string urlPaginaConFormulario, string urlDestinoPost, Dictionary<string, string> campos)
    {
        var token = await client.ObtenerAntiForgeryTokenAsync(urlPaginaConFormulario);
        var datos = new Dictionary<string, string>(campos) { ["__RequestVerificationToken"] = token };
        return await client.PostAsync(urlDestinoPost, new FormUrlEncodedContent(datos));
    }

    public static async Task<(int Id, int Stock)> ObtenerProductoSembradoAsync(this WebApplicationFactory<Program> factory, string sku)
    {
        using var scope = factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var producto = await ctx.Productos.FirstAsync(p => p.SKU == sku);
        return (producto.Id, producto.StockDisponible);
    }

    public static Task<HttpResponseMessage> AgregarAlCarritoAsync(this HttpClient client, int productoId, int cantidad) =>
        client.PostJsonConCsrfHeaderAsync("/Carrito/Agregar", $$"""{"ProductoId":{{productoId}},"Cantidad":{{cantidad}}}""");

    // Usa el header X-CSRF-TOKEN (tomado del meta de _Layout, presente en cualquier página) en vez de
    // tomar el token del formulario de GET /Checkout — esa página redirige (302) si el carrito está
    // vacío, y varios tests necesitan agregar una dirección sin que eso dependa del estado del carrito.
    public static Task<HttpResponseMessage> AgregarDireccionAsync(this HttpClient client, string ciudad = "Bucaramanga", string departamento = "Santander") =>
        client.EnviarFormularioConHeaderCsrfAsync("/Checkout/AgregarDireccion", new Dictionary<string, string>
        {
            ["NombreDestinatario"] = "Cliente de Prueba",
            ["Telefono"] = "3000000000",
            ["Direccion"] = "Calle falsa 123",
            ["Ciudad"] = ciudad,
            ["Departamento"] = departamento
        });

    /// <summary>La dirección recién agregada no se devuelve al cliente (Checkout/AgregarDireccion
    /// redirige a Index) — se busca directo en la BD de pruebas, es la forma más simple de obtener su Id.</summary>
    public static async Task<int> ObtenerUltimaDireccionIdAsync(this WebApplicationFactory<Program> factory, string usuarioId)
    {
        using var scope = factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var direccion = await ctx.DireccionesEnvio.Where(d => d.UsuarioId == usuarioId).OrderByDescending(d => d.Id).FirstAsync();
        return direccion.Id;
    }

    public static async Task<string> ObtenerUsuarioIdPorEmailAsync(this WebApplicationFactory<Program> factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var usuario = await ctx.Users.FirstAsync(u => u.Email == email);
        return usuario.Id;
    }

    // Mismo motivo que AgregarDireccionAsync: si el caso de prueba deja el carrito vacío justo antes
    // de confirmar (ej. porque el stock se agotó), GET /Checkout ya no sirve como fuente del token.
    public static Task<HttpResponseMessage> ConfirmarCheckoutAsync(this HttpClient client, int direccionEnvioId) =>
        client.EnviarFormularioConHeaderCsrfAsync("/Checkout/Confirmar", new Dictionary<string, string>
        {
            ["DireccionEnvioId"] = direccionEnvioId.ToString()
        });

    public static async Task<Pedido> ObtenerUltimoPedidoAsync(this WebApplicationFactory<Program> factory, string usuarioId)
    {
        using var scope = factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await ctx.Pedidos.Where(p => p.UsuarioId == usuarioId).OrderByDescending(p => p.Id).FirstAsync();
    }

    /// <summary>Simula que Wompi ya resolvió la transacción y el navegador vuelve a /Pagos/Retorno.
    /// El id que se manda no importa: PaymentGatewayFalso.ConsultarTransaccionAsync ignora el
    /// parámetro y siempre devuelve lo último puesto en ProximoResultado.</summary>
    public static async Task<HttpResponseMessage> SimularRetornoDePagoAsync(
        this HttpClient client, CustomWebApplicationFactory factory, string numeroPedido, bool aprobado)
    {
        factory.PaymentGateway.ProximoResultado = new ResultadoTransaccionWompi("wompi-tx-" + Guid.NewGuid().ToString("N")[..8], numeroPedido, aprobado ? "APPROVED" : "DECLINED", "CARD");
        return await client.GetAsync("/Pagos/Retorno/cualquier-id-de-transaccion");
    }

    public static Task<HttpResponseMessage> CambiarEstadoAdminAsync(this HttpClient adminClient, int pedidoId, string nuevoEstado, string? observacion = null) =>
        adminClient.EnviarFormularioDesdeAsync($"/Admin/Pedidos/Detalle/{pedidoId}", "/Admin/Pedidos/CambiarEstado", new Dictionary<string, string>
        {
            ["PedidoId"] = pedidoId.ToString(),
            ["NuevoEstado"] = nuevoEstado,
            ["Observacion"] = observacion ?? string.Empty
        });

    /// <summary>Carrito → checkout → pago aprobado → Enviado → Entregado, para un solo producto/cantidad.
    /// Devuelve el pedido ya en Entregado, listo para reseñas/retracto/factura.</summary>
    public static async Task<Pedido> ComprarHastaEntregadoAsync(
        this CustomWebApplicationFactory factory, HttpClient clienteComprador, HttpClient clienteAdmin, string usuarioId, string sku = "GOR-0001", int cantidad = 1)
    {
        var (productoId, _) = await factory.ObtenerProductoSembradoAsync(sku);

        var agregado = await clienteComprador.AgregarAlCarritoAsync(productoId, cantidad);
        if (agregado.StatusCode != HttpStatusCode.OK)
            throw new InvalidOperationException($"No se pudo agregar el producto {sku} al carrito (status {agregado.StatusCode}).");

        await clienteComprador.AgregarDireccionAsync();
        var direccionId = await factory.ObtenerUltimaDireccionIdAsync(usuarioId);

        var confirmado = await clienteComprador.ConfirmarCheckoutAsync(direccionId);
        if (confirmado.StatusCode != HttpStatusCode.Redirect)
            throw new InvalidOperationException($"Confirmar checkout no redirigió como se esperaba (status {confirmado.StatusCode}).");

        var pedido = await factory.ObtenerUltimoPedidoAsync(usuarioId);
        await clienteComprador.SimularRetornoDePagoAsync(factory, pedido.NumeroPedido, aprobado: true);

        await clienteAdmin.CambiarEstadoAdminAsync(pedido.Id, "Enviado");
        await clienteAdmin.CambiarEstadoAdminAsync(pedido.Id, "Entregado");

        return await factory.ObtenerUltimoPedidoAsync(usuarioId);
    }
}
