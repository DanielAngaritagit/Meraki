using ECommerce.Application.Common;
using ECommerce.Application.DTOs;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ECommerce.Application.Services;

public class PedidoService : IPedidoService
{
    private const int MinutosReserva = 15;
    private const decimal CostoEnvioPorDefecto = 12000m;
    private const string EmisorRazonSocialPorDefecto = "ECommerce B2C S.A.S.";
    private const string EmisorNITPorDefecto = "900123456-7";
    private const string PrefijoFacturaPorDefecto = "FE";

    private static readonly Dictionary<EstadoPedido, EstadoPedido[]> TransicionesPermitidas = new()
    {
        [EstadoPedido.Creado] = [EstadoPedido.PendientePago, EstadoPedido.Cancelado],
        [EstadoPedido.PendientePago] = [EstadoPedido.Pagado, EstadoPedido.Cancelado],
        [EstadoPedido.Pagado] = [EstadoPedido.Enviado, EstadoPedido.Cancelado],
        [EstadoPedido.Enviado] = [EstadoPedido.Entregado],
        [EstadoPedido.Entregado] = [],
        [EstadoPedido.Cancelado] = [],
        [EstadoPedido.Reembolsado] = []
    };

    private readonly IUnitOfWork _unitOfWork;
    private readonly ICarritoService _carritoService;
    private readonly IInventarioService _inventarioService;
    private readonly IConfiguration _configuration;
    private readonly IEmailSender _emailSender;
    private readonly IPaymentGateway _paymentGateway;

    public PedidoService(IUnitOfWork unitOfWork, ICarritoService carritoService, IInventarioService inventarioService, IConfiguration configuration, IEmailSender emailSender, IPaymentGateway paymentGateway)
    {
        _unitOfWork = unitOfWork;
        _carritoService = carritoService;
        _inventarioService = inventarioService;
        _configuration = configuration;
        _emailSender = emailSender;
        _paymentGateway = paymentGateway;
    }

    public async Task<CheckoutViewDto?> ObtenerCheckoutAsync(string usuarioId, CancellationToken ct = default)
    {
        var carrito = await _carritoService.ObtenerParaUsuarioAsync(usuarioId, ct);
        if (carrito.Items.Count == 0) return null;

        var itemsReserva = carrito.Items
            .Select(i => new ItemReservaDto { ProductoId = i.ProductoId, Cantidad = i.Cantidad })
            .ToList();
        var resultadoReserva = await _inventarioService.ReservarParaCheckoutAsync(usuarioId, itemsReserva, MinutosReserva, ct);

        var direcciones = await _unitOfWork.DireccionesEnvio.Query()
            .Where(d => d.UsuarioId == usuarioId)
            .OrderByDescending(d => d.EsPredeterminada)
            .Select(d => new DireccionEnvioDto
            {
                Id = d.Id,
                NombreDestinatario = d.NombreDestinatario,
                Telefono = d.Telefono,
                Direccion = d.Direccion,
                Ciudad = d.Ciudad,
                Departamento = d.Departamento,
                CodigoPostal = d.CodigoPostal,
                PuntoReferencia = d.PuntoReferencia,
                EsPredeterminada = d.EsPredeterminada
            })
            .ToListAsync(ct);

        var costoEnvio = ObtenerCostoEnvio();

        return new CheckoutViewDto
        {
            Carrito = carrito,
            Direcciones = direcciones,
            CostoEnvio = costoEnvio,
            TotalConEnvio = carrito.Total + costoEnvio,
            MinutosReserva = MinutosReserva,
            ErrorReserva = resultadoReserva.Exitoso ? null : resultadoReserva.MensajeError
        };
    }

