namespace ECommerce.Application.Interfaces;

public record ResultadoTransaccionWompi(string Id, string Referencia, string Estado, string? MedioPago);

public interface IPaymentGateway
{
    string ConstruirUrlPago(string referencia, decimal montoTotal, string urlRetorno);

    Task<ResultadoTransaccionWompi?> ConsultarTransaccionAsync(string transaccionId, CancellationToken ct = default);

    bool ValidarFirmaEvento(string checksumRecibido, IEnumerable<string> valoresEnOrden, long timestamp);
}
