using ECommerce.Application.Interfaces;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;

namespace ECommerce.Infrastructure.Repositories;

public class UnitOfWork : IUnitOfWork
{
    private readonly ApplicationDbContext _context;

    public UnitOfWork(ApplicationDbContext context)
    {
        _context = context;
        Categorias = new Repository<Categoria>(_context);
        Marcas = new Repository<Marca>(_context);
        Productos = new Repository<Producto>(_context);
        DireccionesEnvio = new Repository<DireccionEnvio>(_context);
        CarritoItems = new Repository<CarritoItem>(_context);
        Pedidos = new Repository<Pedido>(_context);
        PedidoDetalles = new Repository<PedidoDetalle>(_context);
        PedidoEstadoHistorial = new Repository<PedidoEstadoHistorial>(_context);
        ReservasInventario = new Repository<ReservaInventario>(_context);
        FacturasDocumento = new Repository<FacturaDocumento>(_context);
        DerechosRetracto = new Repository<DerechoRetracto>(_context);
        Usuarios = new Repository<ApplicationUser>(_context);
        Resenas = new Repository<Resena>(_context);
        ImagenesProducto = new Repository<ImagenProducto>(_context);
    }

    public IRepository<Categoria> Categorias { get; }
    public IRepository<Marca> Marcas { get; }
    public IRepository<Producto> Productos { get; }
    public IRepository<DireccionEnvio> DireccionesEnvio { get; }
    public IRepository<CarritoItem> CarritoItems { get; }
    public IRepository<Pedido> Pedidos { get; }
    public IRepository<PedidoDetalle> PedidoDetalles { get; }
    public IRepository<PedidoEstadoHistorial> PedidoEstadoHistorial { get; }
    public IRepository<ReservaInventario> ReservasInventario { get; }
    public IRepository<FacturaDocumento> FacturasDocumento { get; }
    public IRepository<DerechoRetracto> DerechosRetracto { get; }
    public IRepository<ApplicationUser> Usuarios { get; }
    public IRepository<Resena> Resenas { get; }
    public IRepository<ImagenProducto> ImagenesProducto { get; }

    public Task<int> SaveChangesAsync(CancellationToken ct = default) => _context.SaveChangesAsync(ct);

    public void EstablecerVersionOriginalProducto(Producto producto, uint version)
    {
        _context.Entry(producto).Property("xmin").OriginalValue = version;
    }
}
