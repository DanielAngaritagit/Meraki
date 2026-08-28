using System.Security.Cryptography;
using System.Text;
using ECommerce.Infrastructure.Payments;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace ECommerce.Tests;

/// <summary>Implementación mínima de IConfiguration solo para leer valores planos vía indexador — evita depender del paquete Microsoft.Extensions.Configuration.Memory, que no está restaurado en este proyecto de tests.</summary>
file sealed class ConfiguracionFalsa : IConfiguration
{
    private readonly Dictionary<string, string?> _valores;
    public ConfiguracionFalsa(Dictionary<string, string?> valores) => _valores = valores;

    public string? this[string key]
    {
        get => _valores.GetValueOrDefault(key);
        set => _valores[key] = value;
    }

    public IEnumerable<IConfigurationSection> GetChildren() => [];
    public IChangeToken GetReloadToken() => NullChangeToken.Singleton;
    public IConfigurationSection GetSection(string key) => throw new NotSupportedException();

    private sealed class NullChangeToken : IChangeToken
    {
        public static readonly NullChangeToken Singleton = new();
        public bool HasChanged => false;
        public bool ActiveChangeCallbacks => false;
        public IDisposable RegisterChangeCallback(Action<object?> callback, object? state) => NullDisposable.Instance;
        private sealed class NullDisposable : IDisposable
        {
            public static readonly NullDisposable Instance = new();
            public void Dispose() { }
        }
    }
}

/// <summary>Simula que Wompi no responde (timeout, DNS caído, etc.) lanzando la excepción que HttpClient
/// lanzaría en ese caso, para probar que ConsultarTransaccionAsync la atrapa en vez de propagarla.</summary>
file sealed class HttpMessageHandlerQueFalla : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => throw new HttpRequestException("Simulación de fallo de red hacia Wompi.");
}

public class WompiPaymentGatewayTests
{
    private static WompiPaymentGateway CrearGateway(Dictionary<string, string?> configValues, HttpMessageHandler? handler = null)
    {
        var configuration = new ConfiguracionFalsa(configValues);
        var httpClient = handler is null ? new HttpClient() : new HttpClient(handler);
        return new WompiPaymentGateway(httpClient, configuration, NullLogger<WompiPaymentGateway>.Instance);
    }

    [Fact]
    public void ConstruirUrlPago_CalculaLaFirmaDeIntegridadSegunElAlgoritmoDeWompi()
    {
        var gateway = CrearGateway(new Dictionary<string, string?>
        {
            ["Wompi:PublicKey"] = "pub_test_123",
            ["Wompi:IntegritySecret"] = "test_integrity_abc",
            ["Wompi:CheckoutUrl"] = "https://checkout.wompi.co/p/"
        });

        var url = gateway.ConstruirUrlPago("PED-0001", 95_000m, "https://miapp.com/Pagos/Retorno");

        // Firma esperada = SHA256(reference + amountInCents + currency + integritySecret), según la
        // documentación oficial de Wompi.
        var cadenaEsperada = "PED-00019500000COPtest_integrity_abc";
        var firmaEsperada = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(cadenaEsperada)));

        Assert.Contains($"signature%3Aintegrity={firmaEsperada}", url);
        Assert.Contains("reference=PED-0001", url);
        Assert.Contains("amount-in-cents=9500000", url);
        Assert.Contains("currency=COP", url);
        Assert.Contains("public-key=pub_test_123", url);
        Assert.StartsWith("https://checkout.wompi.co/p/?", url);
    }

    [Fact]
    public void ValidarFirmaEvento_ConChecksumCalculadoCorrectamente_DevuelveTrue()
    {
        var gateway = CrearGateway(new Dictionary<string, string?> { ["Wompi:EventsSecret"] = "test_events_xyz" });

        var valores = new[] { "1234-1610641025-49201", "APPROVED", "4490000" };
        long timestamp = 1530291411;
        var cadena = string.Concat(valores) + timestamp + "test_events_xyz";
        var checksumCorrecto = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(cadena)));

        Assert.True(gateway.ValidarFirmaEvento(checksumCorrecto, valores, timestamp));
    }

    [Fact]
    public void ValidarFirmaEvento_ConChecksumAlterado_DevuelveFalse()
    {
        var gateway = CrearGateway(new Dictionary<string, string?> { ["Wompi:EventsSecret"] = "test_events_xyz" });

        var valores = new[] { "1234-1610641025-49201", "APPROVED", "4490000" };

        Assert.False(gateway.ValidarFirmaEvento("checksum-invalido", valores, 1530291411));
    }

    [Fact]
    public async Task ConsultarTransaccionAsync_AnteFalloDeRed_DevuelveNullSinPropagarLaExcepcion()
    {
        var gateway = CrearGateway(
            new Dictionary<string, string?> { ["Wompi:ApiBaseUrl"] = "https://sandbox.wompi.co/v1" },
            new HttpMessageHandlerQueFalla());

        var resultado = await gateway.ConsultarTransaccionAsync("txn-inexistente-o-con-timeout");

        Assert.Null(resultado);
    }
}
