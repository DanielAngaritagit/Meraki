using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using ECommerce.Web.Models;
using Microsoft.Extensions.Options;

namespace ECommerce.Web.Services;

/// <summary>
/// Asistente de compras de Meraki Shop, con Claude (Anthropic) + tool use sobre el catálogo y los pedidos
/// reales — nunca inventa precios, stock ni estados de pedido: todo pasa por IProductoService/IPedidoService,
/// las mismas fuentes de verdad que usa el resto del sitio.
/// </summary>
public class ChatAssistantService(
    IOptions<AnthropicSettings> settings,
    IProductoService productoService,
    IPedidoService pedidoService,
    ILogger<ChatAssistantService> logger)
{
    private const int MaxIteracionesHerramientas = 4;
    private const int MaxTurnosHistorial = 12; // últimos N turnos que se reenvían, para acotar costo/contexto

    private const string SystemPrompt = """
        Eres el asistente de compras de Meraki Shop, una tienda online en Colombia. Hablas español
        colombiano, cercano pero profesional, en frases cortas (2-4 oraciones por respuesta). No uses
        markdown pesado (nada de negritas con **, ni encabezados) — texto plano, con saltos de línea si
        hace falta una lista.

        Reglas estrictas:
        - Para precios, stock, descripciones o disponibilidad de productos, SIEMPRE usa las herramientas
          buscar_productos / obtener_producto. Nunca inventes ni asumas un precio o si hay stock.
        - Los precios que devuelven las herramientas ya incluyen IVA (es el precio final a pagar).
        - Si preguntan por el estado de "mi pedido", usa consultar_mis_pedidos. Si esa herramienta responde
          que no hay sesión iniciada, decile al cliente que inicie sesión para consultar sus pedidos —
          nunca le pidas el número de pedido para buscarlo de otra forma.
        - Derecho de retracto (Ley 1480 de 2011, Colombia): el cliente tiene 5 días hábiles desde que
          recibe el producto para retractarse de la compra sin dar motivo, siempre que el producto esté
          sin usar y en su empaque original. Puede solicitarlo desde el detalle de su pedido en "Mis
          pedidos". Si preguntan por devoluciones o cambios, explicá esto.
        - No dés consejos médicos, legales (más allá del retracto) ni de otra tienda/competencia.
        - Si no sabés algo o no aplica ninguna herramienta, decilo con honestidad — no inventes.
        """;

    public async Task<string> ObtenerRespuestaAsync(ChatMensajeRequest request, string? usuarioId, CancellationToken ct = default)
    {
        if (!settings.Value.EstaConfigurado)
            return "El asistente todavía no está configurado. Mientras tanto, podés buscar en el catálogo o escribirnos directamente.";

        AnthropicClient client = new() { ApiKey = settings.Value.ApiKey };

        var messages = ConstruirHistorial(request);

        var tools = ConstruirHerramientas(usuarioId);

        for (var iteracion = 0; iteracion < MaxIteracionesHerramientas; iteracion++)
        {
            Message response;
            try
            {
                response = await client.Messages.Create(new MessageCreateParams
                {
                    Model = "claude-opus-5",
                    MaxTokens = 1024,
                    System = new List<TextBlockParam> { new() { Text = SystemPrompt, CacheControl = new CacheControlEphemeral() } },
                    Tools = tools,
                    Messages = messages,
                }, cancellationToken: ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Fallo al llamar a la API de Claude para el asistente de compras.");
                return "Tuve un problema para responder justo ahora. Probá de nuevo en un momento, o escribinos directamente.";
            }

            if (response.StopReason != "tool_use")
            {
                return string.Join("\n", response.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text)).Trim();
            }

            // Turno con uso de herramientas: se ejecutan todas las que pidió, y se le devuelve el
            // resultado en un único mensaje de usuario (varias tool_use en paralelo son válidas).
            List<ContentBlockParam> assistantContent = [];
            List<ContentBlockParam> toolResults = [];

            foreach (var block in response.Content)
            {
                if (block.Value is TextBlock text)
                {
                    assistantContent.Add(new TextBlockParam { Text = text.Text });
                }
                else if (block.Value is ToolUseBlock toolUse)
                {
                    assistantContent.Add(new ToolUseBlockParam { ID = toolUse.ID, Name = toolUse.Name, Input = toolUse.Input });

                    var (resultado, esError) = await EjecutarHerramientaAsync(toolUse.Name, toolUse.Input, usuarioId, ct);
                    toolResults.Add(new ToolResultBlockParam { ToolUseID = toolUse.ID, Content = resultado, IsError = esError });
                }
            }

            messages.Add(new MessageParam { Role = Role.Assistant, Content = assistantContent });
            messages.Add(new MessageParam { Role = Role.User, Content = toolResults });
        }

        return "Tu pregunta necesita varios pasos y no llegué a resolverla del todo — probá reformularla, o escribinos directamente.";
    }

    private List<MessageParam> ConstruirHistorial(ChatMensajeRequest request)
    {
        var historialAcotado = request.Historial.TakeLast(MaxTurnosHistorial);

        var messages = historialAcotado
            .Select(t => new MessageParam
            {
                Role = t.Rol == "assistant" ? Role.Assistant : Role.User,
                Content = t.Texto,
            })
            .ToList();

        messages.Add(new MessageParam { Role = Role.User, Content = request.Mensaje.Length > 2000 ? request.Mensaje[..2000] : request.Mensaje });

        return messages;
    }

    private static List<ToolUnion> ConstruirHerramientas(string? usuarioId)
    {
        List<ToolUnion> tools =
        [
            new Tool
            {
                Name = "buscar_productos",
                Description = "Busca productos en el catálogo de Meraki Shop por nombre y/o rango de precio. " +
                    "Úsala cuando el cliente pregunte por productos, precios o disponibilidad — nunca inventes nombres, precios ni stock.",
                InputSchema = new()
                {
                    Properties = new Dictionary<string, JsonElement>
                    {
                        ["busqueda"] = JsonSerializer.SerializeToElement(new { type = "string", description = "Texto de búsqueda (nombre, categoría o marca aproximada)." }),
                        ["precio_min"] = JsonSerializer.SerializeToElement(new { type = "number", description = "Precio mínimo en pesos colombianos, opcional." }),
                        ["precio_max"] = JsonSerializer.SerializeToElement(new { type = "number", description = "Precio máximo en pesos colombianos, opcional." }),
                    },
                    Required = [],
                },
            },
            new Tool
            {
                Name = "obtener_producto",
                Description = "Obtiene el detalle completo de un producto puntual (descripción, stock exacto, reseñas) a partir de su ID, " +
                    "que se consigue primero con buscar_productos.",
                InputSchema = new()
                {
                    Properties = new Dictionary<string, JsonElement>
                    {
                        ["producto_id"] = JsonSerializer.SerializeToElement(new { type = "integer", description = "ID del producto, obtenido de buscar_productos." }),
                    },
                    Required = ["producto_id"],
                },
            },
        ];

        // Solo se ofrece si hay una sesión iniciada — igual queda descrita para que Claude sepa qué
        // contestar si el cliente pregunta por un pedido sin haber iniciado sesión.
        tools.Add(new Tool
        {
            Name = "consultar_mis_pedidos",
            Description = "Consulta los pedidos de la cuenta actualmente conectada al chat (nunca de otra persona). " +
                (usuarioId is null
                    ? "No hay ninguna sesión iniciada ahora mismo: llamarla va a devolver un aviso para pedirle al cliente que inicie sesión."
                    : "Úsala cuando el cliente pregunte por el estado de 'mi pedido' o 'mis pedidos'."),
            InputSchema = new() { Properties = new Dictionary<string, JsonElement>(), Required = [] },
        });

        return tools;
    }

    private async Task<(string resultado, bool esError)> EjecutarHerramientaAsync(string nombre, IReadOnlyDictionary<string, JsonElement> input, string? usuarioId, CancellationToken ct)
    {
        try
        {
            switch (nombre)
            {
                case "buscar_productos":
                {
                    var filtro = new CatalogoFiltroDto
                    {
                        Busqueda = input.TryGetValue("busqueda", out var b) ? b.GetString() : null,
                        PrecioMin = input.TryGetValue("precio_min", out var min) && min.ValueKind == JsonValueKind.Number ? min.GetDecimal() : null,
                        PrecioMax = input.TryGetValue("precio_max", out var max) && max.ValueKind == JsonValueKind.Number ? max.GetDecimal() : null,
                    };
                    var resultado = await productoService.BuscarAsync(filtro, ct);
                    if (resultado.Items.Count == 0) return ("No se encontraron productos con esos criterios.", false);

                    var resumen = resultado.Items.Take(8).Select(p => new
                    {
                        p.Id,
                        p.Nombre,
                        Precio = p.PrecioConIVA,
                        p.CategoriaNombre,
                        p.MarcaNombre,
                        Disponible = !p.Agotado,
                    });
                    return (JsonSerializer.Serialize(resumen), false);
                }
                case "obtener_producto":
                {
                    if (!input.TryGetValue("producto_id", out var idEl) || !idEl.TryGetInt32(out var id))
                        return ("Falta o es inválido el producto_id.", true);

                    var detalle = await productoService.ObtenerDetalleAsync(id, usuarioId, ct);
                    if (detalle is null) return ("No existe ningún producto con ese ID.", true);

                    return (JsonSerializer.Serialize(new
                    {
                        detalle.Nombre,
                        detalle.Descripcion,
                        Precio = detalle.PrecioConIVA,
                        detalle.StockDisponible,
                        detalle.Agotado,
                        detalle.CategoriaNombre,
                        detalle.MarcaNombre,
                        detalle.CalificacionPromedio,
                        detalle.CantidadResenas,
                    }), false);
                }
                case "consultar_mis_pedidos":
                {
                    if (usuarioId is null)
                        return ("El cliente no tiene sesión iniciada. Pedile que inicie sesión para consultar sus pedidos.", false);

                    var pedidos = await pedidoService.ObtenerPedidosDeUsuarioAsync(usuarioId, ct);
                    if (pedidos.Count == 0) return ("Esta cuenta todavía no tiene ningún pedido.", false);

                    var resumen = pedidos.Take(6).Select(p => new { p.NumeroPedido, Estado = p.Estado.ToString(), p.FechaCreacion, p.Total, p.CantidadItems });
                    return (JsonSerializer.Serialize(resumen), false);
                }
                default:
                    return ($"Herramienta desconocida: {nombre}", true);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Fallo ejecutando la herramienta {Herramienta} del asistente de compras.", nombre);
            return ("Ocurrió un error consultando esa información.", true);
        }
    }
}
