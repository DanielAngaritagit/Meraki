namespace ECommerce.Web.Services;

/// <summary>Credenciales de la API de Claude (Anthropic) para el asistente de compras. La API key nunca va en
/// appsettings.json — solo por user-secrets en dev, o variable de entorno en producción.</summary>
public class AnthropicSettings
{
    public string ApiKey { get; set; } = string.Empty;
    public bool EstaConfigurado => !string.IsNullOrWhiteSpace(ApiKey);
}
