namespace ECommerce.Application.Interfaces;

/// <summary>
/// Envío de correo como efecto secundario de una operación de negocio. La implementación
/// **nunca lanza excepciones** — si el SMTP no está configurado o falla, solo se registra en el
/// log; la operación de negocio que disparó el correo (compra, cambio de estado, retracto) ya se
/// guardó en BD y no debe fallar por un problema de envío de correo.
/// </summary>
public interface IEmailSender
{
    Task EnviarAsync(string destinatario, string asunto, string cuerpoHtml, CancellationToken ct = default);
}
