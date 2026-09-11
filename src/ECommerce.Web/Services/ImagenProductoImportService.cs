using System.Linq;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ECommerce.Web.Services;

/// <summary>
/// Descarga una imagen elegida por el admin en el picker de Google Drive o Google Photos y la
/// re-hospeda localmente en wwwroot/uploads/productos. Las URLs/tokens que devuelven esos picks
/// son temporales, así que no tiene sentido guardarlas tal cual en Producto.ImagenUrl.
/// </summary>
public class ImagenProductoImportService
{
    private static readonly Regex GoogleFileIdValido = new("^[A-Za-z0-9_-]{10,100}$", RegexOptions.Compiled);

    private static readonly HashSet<string> ContentTypesPermitidos =
        new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp", "image/gif" };

    private const long TamanioMaximoBytes = 8 * 1024 * 1024;

    // Hosts donde OneDrive/SharePoint sirven el contenido de archivos vía el picker v7.2. La URL que
    // entrega el picker ya viene pre-autorizada (no hace falta Bearer), pero igual validamos el host
    // como defensa en profundidad, igual que ya se hace con .googleusercontent.com para Google Photos.
    private static readonly string[] HostsOneDrivePermitidos = { "onedrive.live.com" };
    private static readonly string[] SufijosHostsOneDrivePermitidos = { ".sharepoint.com", ".1drv.com" };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<ImagenProductoImportService> _logger;

    public ImagenProductoImportService(IHttpClientFactory httpClientFactory, IWebHostEnvironment env, ILogger<ImagenProductoImportService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _env = env;
        _logger = logger;
    }

    public async Task<ImportarImagenResultado> DescargarDesdeGoogleDriveAsync(string fileId, string accessToken, CancellationToken ct = default)
    {
        if (!GoogleFileIdValido.IsMatch(fileId))
            return ImportarImagenResultado.Fallo("Identificador de archivo de Drive inválido.");

        var url = $"https://www.googleapis.com/drive/v3/files/{fileId}?alt=media";
        return await DescargarConBearerAsync(url, accessToken, ct);
    }

    public async Task<ImportarImagenResultado> DescargarDesdeGooglePhotosAsync(string baseUrl, string accessToken, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            !uri.Host.EndsWith(".googleusercontent.com", StringComparison.OrdinalIgnoreCase))
        {
            return ImportarImagenResultado.Fallo("URL de imagen de Google Photos inválida.");
        }

