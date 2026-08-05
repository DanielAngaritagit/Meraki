using ECommerce.Application.Common;
using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ECommerce.Application.Services;

public class RetractoService : IRetractoService
{
    private const string EmisorRazonSocialPorDefecto = "ECommerce B2C S.A.S.";

    private readonly IUnitOfWork _unitOfWork;
    private readonly IConfiguration _configuration;
    private readonly IEmailSender _emailSender;

    public RetractoService(IUnitOfWork unitOfWork, IConfiguration configuration, IEmailSender emailSender)
    {
        _unitOfWork = unitOfWork;
        _configuration = configuration;
        _emailSender = emailSender;
    }

    private string NombreTienda => _configuration["Facturacion:EmisorRazonSocial"] ?? EmisorRazonSocialPorDefecto;

    public async Task<ResultadoOperacion> SolicitarAsync(string usuarioId, SolicitarRetractoRequest request, CancellationToken ct = default)
    {
        var pedido = await _unitOfWork.Pedidos.Query()
            .Include(p => p.Historial)
            .FirstOrDefaultAsync(p => p.Id == request.PedidoId && p.UsuarioId == usuarioId, ct);

        if (pedido is null) return ResultadoOperacion.Fallo("El pedido no existe.");
        if (pedido.Estado != EstadoPedido.Entregado)
            return ResultadoOperacion.Fallo("Solo puedes solicitar el retracto de pedidos que ya fueron entregados.");

        var existente = await _unitOfWork.DerechosRetracto.Query().AnyAsync(r => r.PedidoId == pedido.Id, ct);
        if (existente) return ResultadoOperacion.Fallo("Ya existe una solicitud de retracto para este pedido.");

        var fechaEntrega = pedido.Historial
            .Where(h => h.EstadoNuevo == EstadoPedido.Entregado)
            .OrderByDescending(h => h.Fecha)
            .Select(h => (DateTime?)h.Fecha)
            .FirstOrDefault();

        if (fechaEntrega is null) return ResultadoOperacion.Fallo("No se encontró la fecha de entrega del pedido.");

        var fechaLimite = PlazoRetractoCalculator.CalcularFechaLimite(fechaEntrega.Value);
        if (DateTime.UtcNow > fechaLimite)
            return ResultadoOperacion.Fallo("El plazo de 5 días hábiles para solicitar el retracto ya venció.");

        var retracto = new DerechoRetracto
        {
            PedidoId = pedido.Id,
            FechaSolicitud = DateTime.UtcNow,
            Motivo = request.Motivo ?? string.Empty,
            Estado = EstadoRetracto.Solicitado,
            FechaLimite = fechaLimite
        };

        await _unitOfWork.DerechosRetracto.AddAsync(retracto, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        var email = await ObtenerEmailUsuarioAsync(usuarioId, ct);
        if (email is not null)
        {
            await _emailSender.EnviarAsync(email, $"Recibimos tu solicitud de retracto — pedido {pedido.NumeroPedido}", PlantillasCorreo.Envolver(
                NombreTienda,
                "Solicitud de retracto recibida",
                $"""
                <p>Recibimos tu solicitud de derecho de retracto para el pedido <strong>{pedido.NumeroPedido}</strong>.</p>
                <p>La revisaremos pronto y te avisaremos por aquí en cuanto se resuelva.</p>
                """
            ), ct);
        }

        return ResultadoOperacion.Exito(pedido.Id);
    }

    public async Task<ResultadoOperacion> ResolverAsync(ResolverRetractoRequest request, CancellationToken ct = default)
    {
        var retracto = await _unitOfWork.DerechosRetracto.Query()
            .Include(r => r.Pedido)
            .ThenInclude(p => p.Detalles)
            .FirstOrDefaultAsync(r => r.PedidoId == request.PedidoId, ct);

        if (retracto is null) return ResultadoOperacion.Fallo("No existe una solicitud de retracto para este pedido.");
        if (retracto.Estado != EstadoRetracto.Solicitado) return ResultadoOperacion.Fallo("Esta solicitud ya fue resuelta.");

        retracto.FechaResolucion = DateTime.UtcNow;
        retracto.Observacion = request.Observacion;

        if (request.Aprobar)
        {
            retracto.Estado = EstadoRetracto.Aprobado;

            var pedido = retracto.Pedido;
            var estadoAnterior = pedido.Estado;
            pedido.Estado = EstadoPedido.Reembolsado;
            pedido.FechaActualizacion = DateTime.UtcNow;
            _unitOfWork.Pedidos.Update(pedido);

            await _unitOfWork.PedidoEstadoHistorial.AddAsync(new PedidoEstadoHistorial
            {
                PedidoId = pedido.Id,
                EstadoAnterior = estadoAnterior,
                EstadoNuevo = EstadoPedido.Reembolsado,
                Fecha = DateTime.UtcNow,
                Observacion = "Aprobado por derecho de retracto."
            }, ct);

            // El consumidor devuelve la mercancía, así que el stock se restituye.
            foreach (var linea in pedido.Detalles)
            {
                var producto = await _unitOfWork.Productos.GetByIdAsync(linea.ProductoId, ct);
                if (producto is null) continue;

                producto.StockDisponible += linea.Cantidad;
                _unitOfWork.Productos.Update(producto);
            }
        }
        else
        {
            retracto.Estado = EstadoRetracto.Rechazado;
        }

        _unitOfWork.DerechosRetracto.Update(retracto);
        await _unitOfWork.SaveChangesAsync(ct);

        var email = await ObtenerEmailUsuarioAsync(retracto.Pedido.UsuarioId, ct);
        if (email is not null)
        {
            var (asunto, titulo, mensaje) = request.Aprobar
                ? ($"Tu retracto para el pedido {retracto.Pedido.NumeroPedido} fue aprobado", "Retracto aprobado",
                   $"<p>Tu solicitud de retracto para el pedido <strong>{retracto.Pedido.NumeroPedido}</strong> fue aprobada. El pedido queda como reembolsado.</p>")
                : ($"Tu retracto para el pedido {retracto.Pedido.NumeroPedido} fue rechazado", "Retracto rechazado",
                   $"<p>Tu solicitud de retracto para el pedido <strong>{retracto.Pedido.NumeroPedido}</strong> fue rechazada.</p>");

            var observacionHtml = string.IsNullOrWhiteSpace(request.Observacion)
                ? string.Empty
                : $"<p>Observación: {request.Observacion}</p>";

            await _emailSender.EnviarAsync(email, asunto, PlantillasCorreo.Envolver(NombreTienda, titulo, mensaje + observacionHtml), ct);
        }

        return ResultadoOperacion.Exito(retracto.PedidoId);
    }

    private async Task<string?> ObtenerEmailUsuarioAsync(string usuarioId, CancellationToken ct) =>
        await _unitOfWork.Usuarios.Query().Where(u => u.Id == usuarioId).Select(u => u.Email).FirstOrDefaultAsync(ct);
}
