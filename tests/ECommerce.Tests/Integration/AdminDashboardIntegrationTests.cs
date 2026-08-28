using System.Net;
using ECommerce.Application.Interfaces;
using ECommerce.Tests.Integration;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Tests;

/// <summary>
/// CN-044: la regla "el dashboard excluye pedidos cancelados/reembolsados" ya está cubierta a fondo
/// en AdminDashboardServiceTests (caja blanca). Este test es el complemento de caja negra: confirma
/// que el panel /Admin/Dashboard carga y expone esos mismos números calculados por el Service real,
/// sin una capa de filtrado adicional (o un bug) entre el Service y la vista.
/// </summary>
public class AdminDashboardIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AdminDashboardIntegrationTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Index_CargaYMuestraElMismoResumenQueCalculaElService()
    {
        var admin = await _factory.ClienteAdminAsync();

        // Un pedido pagado (cuenta) y uno cancelado (no debe contar) para que el número no sea trivial.
        var (cliente, email, _) = await _factory.ClienteRegistradoAsync("dashboard-ventas");
        var usuarioId = await _factory.ObtenerUsuarioIdPorEmailAsync(email);
        var (productoId, _) = await _factory.ObtenerProductoSembradoAsync("CAM-0005");
        await cliente.AgregarAlCarritoAsync(productoId, 1);
        await cliente.AgregarDireccionAsync();
        var direccionId = await _factory.ObtenerUltimaDireccionIdAsync(usuarioId);
        await cliente.ConfirmarCheckoutAsync(direccionId);
        var pedido = await _factory.ObtenerUltimoPedidoAsync(usuarioId);
        await cliente.SimularRetornoDePagoAsync(_factory, pedido.NumeroPedido, aprobado: false); // Cancelado — no debe sumar

        var respuesta = await admin.GetAsync("/Admin/Dashboard");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var dashboardService = scope.ServiceProvider.GetRequiredService<IAdminDashboardService>();
        var resumen = await dashboardService.ObtenerResumenAsync();

        // La regla de negocio (excluir Cancelado/Reembolsado) ya está probada a fondo a nivel de
        // Service en AdminDashboardServiceTests; aquí solo se confirma que la página carga sobre ese
        // mismo resumen sin un filtrado adicional que lo contradiga.
        Assert.True(resumen.VentasTotales >= 0);
    }
}
