using System.Linq;
using System.Net.Http.Headers;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Entities;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ECommerce.Web.Services;

/// <summary>
/// Descarga una imagen elegida por el admin en Google Drive o Google Photos y la guarda en la base de
/// datos (tabla ImagenesProducto). Las URLs/tokens de esos pickers son temporales, y el disco de Render
/// (plan gratis) se borra en cada despliegue, así que la foto vive en PostgreSQL y se sirve en /imagenes/{id}.
/// </summary>
public class ImagenProductoImportService
{
    private static readonly Regex GoogleFileIdValido = new("^[A-Za-z0-9_-]{10,100}$", RegexOptions.Compiled);

    private static readonly HashSet<string> ContentTypesPermitidos =
        new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp", "image/gif" };

    private const long TamanioMaximoBytes = 8 * 1024 * 1024;

    // Google Photos devuelve la foto ya redimensionada (máx. 1600 px por lado) si se le pide así en la
    // URL; "=d" bajaría el original, que desde un celular puede pesar varios MB en la base de datos.
    private const string TamanioGooglePhotos = "=w1600-h1600";

    private const string RutaPublicaImagenes = "/imagenes/";

    // Fotos de la versión anterior, guardadas en disco. Solo nombres generados por este servicio
    // (Guid "N" + extensión permitida), para no leer nunca otro archivo del servidor.
    private static readonly Regex NombreArchivoLegadoValido = new(@"^/uploads/productos/([a-f0-9]{32}\.(jpg|png|webp|gif))$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IWebHostEnvironment _env;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ImagenProductoImportService> _logger;

    public ImagenProductoImportService(IHttpClientFactory httpClientFactory, IWebHostEnvironment env, IUnitOfWork unitOfWork, ILogger<ImagenProductoImportService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _env = env;
        _unitOfWork = unitOfWork;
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

        return await DescargarConBearerAsync($"{baseUrl}{TamanioGooglePhotos}", accessToken, ct);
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
    /// Devuelve el Id de ImagenesProducto si la URL apunta a /imagenes/{id} (absoluta o relativa);
    /// null si es una URL externa u otra ruta.
    /// </summary>
    public static int? ImagenIdLocal(string? imagenUrl)
    {
        if (string.IsNullOrWhiteSpace(imagenUrl)) return null;
        var ruta = Uri.TryCreate(imagenUrl, UriKind.Absolute, out var uri) ? uri.AbsolutePath : imagenUrl;
        if (!ruta.StartsWith(RutaPublicaImagenes, StringComparison.OrdinalIgnoreCase)) return null;
        return int.TryParse(ruta[RutaPublicaImagenes.Length..], out var id) && id > 0 ? id : null;
    }

    /// <summary>Borra de la base la imagen de un producto eliminado o cuya foto se cambió. No hace nada si la URL es externa.</summary>
    public async Task<bool> EliminarImagenAsync(string? imagenUrl, CancellationToken ct = default)
    {
        var id = ImagenIdLocal(imagenUrl);
        if (id is null) return false;

        var imagen = await _unitOfWork.ImagenesProducto.GetByIdAsync(id.Value, ct);
        if (imagen is null) return false;

        _unitOfWork.ImagenesProducto.Remove(imagen);
        await _unitOfWork.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// Migración única: pasa a la base las fotos que la versión anterior guardó en wwwroot/uploads/productos
    /// y actualiza Producto.ImagenUrl. Es idempotente: si el archivo ya no existe (p. ej. en Render), no toca nada.
    /// </summary>
    public async Task<int> MigrarImagenesDeDiscoAsync(CancellationToken ct = default)
    {
        var productos = await _unitOfWork.Productos.ListAsync(p => p.ImagenUrl != null && p.ImagenUrl.Contains("/uploads/productos/"), ct);
        var migradas = 0;
        foreach (var producto in productos)
        {
            var esAbsoluta = Uri.TryCreate(producto.ImagenUrl, UriKind.Absolute, out var uri);
            var ruta = esAbsoluta ? uri!.AbsolutePath : producto.ImagenUrl!;
            var match = NombreArchivoLegadoValido.Match(ruta);
            if (!match.Success) continue;

            var archivo = Path.Combine(_env.WebRootPath, "uploads", "productos", match.Groups[1].Value);
            if (!File.Exists(archivo)) continue;

            var contentType = match.Groups[2].Value.ToLowerInvariant() switch
            {
                "png" => "image/png",
                "webp" => "image/webp",
                "gif" => "image/gif",
                _ => "image/jpeg"
            };
            var imagen = await CrearImagenAsync(await File.ReadAllBytesAsync(archivo, ct), contentType, ct);
            var nuevaRuta = $"{RutaPublicaImagenes}{imagen.Id}";
            producto.ImagenUrl = esAbsoluta ? uri!.GetLeftPart(UriPartial.Authority) + nuevaRuta : nuevaRuta;
            _unitOfWork.Productos.Update(producto);
            await _unitOfWork.SaveChangesAsync(ct);
            migradas++;
        }
        return migradas;
    }

    /// <summary>
    /// Guarda una foto subida desde el equipo del administrador. El tipo se decide por la firma real
    /// de los bytes (no por la extensión ni por el Content-Type que manda el navegador, que el cliente
    /// controla), así un archivo renombrado a .jpg que no es imagen se rechaza.
    /// </summary>
    public async Task<ImportarImagenResultado> GuardarArchivoAsync(Stream contenido, long tamanio, CancellationToken ct = default)
    {
        if (tamanio <= 0)
            return ImportarImagenResultado.Fallo("Selecciona una imagen.");
        if (tamanio > TamanioMaximoBytes)
            return ImportarImagenResultado.Fallo("La imagen supera el tamaño máximo permitido (8 MB).");

        using var memoria = new MemoryStream();
        await contenido.CopyToAsync(memoria, ct);
        var bytes = memoria.ToArray();
        if (bytes.LongLength > TamanioMaximoBytes)
            return ImportarImagenResultado.Fallo("La imagen supera el tamaño máximo permitido (8 MB).");

        var contentType = DetectarTipoImagen(bytes);
        if (contentType is null)
            return ImportarImagenResultado.Fallo("El archivo seleccionado no es una imagen válida (jpg, png, webp o gif).");

        var imagen = await CrearImagenAsync(bytes, contentType, ct);
        return ImportarImagenResultado.Exito($"{RutaPublicaImagenes}{imagen.Id}");
    }

    private static string? DetectarTipoImagen(byte[] b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A) return "image/png";
        if (b.Length >= 6 && b[0] == (byte)'G' && b[1] == (byte)'I' && b[2] == (byte)'F' && b[3] == (byte)'8' && (b[4] == (byte)'7' || b[4] == (byte)'9') && b[5] == (byte)'a') return "image/gif";
        if (b.Length >= 12 && b[0] == (byte)'R' && b[1] == (byte)'I' && b[2] == (byte)'F' && b[3] == (byte)'F'
            && b[8] == (byte)'W' && b[9] == (byte)'E' && b[10] == (byte)'B' && b[11] == (byte)'P') return "image/webp";
        return null;
    }

    private async Task<ImagenProducto> CrearImagenAsync(byte[] bytes, string contentType, CancellationToken ct)
    {
        var imagen = new ImagenProducto { Contenido = bytes, ContentType = contentType, TamanioBytes = bytes.Length };
        await _unitOfWork.ImagenesProducto.AddAsync(imagen, ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return imagen;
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

        var imagen = await CrearImagenAsync(bytes, contentType.ToLowerInvariant(), ct);
        return ImportarImagenResultado.Exito($"{RutaPublicaImagenes}{imagen.Id}");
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
