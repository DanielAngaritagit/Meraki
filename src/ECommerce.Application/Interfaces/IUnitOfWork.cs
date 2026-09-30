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
    IRepository<ApplicationUser> Usuarios { get; }
    IRepository<Resena> Resenas { get; }
    IRepository<ImagenProducto> ImagenesProducto { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>
    /// Fija el valor original del token de concurrencia optimista (xmin de PostgreSQL) de un
    /// Producto ya trackeado, para que SaveChangesAsync detecte si la fila cambió desde que el
    /// formulario de edición se cargó (lanza DbUpdateConcurrencyException si no coincide).
    /// </summary>
    void EstablecerVersionOriginalProducto(Producto producto, uint version);
}
