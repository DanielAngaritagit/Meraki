using ECommerce.Domain.Entities;

namespace ECommerce.Application.Interfaces;

/// <summary>
/// Punto único de acceso a repositorios + persistencia transaccional. Los Services de
/// ECommerce.Application dependen solo de esta interfaz, nunca del DbContext directamente.
/// </summary>
public interface IUnitOfWork
{
    IRepository<Categoria> Categorias { get; }
    IRepository<Marca> Marcas { get; }
    IRepository<Producto> Productos { get; }
    IRepository<DireccionEnvio> DireccionesEnvio { get; }
    IRepository<CarritoItem> CarritoItems { get; }
    IRepository<Pedido> Pedidos { get; }
    IRepository<PedidoDetalle> PedidoDetalles { get; }
    IRepository<PedidoEstadoHistorial> PedidoEstadoHistorial { get; }
    IRepository<ReservaInventario> ReservasInventario { get; }
    IRepository<FacturaDocumento> FacturasDocumento { get; }
    IRepository<DerechoRetracto> DerechosRetracto { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
