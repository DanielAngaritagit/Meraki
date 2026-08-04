using ECommerce.Application.Interfaces;

namespace ECommerce.Web.BackgroundServices;

/// <summary>
/// Cada cierto intervalo, libera las reservas de inventario (Fase 3b) cuya ventana de checkout
/// venció sin que el usuario confirmara la compra, devolviendo el stock reservado. La lógica de
/// qué significa "liberar" vive en IInventarioService — este servicio solo la invoca a intervalos.
/// </summary>
public class ReservaInventarioExpiracionService : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(2);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ReservaInventarioExpiracionService> _logger;

    public ReservaInventarioExpiracionService(IServiceScopeFactory scopeFactory, ILogger<ReservaInventarioExpiracionService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var inventarioService = scope.ServiceProvider.GetRequiredService<IInventarioService>();
                var liberadas = await inventarioService.LiberarReservasExpiradasAsync(stoppingToken);

                if (liberadas > 0)
                    _logger.LogInformation("Se liberaron {Cantidad} reservas de inventario vencidas.", liberadas);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Error liberando reservas de inventario vencidas.");
            }

            try
            {
                await Task.Delay(Intervalo, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // La app se está apagando — salir del loop normalmente.
            }
        }
    }
}
