using System.Security.Claims;
using ECommerce.Web.Models;
using ECommerce.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ECommerce.Web.Controllers;

[AutoValidateAntiforgeryToken]
[EnableRateLimiting("chat")]
[Route("api/chat")]
public class ChatController(ChatAssistantService chatAssistantService) : Controller
{
    private string? UsuarioId => User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;

    [HttpPost("mensaje")]
    public async Task<IActionResult> Mensaje([FromBody] ChatMensajeRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Mensaje))
            return BadRequest(new { error = "El mensaje no puede estar vacío." });

        var respuesta = await chatAssistantService.ObtenerRespuestaAsync(request, UsuarioId, ct);
        return Ok(new ChatMensajeResponse { Respuesta = respuesta });
    }
}
