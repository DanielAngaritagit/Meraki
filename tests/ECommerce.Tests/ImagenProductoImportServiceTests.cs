using System.Net;
using System.Net.Http.Headers;
using ECommerce.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ECommerce.Tests;

public class ImagenProductoImportServiceTests : IDisposable
{
    private readonly string _carpetaTemporal;

    public ImagenProductoImportServiceTests()
    {
        _carpetaTemporal = Path.Combine(Path.GetTempPath(), "ecommerce-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_carpetaTemporal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpetaTemporal)) Directory.Delete(_carpetaTemporal, recursive: true);
    }

    private ImagenProductoImportService CrearServicio(HttpMessageHandler handler)
    {
        var env = new WebHostEnvironmentFalso { WebRootPath = _carpetaTemporal };
        var httpClientFactory = new HttpClientFactoryFalso(handler);
        return new ImagenProductoImportService(httpClientFactory, env, NullLogger<ImagenProductoImportService>.Instance);
    }

    private static string CarpetaProductos(string webRoot) => Path.Combine(webRoot, "uploads", "productos");

    private const string FileIdValido = "1mw7NxeJPFPgtedgaIXdflw3ybFVG91a";

    [Fact]
    public async Task DescargarDesdeGoogleDrive_ConImagenValida_GuardaElArchivoYDevuelveUrl()
    {
        var handler = new HandlerFalso(_ => RespuestaImagen([1, 2, 3], "image/jpeg"));
        var servicio = CrearServicio(handler);

        var resultado = await servicio.DescargarDesdeGoogleDriveAsync(FileIdValido, "token-test");

        Assert.True(resultado.Exitoso);
        Assert.NotNull(resultado.Url);
        Assert.StartsWith("/uploads/productos/", resultado.Url);
        var archivos = Directory.GetFiles(CarpetaProductos(_carpetaTemporal));
        Assert.Single(archivos);
    }

    [Fact]
    public async Task DescargarDesdeGoogleDrive_ConContentTypeNoImagen_FallaYNoEscribeNada()
    {
        var handler = new HandlerFalso(_ => RespuestaImagen([1, 2, 3], "application/pdf"));
        var servicio = CrearServicio(handler);

        var resultado = await servicio.DescargarDesdeGoogleDriveAsync(FileIdValido, "token-test");

        Assert.False(resultado.Exitoso);
        Assert.False(Directory.Exists(CarpetaProductos(_carpetaTemporal)));
    }

    [Fact]
    public async Task DescargarDesdeGoogleDrive_ExcedeTamanioMaximo_FallaYNoEscribeNada()
    {
        var bytesGrandes = new byte[9 * 1024 * 1024];
        var handler = new HandlerFalso(_ => RespuestaImagen(bytesGrandes, "image/jpeg"));
        var servicio = CrearServicio(handler);

        var resultado = await servicio.DescargarDesdeGoogleDriveAsync(FileIdValido, "token-test");

        Assert.False(resultado.Exitoso);
        Assert.False(Directory.Exists(CarpetaProductos(_carpetaTemporal)));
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