    public async Task<ResultadoOperacion> AgregarDireccionAsync(string usuarioId, DireccionEnvioFormDto dto, CancellationToken ct = default)
    {
        var esLaPrimera = !await _unitOfWork.DireccionesEnvio.Query().AnyAsync(d => d.UsuarioId == usuarioId, ct);

        var direccion = new DireccionEnvio
        {
            UsuarioId = usuarioId,
            NombreDestinatario = dto.NombreDestinatario,
            Telefono = dto.Telefono,
            Direccion = dto.Direccion,
            Ciudad = dto.Ciudad,
            Departamento = dto.Departamento,
            CodigoPostal = dto.CodigoPostal,
            PuntoReferencia = dto.PuntoReferencia,
            EsPredeterminada = esLaPrimera
        };

        await _unitOfWork.DireccionesEnvio.AddAsync(direccion, ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return ResultadoOperacion.Exito(direccion.Id);
    }

    public async Task<ResultadoOperacion> ConfirmarCompraAsync(string usuarioId, ConfirmarCheckoutRequest request, string urlRetorno, CancellationToken ct = default)
    {
        var carrito = await _carritoService.ObtenerParaUsuarioAsync(usuarioId, ct);
        if (carrito.Items.Count == 0) return ResultadoOperacion.Fallo("Tu carrito está vacío.");

        var direccion = await _unitOfWork.DireccionesEnvio.Query()
            .FirstOrDefaultAsync(d => d.Id == request.DireccionEnvioId && d.UsuarioId == usuarioId, ct);
        if (direccion is null) return ResultadoOperacion.Fallo("Selecciona una dirección de envío válida.");

        var productoIds = carrito.Items.Select(i => i.ProductoId).ToList();
        var productos = await _unitOfWork.Productos.Query()
            .Where(p => productoIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        // Revalidación final de stock — defensa en profundidad, la reserva ya debería cubrir esto.
        foreach (var item in carrito.Items)
        {
            if (!productos.TryGetValue(item.ProductoId, out var producto) || producto.StockDisponible < item.Cantidad)
                return ResultadoOperacion.Fallo($"\"{item.Nombre}\" ya no tiene stock suficiente. Vuelve al carrito para ajustarlo.");
        }

        var costoEnvio = ObtenerCostoEnvio();

        var pedido = new Pedido
        {
            NumeroPedido = GenerarNumeroPedido(),
            UsuarioId = usuarioId,
            Estado = EstadoPedido.Creado,
            DireccionEnvioId = direccion.Id,
            FechaCreacion = DateTime.UtcNow,
            FechaActualizacion = DateTime.UtcNow
        };

        decimal subtotal = 0, iva = 0;
        foreach (var item in carrito.Items)
        {
            var producto = productos[item.ProductoId];
            var ivaUnitario = Math.Round(producto.PrecioBase * producto.PorcentajeIVA / 100m, 0);
            var subtotalLinea = producto.PrecioBase * item.Cantidad;

            pedido.Detalles.Add(new PedidoDetalle
            {
                ProductoId = producto.Id,
                NombreProducto = producto.Nombre,
                Cantidad = item.Cantidad,
                PrecioUnitario = producto.PrecioBase,
                PorcentajeIVA = producto.PorcentajeIVA,
                Subtotal = subtotalLinea
            });

            subtotal += subtotalLinea;
            iva += ivaUnitario * item.Cantidad;

            producto.StockDisponible -= item.Cantidad;
            producto.StockReservado = Math.Max(0, producto.StockReservado - item.Cantidad);
            _unitOfWork.Productos.Update(producto);
        }

        pedido.Subtotal = subtotal;
        pedido.IVA = iva;
        pedido.CostoEnvio = costoEnvio;
        pedido.Total = subtotal + iva + costoEnvio;

        // Antes el pago simulado siempre aprobaba y se hacía la doble transición Creado->Pagado en el
        // mismo request. Con una pasarela real solo llegamos hasta PendientePago acá — la transición a
        // Pagado (o a Cancelado si Wompi rechaza) llega después, disparada por ProcesarResultadoPagoAsync.
        AplicarTransicionEnMemoria(pedido, EstadoPedido.PendientePago, "Pago iniciado con Wompi.");

        await _unitOfWork.Pedidos.AddAsync(pedido, ct);

        var reservas = await _unitOfWork.ReservasInventario.Query().Where(r => r.SesionId == usuarioId).ToListAsync(ct);
        foreach (var reserva in reservas) _unitOfWork.ReservasInventario.Remove(reserva);

        var itemsCarrito = await _unitOfWork.CarritoItems.Query().Where(c => c.UsuarioId == usuarioId).ToListAsync(ct);
        foreach (var item in itemsCarrito) _unitOfWork.CarritoItems.Remove(item);

        await _unitOfWork.SaveChangesAsync(ct);

        var urlPago = _paymentGateway.ConstruirUrlPago(pedido.NumeroPedido, pedido.Total, urlRetorno);

        return ResultadoOperacion.ExitoConPago(pedido.Id, urlPago);
    }

    public async Task<ResultadoOperacion> ProcesarResultadoPagoAsync(string numeroPedido, bool aprobado, string referenciaTransaccion, string? medioPago, CancellationToken ct = default)
    {
        var pedido = await _unitOfWork.Pedidos.Query().FirstOrDefaultAsync(p => p.NumeroPedido == numeroPedido, ct);
        if (pedido is null) return ResultadoOperacion.Fallo("El pedido no existe.");

        // Idempotente a propósito: el webhook y el regreso del navegador pueden llegar los dos.
        if (pedido.Estado != EstadoPedido.PendientePago) return ResultadoOperacion.Exito(pedido.Id);

        var anterior = pedido.Estado;
        pedido.Estado = aprobado ? EstadoPedido.Pagado : EstadoPedido.Cancelado;
        pedido.ReferenciaPago = referenciaTransaccion;
        if (aprobado) pedido.MedioPago = medioPago;
        pedido.FechaActualizacion = DateTime.UtcNow;
        _unitOfWork.Pedidos.Update(pedido);

        await _unitOfWork.PedidoEstadoHistorial.AddAsync(new PedidoEstadoHistorial
        {
            PedidoId = pedido.Id,
            EstadoAnterior = anterior,
            EstadoNuevo = pedido.Estado,
            Fecha = DateTime.UtcNow,
            Observacion = aprobado ? "Pago aprobado por Wompi." : "Pago rechazado por Wompi."
        }, ct);

        var usuario = await _unitOfWork.Usuarios.Query().FirstAsync(u => u.Id == pedido.UsuarioId, ct);

        if (aprobado)
        {
            pedido.Factura = await ArmarFacturaAsync(usuario, pedido.Subtotal, pedido.IVA, pedido.CostoEnvio, medioPago ?? "Wompi", ct);
        }
        else
        {
            await RestituirStockAsync(pedido.Id, ct);
        }

        await _unitOfWork.SaveChangesAsync(ct);

        if (aprobado)
        {
            await _emailSender.EnviarAsync(usuario.Email!, $"Confirmación de tu pedido {pedido.NumeroPedido}", PlantillasCorreo.Envolver(
                NombreTienda,
                "¡Gracias por tu compra!",
                $"""
                <p>Hola {usuario.Nombres},</p>
                <p>Recibimos tu pedido <strong>{pedido.NumeroPedido}</strong> por un total de <strong>${pedido.Total.ToString("N0")}</strong>.</p>
                <p>Te avisaremos por aquí cuando tu pedido sea enviado.</p>
                """
            ), ct);
        }

        return ResultadoOperacion.Exito(pedido.Id);
    }

    public async Task<IReadOnlyList<PedidoResumenDto>> ObtenerPedidosDeUsuarioAsync(string usuarioId, CancellationToken ct = default)
    {
        return await _unitOfWork.Pedidos.Query()
            .Where(p => p.UsuarioId == usuarioId)
            .OrderByDescending(p => p.FechaCreacion)
            .Select(p => new PedidoResumenDto
            {
                Id = p.Id,
                NumeroPedido = p.NumeroPedido,
                FechaCreacion = p.FechaCreacion,
                Estado = p.Estado,
                Total = p.Total,
                CantidadItems = p.Detalles.Sum(d => d.Cantidad)
            })
            .ToListAsync(ct);
    }

    public async Task<PedidoDetalleDto?> ObtenerDetalleAsync(int pedidoId, string usuarioId, bool esAdmin, CancellationToken ct = default)
    {
        var query = _unitOfWork.Pedidos.Query().Where(p => p.Id == pedidoId);
        if (!esAdmin) query = query.Where(p => p.UsuarioId == usuarioId);

        var pedido = await query
            .Select(p => new PedidoDetalleDto
            {
                Id = p.Id,
                NumeroPedido = p.NumeroPedido,
                Estado = p.Estado,
                FechaCreacion = p.FechaCreacion,
                Subtotal = p.Subtotal,
                IVA = p.IVA,
                CostoEnvio = p.CostoEnvio,
                Total = p.Total,
                MedioPago = p.MedioPago,
                ReferenciaPago = p.ReferenciaPago,
                UsuarioEmail = esAdmin ? p.Usuario.Email : null,
                DireccionEnvio = new DireccionEnvioDto
                {
                    Id = p.DireccionEnvio.Id,
                    NombreDestinatario = p.DireccionEnvio.NombreDestinatario,
                    Telefono = p.DireccionEnvio.Telefono,
                    Direccion = p.DireccionEnvio.Direccion,
                    Ciudad = p.DireccionEnvio.Ciudad,
                    Departamento = p.DireccionEnvio.Departamento,
                    CodigoPostal = p.DireccionEnvio.CodigoPostal,
                    PuntoReferencia = p.DireccionEnvio.PuntoReferencia
                },
                Lineas = p.Detalles.Select(d => new PedidoLineaDto
                {
                    NombreProducto = d.NombreProducto,
                    Cantidad = d.Cantidad,
                    PrecioUnitario = d.PrecioUnitario,
                    PorcentajeIVA = d.PorcentajeIVA,
                    Subtotal = d.Subtotal
                }).ToList(),
                Historial = p.Historial
                    .OrderBy(h => h.Fecha)
                    .Select(h => new PedidoHistorialDto
                    {
                        EstadoAnterior = h.EstadoAnterior,
                        EstadoNuevo = h.EstadoNuevo,
                        Fecha = h.Fecha,
                        Observacion = h.Observacion
                    }).ToList(),
                SolicitudRetracto = p.SolicitudRetracto == null ? null : new DerechoRetractoDto
                {
                    Id = p.SolicitudRetracto.Id,
                    FechaSolicitud = p.SolicitudRetracto.FechaSolicitud,
                    Motivo = p.SolicitudRetracto.Motivo,
                    Estado = p.SolicitudRetracto.Estado,
                    FechaLimite = p.SolicitudRetracto.FechaLimite,
                    FechaResolucion = p.SolicitudRetracto.FechaResolucion,
                    Observacion = p.SolicitudRetracto.Observacion
                }
            })
            .FirstOrDefaultAsync(ct);

        if (pedido is null) return null;

        pedido.TransicionesPermitidas = TransicionesPermitidas.TryGetValue(pedido.Estado, out var permitidas)
            ? permitidas
            : [];

        // Si ya hay una solicitud, su propia fecha límite (fijada al solicitar) manda. Si no,
        // se calcula una fecha "de vista previa" para decidir si mostrar el botón de solicitar.
        var fechaEntrega = pedido.Historial
            .Where(h => h.EstadoNuevo == EstadoPedido.Entregado)
            .OrderByDescending(h => h.Fecha)
            .Select(h => (DateTime?)h.Fecha)
            .FirstOrDefault();

        pedido.FechaLimiteRetracto = pedido.SolicitudRetracto?.FechaLimite
            ?? (fechaEntrega.HasValue ? PlazoRetractoCalculator.CalcularFechaLimite(fechaEntrega.Value) : null);

        return pedido;
    }

    public async Task<IReadOnlyList<PedidoResumenDto>> ListarTodosAsync(CancellationToken ct = default)
    {
        return await _unitOfWork.Pedidos.Query()
            .OrderByDescending(p => p.FechaCreacion)
            .Select(p => new PedidoResumenDto
            {
                Id = p.Id,
                NumeroPedido = p.NumeroPedido,
                FechaCreacion = p.FechaCreacion,
                Estado = p.Estado,
                Total = p.Total,
                CantidadItems = p.Detalles.Sum(d => d.Cantidad),
                UsuarioEmail = p.Usuario.Email
            })
            .ToListAsync(ct);
    }

    public async Task<ResultadoOperacion> CambiarEstadoAsync(CambiarEstadoRequest request, CancellationToken ct = default)
    {
        var pedido = await _unitOfWork.Pedidos.GetByIdAsync(request.PedidoId, ct);
        if (pedido is null) return ResultadoOperacion.Fallo("El pedido no existe.");

        if (!EsTransicionValida(pedido.Estado, request.NuevoEstado))
            return ResultadoOperacion.Fallo($"No se puede pasar de \"{pedido.Estado}\" a \"{request.NuevoEstado}\".");

        var anterior = pedido.Estado;
        pedido.Estado = request.NuevoEstado;
        pedido.FechaActualizacion = DateTime.UtcNow;
        _unitOfWork.Pedidos.Update(pedido);

        await _unitOfWork.PedidoEstadoHistorial.AddAsync(new PedidoEstadoHistorial
        {
            PedidoId = pedido.Id,
            EstadoAnterior = anterior,
            EstadoNuevo = request.NuevoEstado,
            Fecha = DateTime.UtcNow,
            Observacion = request.Observacion
        }, ct);

        if (request.NuevoEstado == EstadoPedido.Cancelado)
            await RestituirStockAsync(pedido.Id, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        if (request.NuevoEstado is EstadoPedido.Enviado or EstadoPedido.Entregado or EstadoPedido.Cancelado)
        {
            var email = await ObtenerEmailUsuarioAsync(pedido.UsuarioId, ct);
            if (email is not null)
            {
                await _emailSender.EnviarAsync(email, $"Tu pedido {pedido.NumeroPedido} cambió de estado", PlantillasCorreo.Envolver(
                    NombreTienda,
                    "Actualización de tu pedido",
                    $"""
                    <p>Tu pedido <strong>{pedido.NumeroPedido}</strong> ahora está: <strong>{request.NuevoEstado}</strong>.</p>
                    """
                ), ct);
            }
        }

        return ResultadoOperacion.Exito(pedido.Id);
    }

    public async Task<ResultadoOperacion> CancelarAsync(string usuarioId, int pedidoId, CancellationToken ct = default)
    {
        var pedido = await _unitOfWork.Pedidos.Query()
            .FirstOrDefaultAsync(p => p.Id == pedidoId && p.UsuarioId == usuarioId, ct);
        if (pedido is null) return ResultadoOperacion.Fallo("El pedido no existe.");

        if (!EsTransicionValida(pedido.Estado, EstadoPedido.Cancelado))
            return ResultadoOperacion.Fallo("Este pedido ya no se puede cancelar (verifica que no haya sido enviado).");

        var anterior = pedido.Estado;
        pedido.Estado = EstadoPedido.Cancelado;
        pedido.FechaActualizacion = DateTime.UtcNow;
        _unitOfWork.Pedidos.Update(pedido);

        await _unitOfWork.PedidoEstadoHistorial.AddAsync(new PedidoEstadoHistorial
        {
            PedidoId = pedido.Id,
            EstadoAnterior = anterior,
            EstadoNuevo = EstadoPedido.Cancelado,
            Fecha = DateTime.UtcNow,
            Observacion = "Cancelado por el cliente."
        }, ct);

        await RestituirStockAsync(pedido.Id, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        var email = await ObtenerEmailUsuarioAsync(usuarioId, ct);
        if (email is not null)
        {
            await _emailSender.EnviarAsync(email, $"Tu pedido {pedido.NumeroPedido} fue cancelado", PlantillasCorreo.Envolver(
                NombreTienda,
                "Pedido cancelado",
                $"""
                <p>Tu pedido <strong>{pedido.NumeroPedido}</strong> fue cancelado exitosamente. El stock reservado ya fue liberado.</p>
                """
            ), ct);
        }

        return ResultadoOperacion.Exito(pedido.Id);
    }

    /// <summary>Devuelve al inventario la cantidad de cada línea del pedido — se usa al cancelar (el stock ya se había descontado permanentemente al confirmar la compra).</summary>
    private async Task RestituirStockAsync(int pedidoId, CancellationToken ct)
    {
        var detalles = await _unitOfWork.PedidoDetalles.Query().Where(d => d.PedidoId == pedidoId).ToListAsync(ct);
        foreach (var detalle in detalles)
        {
            var producto = await _unitOfWork.Productos.GetByIdAsync(detalle.ProductoId, ct);
            if (producto is null) continue;

            producto.StockDisponible += detalle.Cantidad;
            _unitOfWork.Productos.Update(producto);
        }
    }

    private static bool EsTransicionValida(EstadoPedido actual, EstadoPedido nuevo) =>
        TransicionesPermitidas.TryGetValue(actual, out var permitidas) && permitidas.Contains(nuevo);

    private static void AplicarTransicionEnMemoria(Pedido pedido, EstadoPedido nuevoEstado, string observacion)
    {
        var anterior = pedido.Estado;
        pedido.Estado = nuevoEstado;
        pedido.FechaActualizacion = DateTime.UtcNow;
        pedido.Historial.Add(new PedidoEstadoHistorial
        {
            EstadoAnterior = anterior,
            EstadoNuevo = nuevoEstado,
            Fecha = DateTime.UtcNow,
            Observacion = observacion
        });
    }

    private static string GenerarNumeroPedido() =>
        $"PED-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(1000, 9999)}";

    private decimal ObtenerCostoEnvio() =>
        _configuration.GetValue<decimal?>("Envio:CostoFijo") ?? CostoEnvioPorDefecto;

    private string NombreTienda => _configuration["Facturacion:EmisorRazonSocial"] ?? EmisorRazonSocialPorDefecto;

    private async Task<string?> ObtenerEmailUsuarioAsync(string usuarioId, CancellationToken ct) =>
        await _unitOfWork.Usuarios.Query().Where(u => u.Id == usuarioId).Select(u => u.Email).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Se emite en el mismo momento del pago (dentro del mismo SaveChangesAsync atómico de
    /// ConfirmarCompraAsync) — así en la vida real se factura al momento de la venta, no antes.
    /// </summary>
    private async Task<FacturaDocumento> ArmarFacturaAsync(ApplicationUser usuario, decimal subtotal, decimal iva, decimal costoEnvio, string medioPago, CancellationToken ct)
    {
        var prefijo = _configuration["Facturacion:Prefijo"] ?? PrefijoFacturaPorDefecto;

        var ultimoConsecutivo = await _unitOfWork.FacturasDocumento.Query()
            .Where(f => f.Prefijo == prefijo)
            .Select(f => (long?)f.NumeroConsecutivo)
            .MaxAsync(ct) ?? 0;

        return new FacturaDocumento
        {
            TipoDocumento = TipoDocumentoFacturacion.FacturaElectronica,
            Prefijo = prefijo,
            NumeroConsecutivo = ultimoConsecutivo + 1,
            FechaEmision = DateTime.UtcNow,
            EmisorRazonSocial = _configuration["Facturacion:EmisorRazonSocial"] ?? EmisorRazonSocialPorDefecto,
            EmisorNIT = _configuration["Facturacion:EmisorNIT"] ?? EmisorNITPorDefecto,
            AdquirienteNombre = $"{usuario.Nombres} {usuario.Apellidos}".Trim(),
            AdquirienteTipoDocumento = usuario.TipoDocumento,
            AdquirienteNumeroDocumento = usuario.NumeroDocumento,
            Subtotal = subtotal,
            TotalIVA = iva,
            TotalAPagar = subtotal + iva + costoEnvio,
            FormaPago = medioPago
        };
    }
}
