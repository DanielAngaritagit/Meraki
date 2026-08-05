using ECommerce.Application.Common;
using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Application.Services;

public class RetractoService : IRetractoService
{
    private readonly IUnitOfWork _unitOfWork;

    public RetractoService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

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
        return ResultadoOperacion.Exito(retracto.PedidoId);
    }
}
