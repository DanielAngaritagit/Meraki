using System.Net;
using ECommerce.Infrastructure.Data;
using ECommerce.Tests.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Tests;

/// <summary>
/// Casos de caja gris de Alta prioridad sobre IDOR y requests forjados (CG-015, CG-016, CG-017) y
/// sobre no confiar en datos del cliente para el carrito de invitado (CG-020). Varios DTOs de acción
/// crítica (SolicitarRetractoRequest, CambiarEstadoRequest) no tienen DataAnnotations — la protección
/// real depende de que el Service valide dueño/rol, no de la forma del DTO.
/// </summary>
public class IdorYManipulacionTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public IdorYManipulacionTests(CustomWebApplicationFactory factory) => _factory = factory;

    // CG-015: un cliente forja SolicitarRetractoRequest con el PedidoId de otro usuario — el Service
    // filtra por dueño, así que no debe crear la solicitud aunque el POST en sí sea válido.
    [Fact]
    public async Task SolicitarRetracto_ConPedidoIdDeOtroUsuario_NoCreaLaSolicitud()
    {
        var (clienteDueno, emailDueno, _) = await _factory.ClienteRegistradoAsync("retracto-dueno");
        var usuarioIdDueno = await _factory.ObtenerUsuarioIdPorEmailAsync(emailDueno);
        var admin = await _factory.ClienteAdminAsync();
        var pedidoDelDueno = await _factory.ComprarHastaEntregadoAsync(clienteDueno, admin, usuarioIdDueno, sku: "BER-0002");

        var (clienteAtacante, _, _) = await _factory.ClienteRegistradoAsync("retracto-atacante");
        var respuesta = await clienteAtacante.EnviarFormularioConHeaderCsrfAsync("/Pedidos/SolicitarRetracto", new Dictionary<string, string>
        {
            ["PedidoId"] = pedidoDelDueno.Id.ToString(),
            ["Motivo"] = "Intento de retracto sobre un pedido que no es mío."
        });

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode); // redirige igual, con TempData["Error"], no expone nada

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var existeSolicitud = await ctx.Set<Domain.Entities.DerechoRetracto>().AnyAsync(r => r.PedidoId == pedidoDelDueno.Id);
        Assert.False(existeSolicitud, "No debería haberse creado una solicitud de retracto forjada por otro usuario.");
    }

    // CG-016: un cliente sin rol Admin forja un POST directo a CambiarEstado — [Authorize(Roles="Admin")]
    // debe bloquearlo antes de llegar al Service, sin importar que el DTO no tenga DataAnnotations.
    [Fact]
    public async Task CambiarEstado_ForjadoPorClienteSinRolAdmin_EsBloqueadoYElPedidoNoCambia()
    {
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("cambiar-estado-forjado");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var admin = await _factory.ClienteAdminAsync();
        var pedido = await _factory.ComprarHastaEntregadoAsync(cliente, admin, usuarioId, sku: "TEN-0003");

        // Sin pasar por /Admin/Pedidos (que un cliente normal ni siquiera puede ver) — POST directo,
        // como lo haría un atacante con curl/Postman conociendo la ruta.
        var respuesta = await cliente.PostAsync("/Admin/Pedidos/CambiarEstado", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["PedidoId"] = pedido.Id.ToString(),
            ["NuevoEstado"] = "Cancelado"
        }));

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Contains("/Cuenta/Login", respuesta.Headers.Location!.ToString());

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var pedidoFinal = await ctx.Pedidos.FirstAsync(p => p.Id == pedido.Id);
        Assert.Equal(ECommerce.Domain.Enums.EstadoPedido.Entregado, pedidoFinal.Estado);
    }

    // CG-017: conocer solo el número de un pedido ajeno no basta para bajar su factura.
    [Fact]
    public async Task Factura_DePedidoAjeno_DevuelveNotFoundSinFiltrarSuExistencia()
    {
        var (clienteDueno, emailDueno, _) = await _factory.ClienteRegistradoAsync("factura-dueno");
        var usuarioIdDueno = await _factory.ObtenerUsuarioIdPorEmailAsync(emailDueno);

        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("CAM-0003");
        await clienteDueno.AgregarAlCarritoAsync(productoId, 1);
        await clienteDueno.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioIdDueno);
        await clienteDueno.ConfirmarCheckoutAsync(direccionId);
        var pedido = await _factory.ObtenerUltimoPedidoAsync(usuarioIdDueno);
        await clienteDueno.SimularRetornoDePagoAsync(_factory, pedido.NumeroPedido, aprobado: true); // pagado → ya existe factura

        var (clienteAtacante, _, _) = await _factory.ClienteRegistradoAsync("factura-atacante");
        var respuesta = await clienteAtacante.GetAsync($"/Pedidos/Factura/{pedido.Id}");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    // CG-020: el carrito de invitado solo manda ProductoId/Cantidad — el precio y la disponibilidad
    // siempre se recalculan contra la BD, nunca contra lo que el cliente (o su localStorage manipulado) diga.
    [Fact]
    public async Task CotizarInvitado_ConProductoDesactivado_LoExcluyeAunqueElClienteLoPida()
    {
        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("CAM-0004");
        var admin = await _factory.ClienteAdminAsync();
        var toggle = await admin.EnviarFormularioDesdeAsync("/Admin/Productos", $"/Admin/Productos/ToggleActivo/{productoId}", []);
        Assert.Equal(HttpStatusCode.Redirect, toggle.StatusCode);

        var invitado = _factory.ClienteSinRedireccionAutomatica();
        var respuesta = await invitado.PostJsonConCsrfHeaderAsync("/Carrito/Contenido",
            $$"""[{"ProductoId": {{productoId}}, "Cantidad": 5}]""");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var html = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Camiseta Gráfica Rosada", html); // el producto desactivado no debe aparecer cotizado
    }
}
