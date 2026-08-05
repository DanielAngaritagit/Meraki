namespace ECommerce.Application.Interfaces;

public interface IFacturaService
{
    /// <summary>
    /// Null si el pedido no existe, todavía no tiene factura generada, o el usuario no es dueño
    /// (salvo admin).
    /// </summary>
    Task<(byte[] Pdf, string NombreArchivo)?> GenerarPdfAsync(int pedidoId, string usuarioId, bool esAdmin, CancellationToken ct = default);
}
