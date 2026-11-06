using System.Net;
using System.Net.Http.Headers;
using ECommerce.Domain.Entities;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Repositories;
using ECommerce.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ECommerce.Tests;

public class ImagenProductoImportServiceTests : IDisposable
{
    private readonly string _carpetaTemporal;
    private readonly ApplicationDbContext _ctx;

    public ImagenProductoImportServiceTests()
    {
        _carpetaTemporal = Path.Combine(Path.GetTempPath(), "ecommerce-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_carpetaTemporal);
        _ctx = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    }

    public void Dispose()
    {
        _ctx.Dispose();
        if (Directory.Exists(_carpetaTemporal)) Directory.Delete(_carpetaTemporal, recursive: true);
    }

    private ImagenProductoImportService CrearServicio(HttpMessageHandler handler)
    {
        var env = new WebHostEnvironmentFalso { WebRootPath = _carpetaTemporal };
        var httpClientFactory = new HttpClientFactoryFalso(handler);
        return new ImagenProductoImportService(httpClientFactory, env, new UnitOfWork(_ctx), NullLogger<ImagenProductoImportService>.Instance);
    }

    private const string FileIdValido = "1mw7NxeJPFPgtedgaIXdflw3ybFVG91a";

    [Fact]
    public async Task DescargarDesdeGoogleDrive_ConImagenValida_LaGuardaEnLaBaseYDevuelveUrl()
    {
        var handler = new HandlerFalso(_ => RespuestaImagen([1, 2, 3], "image/jpeg"));
        var servicio = CrearServicio(handler);

        var resultado = await servicio.DescargarDesdeGoogleDriveAsync(FileIdValido, "token-test");

        Assert.True(resultado.Exitoso);
        var imagen = Assert.Single(await _ctx.ImagenesProducto.ToListAsync());
        Assert.Equal($"/imagenes/{imagen.Id}", resultado.Url);
        Assert.Equal(new byte[] { 1, 2, 3 }, imagen.Contenido);
        Assert.Equal("image/jpeg", imagen.ContentType);
        Assert.Equal(3, imagen.TamanioBytes);
        Assert.False(Directory.Exists(Path.Combine(_carpetaTemporal, "uploads")), "Ya no debe escribir en disco.");
    }

    [Fact]
    public async Task DescargarDesdeGoogleDrive_ConContentTypeNoImagen_FallaYNoGuardaNada()
    {
        var handler = new HandlerFalso(_ => RespuestaImagen([1, 2, 3], "application/pdf"));
        var servicio = CrearServicio(handler);

        var resultado = await servicio.DescargarDesdeGoogleDriveAsync(FileIdValido, "token-test");

        Assert.False(resultado.Exitoso);
        Assert.Equal(0, await _ctx.ImagenesProducto.CountAsync());
    }

    [Fact]
    public async Task DescargarDesdeGoogleDrive_ExcedeTamanioMaximo_FallaYNoGuardaNada()
    {
        var bytesGrandes = new byte[9 * 1024 * 1024];
        var handler = new HandlerFalso(_ => RespuestaImagen(bytesGrandes, "image/jpeg"));
        var servicio = CrearServicio(handler);

        var resultado = await servicio.DescargarDesdeGoogleDriveAsync(FileIdValido, "token-test");

        Assert.False(resultado.Exitoso);
        Assert.Equal(0, await _ctx.ImagenesProducto.CountAsync());
    }

    [Fact]
    public async Task DescargarDesdeGoogleDrive_ConFileIdInvalido_FallaSinLlamarAlHandler()
    {
        var handler = new HandlerFalso(_ => RespuestaImagen([1], "image/jpeg"));
        var servicio = CrearServicio(handler);

        var resultado = await servicio.DescargarDesdeGoogleDriveAsync("id-corto", "token-test");

        Assert.False(resultado.Exitoso);
        Assert.False(handler.Invocado);
    }

    private static readonly byte[] FirmaPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D];

    [Fact]
    public async Task GuardarArchivoAsync_ConPngValido_LoGuardaConElTipoDetectadoYDevuelveUrl()
    {
        var servicio = CrearServicio(new HandlerFalso(_ => throw new InvalidOperationException("No debe llamar a la red.")));

        var resultado = await servicio.GuardarArchivoAsync(new MemoryStream(FirmaPng), FirmaPng.Length);

        Assert.True(resultado.Exitoso);
        var imagen = Assert.Single(_ctx.ImagenesProducto);
        Assert.Equal("image/png", imagen.ContentType);
        Assert.Equal($"/imagenes/{imagen.Id}", resultado.Url);
    }

    // El tipo sale de los bytes, no del nombre: un texto renombrado a .jpg no es una imagen.
    [Fact]
    public async Task GuardarArchivoAsync_ConArchivoQueNoEsImagen_FallaYNoGuardaNada()
    {
        var servicio = CrearServicio(new HandlerFalso(_ => throw new InvalidOperationException("No debe llamar a la red.")));
        var bytes = System.Text.Encoding.UTF8.GetBytes("<script>alert(1)</script>");

        var resultado = await servicio.GuardarArchivoAsync(new MemoryStream(bytes), bytes.Length);

        Assert.False(resultado.Exitoso);
        Assert.Empty(_ctx.ImagenesProducto);
    }

