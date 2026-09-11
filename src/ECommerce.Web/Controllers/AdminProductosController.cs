using ECommerce.Application.DTOs.Admin;
using ECommerce.Application.Interfaces;
using ECommerce.Web.Models;
using ECommerce.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace ECommerce.Web.Controllers;

[Authorize(Roles = "Admin")]
[Route("Admin/Productos")]
public class AdminProductosController : Controller
{
    private readonly IAdminCatalogoService _adminCatalogoService;
    private readonly ImagenProductoImportService _imagenImportService;
    private readonly IConfiguration _configuration;

    public AdminProductosController(IAdminCatalogoService adminCatalogoService, ImagenProductoImportService imagenImportService, IConfiguration configuration)
    {
        _adminCatalogoService = adminCatalogoService;
        _imagenImportService = imagenImportService;
        _configuration = configuration;
    }

    [HttpGet]
    public async Task<IActionResult> Index(bool soloStockBajo = false, CancellationToken ct = default)
    {
        var vm = new AdminProductosIndexViewModel
        {
            Productos = await _adminCatalogoService.ListarProductosAsync(soloStockBajo, ct),
            SoloStockBajo = soloStockBajo
        };
        return View(vm);
    }

    [HttpGet("Crear")]
    public async Task<IActionResult> Crear(CancellationToken ct)
    {
        await CargarOpcionesAsync(ct);
        return View(new ProductoFormDto { PorcentajeIVA = 19m });
    }

    [HttpPost("Crear")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(ProductoFormDto dto, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await CargarOpcionesAsync(ct);
            return View(dto);
        }

        var resultado = await _adminCatalogoService.CrearProductoAsync(dto, ct);
        if (!resultado.Exitoso)
        {
            ModelState.AddModelError(string.Empty, resultado.MensajeError!);
            await CargarOpcionesAsync(ct);
            return View(dto);
        }

        TempData["Mensaje"] = "Producto creado correctamente.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("Editar/{id:int}")]
    public async Task<IActionResult> Editar(int id, CancellationToken ct)
    {
        var dto = await _adminCatalogoService.ObtenerProductoParaEditarAsync(id, ct);
        if (dto is null) return NotFound();

        await CargarOpcionesAsync(ct);
        return View(dto);
    }

    [HttpPost("Editar/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(int id, ProductoFormDto dto, CancellationToken ct)
    {
        dto.Id = id;

        if (!ModelState.IsValid)
        {
            await CargarOpcionesAsync(ct);
            return View(dto);
        }

        var resultado = await _adminCatalogoService.ActualizarProductoAsync(dto, ct);
        if (!resultado.Exitoso)
        {
            ModelState.AddModelError(string.Empty, resultado.MensajeError!);
            await CargarOpcionesAsync(ct);
            return View(dto);
        }

        TempData["Mensaje"] = "Producto actualizado correctamente.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("ToggleActivo/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActivo(int id, CancellationToken ct)
    {
        await _adminCatalogoService.ToggleActivoProductoAsync(id, ct);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("ImagenGoogleDrive")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ImagenGoogleDrive([FromBody] GoogleDriveImagenRequest request, CancellationToken ct)
    {
        var resultado = await _imagenImportService.DescargarDesdeGoogleDriveAsync(request.FileId, request.AccessToken, ct);
        return ResultadoImagenJson(resultado);
    }

    [HttpPost("ImagenGooglePhotos/Sesion")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ImagenGooglePhotosSesion([FromBody] AccessTokenRequest request, CancellationToken ct)
    {
        var sesion = await _imagenImportService.CrearSesionGooglePhotosAsync(request.AccessToken, ct);
        if (sesion is null) return Json(ImportarImagenResultado.Fallo("No se pudo abrir el selector de Google Photos."));
        return Json(new { exitoso = true, sesion.Value.SessionId, sesion.Value.PickerUri });
    }

    [HttpPost("ImagenGooglePhotos/Estado")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ImagenGooglePhotosEstado([FromBody] GooglePhotosSesionRequest request, CancellationToken ct)
    {
        var listo = await _imagenImportService.ConsultarSesionGooglePhotosAsync(request.SessionId, request.AccessToken, ct);
        return Json(new { listo });
    }

    [HttpPost("ImagenGooglePhotos/Confirmar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ImagenGooglePhotosConfirmar([FromBody] GooglePhotosSesionRequest request, CancellationToken ct)
    {
        var resultado = await _imagenImportService.ConfirmarSesionGooglePhotosAsync(request.SessionId, request.AccessToken, ct);
        return ResultadoImagenJson(resultado);
    }

    [HttpPost("ImagenOneDrive")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ImagenOneDrive([FromBody] OneDriveImagenRequest request, CancellationToken ct)
    {
        var resultado = await _imagenImportService.DescargarDesdeOneDriveAsync(request.DownloadUrl, ct);
        return ResultadoImagenJson(resultado);
    }

    /// <summary>
    /// El servicio devuelve una URL relativa (/uploads/productos/...), pero ProductoFormDto.ImagenUrl
    /// tiene [Url], que exige una URL absoluta — sin esto, el formulario rechazaría la imagen recién
    /// importada con "Ingresa una URL válida." al intentar guardar el producto.
    /// </summary>
    private IActionResult ResultadoImagenJson(ImportarImagenResultado resultado)
    {
        if (!resultado.Exitoso) return Json(resultado);

        var urlAbsoluta = $"{Request.Scheme}://{Request.Host}{resultado.Url}";
        return Json(new { exitoso = true, url = urlAbsoluta });
    }

    private async Task CargarOpcionesAsync(CancellationToken ct)
    {
        ViewBag.Categorias = await _adminCatalogoService.ListarOpcionesCategoriaAsync(ct);
        ViewBag.Marcas = await _adminCatalogoService.ListarOpcionesMarcaAsync(ct);
        ViewBag.GoogleClientId = _configuration["Integraciones:Google:ClientId"] ?? string.Empty;
        ViewBag.MicrosoftClientId = _configuration["Integraciones:Microsoft:ClientId"] ?? string.Empty;
    }
}

public class GoogleDriveImagenRequest
{
    public string FileId { get; set; } = string.Empty;
    public string AccessToken { get; set; } = string.Empty;
}

public class AccessTokenRequest
{
    public string AccessToken { get; set; } = string.Empty;
}

public class GooglePhotosSesionRequest
{
    public string SessionId { get; set; } = string.Empty;
    public string AccessToken { get; set; } = string.Empty;
}

public class OneDriveImagenRequest
{
    public string DownloadUrl { get; set; } = string.Empty;
}
