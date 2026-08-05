using ECommerce.Application.Interfaces;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace ECommerce.Infrastructure.Email;

public class SmtpEmailSender : IEmailSender
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IConfiguration configuration, ILogger<SmtpEmailSender> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task EnviarAsync(string destinatario, string asunto, string cuerpoHtml, CancellationToken ct = default)
    {
        var host = _configuration["Correo:SmtpHost"];
        if (string.IsNullOrWhiteSpace(host))
        {
            _logger.LogInformation("Correo no configurado (Correo:SmtpHost vacío) — se omite el envío a {Destinatario}: \"{Asunto}\".", destinatario, asunto);
            return;
        }

        try
        {
            var puerto = _configuration.GetValue<int?>("Correo:SmtpPort") ?? 587;
            var usuario = _configuration["Correo:Usuario"] ?? string.Empty;
            var password = _configuration["Correo:Password"] ?? string.Empty;
            var remitenteNombre = _configuration["Correo:RemitenteNombre"] ?? "ECommerce B2C";
            var remitenteEmail = _configuration["Correo:RemitenteEmail"] ?? usuario;
            var usarSsl = _configuration.GetValue<bool?>("Correo:UsarSsl") ?? true;

            var mensaje = new MimeMessage();
            mensaje.From.Add(new MailboxAddress(remitenteNombre, remitenteEmail));
            mensaje.To.Add(MailboxAddress.Parse(destinatario));
            mensaje.Subject = asunto;
            mensaje.Body = new TextPart("html") { Text = cuerpoHtml };

            using var cliente = new SmtpClient();
            var opcionesSsl = usarSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto;
            await cliente.ConnectAsync(host, puerto, opcionesSsl, ct);
            if (!string.IsNullOrWhiteSpace(usuario))
                await cliente.AuthenticateAsync(usuario, password, ct);

            await cliente.SendAsync(mensaje, ct);
            await cliente.DisconnectAsync(true, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo enviar el correo a {Destinatario}: \"{Asunto}\".", destinatario, asunto);
        }
    }
}
