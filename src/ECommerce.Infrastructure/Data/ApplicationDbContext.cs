using ECommerce.Domain.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Infrastructure.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }

    public DbSet<Categoria> Categorias => Set<Categoria>();
    public DbSet<Marca> Marcas => Set<Marca>();
    public DbSet<Producto> Productos => Set<Producto>();
    public DbSet<ImagenProducto> ImagenesProducto => Set<ImagenProducto>();
    public DbSet<DireccionEnvio> DireccionesEnvio => Set<DireccionEnvio>();
    public DbSet<CarritoItem> CarritoItems => Set<CarritoItem>();
    public DbSet<Pedido> Pedidos => Set<Pedido>();
    public DbSet<PedidoDetalle> PedidoDetalles => Set<PedidoDetalle>();
    public DbSet<PedidoEstadoHistorial> PedidoEstadoHistorial => Set<PedidoEstadoHistorial>();
    public DbSet<ReservaInventario> ReservasInventario => Set<ReservaInventario>();
    public DbSet<FacturaDocumento> FacturasDocumento => Set<FacturaDocumento>();
    public DbSet<DerechoRetracto> DerechosRetracto => Set<DerechoRetracto>();
    public DbSet<Resena> Resenas => Set<Resena>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Categoria>(e =>
        {
            e.HasIndex(c => c.Slug).IsUnique();
            e.Property(c => c.Nombre).HasMaxLength(150).IsRequired();
            e.HasOne(c => c.CategoriaPadre)
                .WithMany(c => c.Subcategorias)
                .HasForeignKey(c => c.CategoriaPadreId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Marca>(e =>
        {
            e.HasIndex(m => m.Nombre).IsUnique();
            e.Property(m => m.Nombre).HasMaxLength(150).IsRequired();
        });

        builder.Entity<ImagenProducto>(e =>
        {
            e.ToTable("ImagenesProducto");
            e.Property(i => i.ContentType).HasMaxLength(50).IsRequired();
        });

        builder.Entity<Producto>(e =>
        {
            e.HasIndex(p => p.SKU).IsUnique();
            e.Property(p => p.SKU).HasMaxLength(50).IsRequired();
            e.Property(p => p.Nombre).HasMaxLength(200).IsRequired();
            e.Property(p => p.PrecioBase).HasColumnType("decimal(12,2)");
            e.Property(p => p.PorcentajeIVA).HasColumnType("decimal(5,2)");
            e.HasOne(p => p.Categoria).WithMany(c => c.Productos).HasForeignKey(p => p.CategoriaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(p => p.Marca).WithMany(m => m.Productos).HasForeignKey(p => p.MarcaId).OnDelete(DeleteBehavior.Restrict);
            // Concurrencia optimista nativa de PostgreSQL (columna de sistema xmin) — evita
            // sobreventa de stock ante checkouts simultáneos sin necesitar una columna RowVersion propia.
            e.Property<uint>("xmin").IsRowVersion();
            e.Ignore(p => p.StockParaVenta);
            e.Ignore(p => p.StockBajoMinimo);
        });

        builder.Entity<DireccionEnvio>(e =>
        {
            e.HasOne(d => d.Usuario).WithMany(u => u.Direcciones).HasForeignKey(d => d.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CarritoItem>(e =>
        {
            e.HasOne(c => c.Usuario).WithMany(u => u.ItemsCarrito).HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(c => c.Producto).WithMany().HasForeignKey(c => c.ProductoId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(c => new { c.UsuarioId, c.ProductoId }).IsUnique();
        });

        builder.Entity<Pedido>(e =>
        {
            e.HasIndex(p => p.NumeroPedido).IsUnique();
            e.Property(p => p.NumeroPedido).HasMaxLength(30).IsRequired();
            e.Property(p => p.Subtotal).HasColumnType("decimal(12,2)");
            e.Property(p => p.IVA).HasColumnType("decimal(12,2)");
            e.Property(p => p.CostoEnvio).HasColumnType("decimal(12,2)");
            e.Property(p => p.Total).HasColumnType("decimal(12,2)");
            e.HasOne(p => p.Usuario).WithMany(u => u.Pedidos).HasForeignKey(p => p.UsuarioId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(p => p.DireccionEnvio).WithMany().HasForeignKey(p => p.DireccionEnvioId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<PedidoDetalle>(e =>
        {
            e.Property(d => d.PrecioUnitario).HasColumnType("decimal(12,2)");
            e.Property(d => d.PorcentajeIVA).HasColumnType("decimal(5,2)");
            e.Property(d => d.Subtotal).HasColumnType("decimal(12,2)");
            e.HasOne(d => d.Pedido).WithMany(p => p.Detalles).HasForeignKey(d => d.PedidoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(d => d.Producto).WithMany().HasForeignKey(d => d.ProductoId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<PedidoEstadoHistorial>(e =>
        {
            e.HasOne(h => h.Pedido).WithMany(p => p.Historial).HasForeignKey(h => h.PedidoId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ReservaInventario>(e =>
        {
            e.HasOne(r => r.Producto).WithMany().HasForeignKey(r => r.ProductoId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(r => r.Pedido).WithMany().HasForeignKey(r => r.PedidoId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(r => r.FechaExpiracion);
        });

        builder.Entity<FacturaDocumento>(e =>
        {
            e.HasIndex(f => f.PedidoId).IsUnique();
            e.HasIndex(f => new { f.Prefijo, f.NumeroConsecutivo }).IsUnique();
            e.Property(f => f.Subtotal).HasColumnType("decimal(12,2)");
            e.Property(f => f.TotalIVA).HasColumnType("decimal(12,2)");
            e.Property(f => f.TotalAPagar).HasColumnType("decimal(12,2)");
            e.HasOne(f => f.Pedido).WithOne(p => p.Factura).HasForeignKey<FacturaDocumento>(f => f.PedidoId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<DerechoRetracto>(e =>
        {
            e.HasIndex(r => r.PedidoId).IsUnique();
            e.HasOne(r => r.Pedido).WithOne(p => p.SolicitudRetracto).HasForeignKey<DerechoRetracto>(r => r.PedidoId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Resena>(e =>
        {
            e.HasIndex(r => new { r.ProductoId, r.UsuarioId }).IsUnique();
            e.Property(r => r.Comentario).HasMaxLength(2000).IsRequired();
            e.ToTable(t => t.HasCheckConstraint("CK_Resenas_Calificacion", "\"Calificacion\" BETWEEN 1 AND 5"));
            e.HasOne(r => r.Producto).WithMany(p => p.Resenas).HasForeignKey(r => r.ProductoId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(r => r.Usuario).WithMany().HasForeignKey(r => r.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
