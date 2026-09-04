using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ECommerce.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ECommerce.Infrastructure.Payments;

public class WompiPaymentGateway : IPaymentGateway
{
    private const string CheckoutUrlPorDefecto = "https://checkout.wompi.co/p/";
    private const string ApiBaseUrlPorDefecto = "https://sandbox.wompi.co/v1";

    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<WompiPaymentGateway> _logger;

    public WompiPaymentGateway(HttpClient httpClient, IConfiguration configuration, ILogger<WompiPaymentGateway> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
    }

    public string ConstruirUrlPago(string referencia, decimal montoTotal, string urlRetorno)
    {
        var publicKey = _configuration["Wompi:PublicKey"] ?? string.Empty;
        var integritySecret = _configuration["Wompi:IntegritySecret"] ?? string.Empty;
        var checkoutUrl = _configuration["Wompi:CheckoutUrl"] ?? CheckoutUrlPorDefecto;

        var montoEnCentavos = (long)Math.Round(montoTotal * 100m, MidpointRounding.AwayFromZero);
        var cadenaFirma = $"{referencia}{montoEnCentavos}COP{integritySecret}";
        var firma = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(cadenaFirma)));

        var query = new Dictionary<string, string>
        {
            ["public-key"] = publicKey,
            ["currency"] = "COP",
            ["amount-in-cents"] = montoEnCentavos.ToString(),
            ["reference"] = referencia,
            ["signature:integrity"] = firma,
            ["redirect-url"] = urlRetorno
        };

        var queryString = string.Join("&", query.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
        return $"{checkoutUrl}?{queryString}";
    }

    public async Task<ResultadoTransaccionWompi?> ConsultarTransaccionAsync(string transaccionId, CancellationToken ct = default)
    {
        var apiBaseUrl = _configuration["Wompi:ApiBaseUrl"] ?? ApiBaseUrlPorDefecto;
        var publicKey = _configuration["Wompi:PublicKey"] ?? string.Empty;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{apiBaseUrl}/transactions/{transaccionId}");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", publicKey);

            using var response = await _httpClient.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Wompi respondió {StatusCode} al consultar la transacción {TransaccionId}.", response.StatusCode, transaccionId);
                return null;
            }

            var contenido = await response.Content.ReadAsStringAsync(ct);
            using var documento = JsonDocument.Parse(contenido);
            var data = documento.RootElement.GetProperty("data");

            var id = data.GetProperty("id").GetString() ?? transaccionId;
            var referencia = data.GetProperty("reference").GetString() ?? string.Empty;
            var estado = data.GetProperty("status").GetString() ?? string.Empty;
            var medioPago = data.TryGetProperty("payment_method_type", out var medioPagoEl) ? medioPagoEl.GetString() : null;

            return new ResultadoTransaccionWompi(id, referencia, estado, medioPago);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo consultar la transacción {TransaccionId} en Wompi.", transaccionId);
            return null;
        }
    }

    public bool ValidarFirmaEvento(string checksumRecibido, IEnumerable<string> valoresEnOrden, long timestamp)
    {
        var eventsSecret = _configuration["Wompi:EventsSecret"] ?? string.Empty;
        var cadena = string.Concat(valoresEnOrden) + timestamp + eventsSecret;
        var checksumCalculado = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(cadena)));

        // Comparación en tiempo constante: evita que un atacante infiera bytes del checksum
        // válido midiendo cuánto tarda la respuesta según hasta qué carácter coincide.
        var calculadoBytes = Encoding.UTF8.GetBytes(checksumCalculado);
        var recibidoBytes = Encoding.UTF8.GetBytes(checksumRecibido.ToLowerInvariant());
        return calculadoBytes.Length == recibidoBytes.Length
            && CryptographicOperations.FixedTimeEquals(calculadoBytes, recibidoBytes);
    }
}
