namespace ECommerce.Web.Models;

public class ChatMensajeRequest
{
    public string Mensaje { get; set; } = string.Empty;
    public List<ChatTurnoDto> Historial { get; set; } = [];
}

/// <summary>Un turno previo de la conversación, tal como lo guarda el navegador entre mensajes (no hay estado en el servidor).</summary>
public class ChatTurnoDto
{
    public string Rol { get; set; } = "user"; // "user" | "assistant"
    public string Texto { get; set; } = string.Empty;
}

public class ChatMensajeResponse
{
    public string Respuesta { get; set; } = string.Empty;
}