        return await DescargarConBearerAsync($"{baseUrl}=d", accessToken, ct);
    }

    /// <summary>Crea una sesión de picking de Google Photos. Devuelve null si Google rechazó la solicitud.</summary>
    public async Task<(string SessionId, string PickerUri)?> CrearSesionGooglePhotosAsync(string accessToken, CancellationToken ct = default)
    {
        var cliente = _httpClientFactory.CreateClient();
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, "https://photospicker.googleapis.com/v1/sessions");
        solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var respuesta = await cliente.SendAsync(solicitud, ct);
        if (!respuesta.IsSuccessStatusCode)
        {
            _logger.LogWarning("No se pudo crear sesión de Google Photos Picker: {Estado}", respuesta.StatusCode);
            return null;
        }

        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStreamAsync(ct));
        var sessionId = json.RootElement.GetProperty("id").GetString();
        var pickerUri = json.RootElement.GetProperty("pickerUri").GetString();
        if (string.IsNullOrEmpty(sessionId) || string.IsNullOrEmpty(pickerUri)) return null;

        return (sessionId, pickerUri);
    }

    /// <summary>True cuando el usuario ya terminó de elegir en el picker de Google Photos.</summary>
    public async Task<bool> ConsultarSesionGooglePhotosAsync(string sessionId, string accessToken, CancellationToken ct = default)
    {
        var cliente = _httpClientFactory.CreateClient();
        using var solicitud = new HttpRequestMessage(HttpMethod.Get, $"https://photospicker.googleapis.com/v1/sessions/{Uri.EscapeDataString(sessionId)}");
        solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var respuesta = await cliente.SendAsync(solicitud, ct);
        if (!respuesta.IsSuccessStatusCode) return false;

        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStreamAsync(ct));
        return json.RootElement.TryGetProperty("mediaItemsSet", out var listo) && listo.GetBoolean();
    }

    /// <summary>Descarga la primera (única) foto elegida en la sesión y la re-hospeda localmente.</summary>
    public async Task<ImportarImagenResultado> ConfirmarSesionGooglePhotosAsync(string sessionId, string accessToken, CancellationToken ct = default)
    {
        var cliente = _httpClientFactory.CreateClient();
        var query = $"sessionId={Uri.EscapeDataString(sessionId)}";
        using var solicitud = new HttpRequestMessage(HttpMethod.Get, $"https://photospicker.googleapis.com/v1/mediaItems?{query}");
        solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var respuesta = await cliente.SendAsync(solicitud, ct);
        if (!respuesta.IsSuccessStatusCode)
            return ImportarImagenResultado.Fallo("No se pudo consultar la foto elegida en Google Photos.");

        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStreamAsync(ct));
        if (!json.RootElement.TryGetProperty("mediaItems", out var items) || items.GetArrayLength() == 0)
            return ImportarImagenResultado.Fallo("No se eligió ninguna foto.");

        var baseUrl = items[0].GetProperty("mediaFile").GetProperty("baseUrl").GetString();
        if (string.IsNullOrEmpty(baseUrl))
            return ImportarImagenResultado.Fallo("No se pudo obtener la foto elegida.");

        return await DescargarDesdeGooglePhotosAsync(baseUrl, accessToken, ct);
    }

    /// <summary>
    /// El picker v7.2 de OneDrive (action "download") entrega en la respuesta un
    /// "@microsoft.graph.downloadUrl" ya pre-autorizado y de corta duración — a diferencia de Google
    /// Drive/Photos, acá no hace falta reenviar un access token con la petición.
    /// </summary>
    public async Task<ImportarImagenResultado> DescargarDesdeOneDriveAsync(string downloadUrl, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return ImportarImagenResultado.Fallo("URL de descarga de OneDrive inválida.");

        var hostValido = HostsOneDrivePermitidos.Contains(uri.Host, StringComparer.OrdinalIgnoreCase)
            || SufijosHostsOneDrivePermitidos.Any(sufijo => uri.Host.EndsWith(sufijo, StringComparison.OrdinalIgnoreCase));
        if (!hostValido)
            return ImportarImagenResultado.Fallo("La URL de descarga no proviene de un dominio de OneDrive/SharePoint reconocido.");

        return await DescargarSimpleAsync(downloadUrl, ct);
    }

    private async Task<ImportarImagenResultado> DescargarSimpleAsync(string url, CancellationToken ct)
    {
        var cliente = _httpClientFactory.CreateClient();
        using var respuesta = await cliente.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        return await GuardarSiValidaAsync(respuesta, ct);
    }

    private async Task<ImportarImagenResultado> DescargarConBearerAsync(string url, string accessToken, CancellationToken ct)
    {
        var cliente = _httpClientFactory.CreateClient();
        using var solicitud = new HttpRequestMessage(HttpMethod.Get, url);
        solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var respuesta = await cliente.SendAsync(solicitud, HttpCompletionOption.ResponseHeadersRead, ct);
        return await GuardarSiValidaAsync(respuesta, ct);
    }

    private async Task<ImportarImagenResultado> GuardarSiValidaAsync(HttpResponseMessage respuesta, CancellationToken ct)
    {
        if (!respuesta.IsSuccessStatusCode)
        {
            _logger.LogWarning("Descarga de imagen externa falló con estado {Estado}", respuesta.StatusCode);
            return ImportarImagenResultado.Fallo("No se pudo descargar la imagen seleccionada.");
        }

        var contentType = respuesta.Content.Headers.ContentType?.MediaType;
        if (contentType is null || !ContentTypesPermitidos.Contains(contentType))
            return ImportarImagenResultado.Fallo("El archivo seleccionado no es una imagen válida (jpg, png, webp o gif).");

        var tamanio = respuesta.Content.Headers.ContentLength;
        if (tamanio is > TamanioMaximoBytes)
            return ImportarImagenResultado.Fallo("La imagen supera el tamaño máximo permitido (8 MB).");

        var bytes = await respuesta.Content.ReadAsByteArrayAsync(ct);
        if (bytes.LongLength > TamanioMaximoBytes)
            return ImportarImagenResultado.Fallo("La imagen supera el tamaño máximo permitido (8 MB).");

        var extension = contentType switch
        {
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            _ => ".jpg"
        };

        var carpeta = Path.Combine(_env.WebRootPath, "uploads", "productos");
        Directory.CreateDirectory(carpeta);

        var nombreArchivo = $"{Guid.NewGuid():N}{extension}";
        var rutaCompleta = Path.Combine(carpeta, nombreArchivo);
        await File.WriteAllBytesAsync(rutaCompleta, bytes, ct);

        return ImportarImagenResultado.Exito($"/uploads/productos/{nombreArchivo}");
    }
}

public class ImportarImagenResultado
{
    public bool Exitoso { get; private init; }
    public string? Url { get; private init; }
    public string? MensajeError { get; private init; }

    public static ImportarImagenResultado Exito(string url) => new() { Exitoso = true, Url = url };
    public static ImportarImagenResultado Fallo(string mensaje) => new() { Exitoso = false, MensajeError = mensaje };
}
