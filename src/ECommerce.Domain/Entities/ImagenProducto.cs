namespace ECommerce.Domain.Entities;

/// <summary>
/// Foto de producto guardada en la base de datos (bytea en PostgreSQL). Se guarda aquí y no en disco
/// porque en Render (plan gratis) el disco se borra en cada despliegue o reinicio. Producto.ImagenUrl
/// apunta a /imagenes/{Id}; los bytes viven en su propia tabla para que listar el catálogo no los cargue.
/// </summary>
public class ImagenProducto
{
    public int Id { get; set; }
    public byte[] Contenido { get; set; } = [];
    public string ContentType { get; set; } = "image/jpeg";
    public int TamanioBytes { get; set; }
    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
}
