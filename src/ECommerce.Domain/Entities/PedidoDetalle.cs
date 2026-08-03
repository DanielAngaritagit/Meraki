namespace ECommerce.Domain.Entities;

public class PedidoDetalle
{
    public int Id { get; set; }

    public int PedidoId { get; set; }
    public Pedido Pedido { get; set; } = null!;

    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;

    /// <summary>Nombre del producto al momento de la compra — se congela aquí para no depender de cambios futuros en Producto.</summary>
    public string NombreProducto { get; set; } = string.Empty;

    public int Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal PorcentajeIVA { get; set; }
    public decimal Subtotal { get; set; }
}
