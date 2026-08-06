using ECommerce.Application.Interfaces;

namespace ECommerce.Tests.TestDoubles;

/// <summary>No llama a Wompi de verdad — deja configurar de antemano qué devuelve ConsultarTransaccionAsync y registra las llamadas para poder hacer *assert* en los tests.</summary>
public class PaymentGatewayFalso : IPaymentGateway
{
    public List<(string Referencia, decimal MontoTotal, string UrlRetorno)> UrlsConstruidas { get; } = [];

    public ResultadoTransaccionWompi? ProximoResultado { get; set; }
    public bool ProximaFirmaValida { get; set; } = true;

    public string ConstruirUrlPago(string referencia, decimal montoTotal, string urlRetorno)
    {
        UrlsConstruidas.Add((referencia, montoTotal, urlRetorno));
        return $"https://checkout.wompi.co/p/?reference={referencia}";
    }

    public Task<ResultadoTransaccionWompi?> ConsultarTransaccionAsync(string transaccionId, CancellationToken ct = default)
        => Task.FromResult(ProximoResultado);

    public bool ValidarFirmaEvento(string checksumRecibido, IEnumerable<string> valoresEnOrden, long timestamp)
        => ProximaFirmaValida;
}
