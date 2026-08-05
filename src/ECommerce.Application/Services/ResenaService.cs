using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Application.Services;

public class ResenaService : IResenaService
{
    private static readonly EstadoPedido[] EstadosCompraValida =
        [EstadoPedido.Pagado, EstadoPedido.Enviado, EstadoPedido.Entregado];

    private readonly IUnitOfWork _unitOfWork;

    public ResenaService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<ResultadoOperacion> CrearAsync(string usuarioId, CrearResenaRequest request, CancellationToken ct = default)
    {
        if (request.Calificacion is < 1 or > 5)
            return ResultadoOperacion.Fallo("La calificación debe estar entre 1 y 5 estrellas.");

        var compro = await _unitOfWork.PedidoDetalles.Query()
            .AnyAsync(d => d.ProductoId == request.ProductoId
                && d.Pedido.UsuarioId == usuarioId
                && EstadosCompraValida.Contains(d.Pedido.Estado), ct);
        if (!compro) return ResultadoOperacion.Fallo("Solo puedes reseñar productos que hayas comprado.");

        var yaReseño = await _unitOfWork.Resenas.Query()
            .AnyAsync(r => r.ProductoId == request.ProductoId && r.UsuarioId == usuarioId, ct);
        if (yaReseño) return ResultadoOperacion.Fallo("Ya reseñaste este producto.");

        var resena = new Resena
        {
            ProductoId = request.ProductoId,
            UsuarioId = usuarioId,
            Calificacion = request.Calificacion,
            Comentario = (request.Comentario ?? string.Empty).Trim(),
            FechaCreacion = DateTime.UtcNow
        };

        await _unitOfWork.Resenas.AddAsync(resena, ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito(resena.Id);
    }

    public async Task<IReadOnlyList<ResenaAdminDto>> ListarTodasAsync(CancellationToken ct = default)
    {
        return await _unitOfWork.Resenas.Query()
            .OrderByDescending(r => r.FechaCreacion)
            .Select(r => new ResenaAdminDto
            {
                Id = r.Id,
                ProductoNombre = r.Producto.Nombre,
                UsuarioEmail = r.Usuario.Email ?? string.Empty,
                Calificacion = r.Calificacion,
                Comentario = r.Comentario,
                FechaCreacion = r.FechaCreacion
            })
            .ToListAsync(ct);
    }

    public async Task<ResultadoOperacion> EliminarAsync(int resenaId, CancellationToken ct = default)
    {
        var resena = await _unitOfWork.Resenas.GetByIdAsync(resenaId, ct);
        if (resena is null) return ResultadoOperacion.Fallo("La reseña no existe.");

        _unitOfWork.Resenas.Remove(resena);
        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito(resenaId);
    }
}