    [Fact]
    public async Task GuardarArchivoAsync_ExcedeTamanioMaximo_FallaSinLeerNiGuardar()
    {
        var servicio = CrearServicio(new HandlerFalso(_ => throw new InvalidOperationException("No debe llamar a la red.")));

        var resultado = await servicio.GuardarArchivoAsync(new MemoryStream(FirmaPng), 9L * 1024 * 1024);

        Assert.False(resultado.Exitoso);
        Assert.Empty(_ctx.ImagenesProducto);
    }

    [Fact]
    public async Task DescargarDesdeGooglePhotos_PideLaFotoRedimensionada()
    {
        HttpRequestMessage? solicitud = null;
        var servicio = CrearServicio(new HandlerFalso(req => { solicitud = req; return RespuestaImagen([1], "image/jpeg"); }));

        await servicio.DescargarDesdeGooglePhotosAsync("https://lh3.googleusercontent.com/abc", "token-test");

        Assert.EndsWith("=w1600-h1600", solicitud!.RequestUri!.ToString());
    }

    [Fact]
    public async Task EliminarImagenAsync_ConImagenImportada_LaBorraDeLaBase()
    {
        var servicio = CrearServicio(new HandlerFalso(_ => RespuestaImagen([1, 2, 3], "image/jpeg")));
        var importada = await servicio.DescargarDesdeGoogleDriveAsync(FileIdValido, "token-test");

        var borrada = await servicio.EliminarImagenAsync("http://localhost:5259" + importada.Url);

        Assert.True(borrada);
        Assert.Equal(0, await _ctx.ImagenesProducto.CountAsync());
    }

    [Theory]
    [InlineData("https://images.example.com/foto.jpg")]
    [InlineData("/imagenes/abc")]
    [InlineData("/imagenes/0")]
    [InlineData("/imagenes/5/../../admin")]
    [InlineData("/uploads/productos/0ca892ec35f64188b613e42ec89fa6f2.jpg")]
    [InlineData("")]
    [InlineData(null)]
    public void ImagenIdLocal_ConUrlExternaOInvalida_DevuelveNull(string? url)
    {
        Assert.Null(ImagenProductoImportService.ImagenIdLocal(url));
    }

    [Theory]
    [InlineData("/imagenes/42")]
    [InlineData("https://meraki-j2hw.onrender.com/imagenes/42")]
    public void ImagenIdLocal_ConImagenPropia_DevuelveElId(string url)
    {
        Assert.Equal(42, ImagenProductoImportService.ImagenIdLocal(url));
    }

    [Fact]
    public async Task MigrarImagenesDeDiscoAsync_PasaLaFotoALaBaseYActualizaElProducto()
    {
        var carpeta = Path.Combine(_carpetaTemporal, "uploads", "productos");
        Directory.CreateDirectory(carpeta);
        const string archivo = "0ca892ec35f64188b613e42ec89fa6f2.png";
        await File.WriteAllBytesAsync(Path.Combine(carpeta, archivo), [9, 8, 7]);
        _ctx.Productos.Add(new Producto { SKU = "S1", Nombre = "P1", ImagenUrl = $"http://localhost:5259/uploads/productos/{archivo}" });
        _ctx.Productos.Add(new Producto { SKU = "S2", Nombre = "P2", ImagenUrl = "https://externa.example.com/x.jpg" });
        await _ctx.SaveChangesAsync();
        var servicio = CrearServicio(new HandlerFalso(_ => RespuestaImagen([1], "image/jpeg")));

        var migradas = await servicio.MigrarImagenesDeDiscoAsync();
        var otraVez = await servicio.MigrarImagenesDeDiscoAsync();

        Assert.Equal(1, migradas);
        Assert.Equal(0, otraVez);
        var imagen = Assert.Single(await _ctx.ImagenesProducto.ToListAsync());
        Assert.Equal("image/png", imagen.ContentType);
        var p1 = await _ctx.Productos.SingleAsync(p => p.SKU == "S1");
        Assert.Equal($"http://localhost:5259/imagenes/{imagen.Id}", p1.ImagenUrl);
        var p2 = await _ctx.Productos.SingleAsync(p => p.SKU == "S2");
        Assert.Equal("https://externa.example.com/x.jpg", p2.ImagenUrl);
    }

    private static HttpResponseMessage RespuestaImagen(byte[] bytes, string contentType)
    {
        var respuesta = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        respuesta.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return respuesta;
    }

    private class WebHostEnvironmentFalso : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = string.Empty;
        public IFileProvider WebRootFileProvider { get; set; } = null!;
        public string ApplicationName { get; set; } = "ECommerce.Tests";
        public IFileProvider ContentRootFileProvider { get; set; } = null!;
        public string ContentRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Development";
    }

    private class HttpClientFactoryFalso : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        public HttpClientFactoryFalso(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient(string name) => new(_handler);
    }

    private class HandlerFalso : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public bool Invocado { get; private set; }

        public HandlerFalso(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Invocado = true;
            return Task.FromResult(_responder(request));
        }
    }
}
