using ECommerce.Application.Interfaces;

namespace ECommerce.Tests.TestDoubles;

/// <summary>No manda nada de verdad — solo guarda lo que se "envió" para poder hacer *assert* en los tests.</summary>
public class EmailSenderFalso : IEmailSender
{
    public List<(string Destinatario, string Asunto, string CuerpoHtml)> Enviados { get; } = [];

    public Task EnviarAsync(string destinatario, string asunto, string cuerpoHtml, CancellationToken ct = default)
    {
        Enviados.Add((destinatario, asunto, cuerpoHtml));
        return Task.CompletedTask;
    }
}
