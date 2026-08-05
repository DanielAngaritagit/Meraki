using System.Globalization;
using ECommerce.Application.Interfaces;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ECommerce.Application.Services;

public class FacturaService : IFacturaService
{
    private static readonly CultureInfo CopFormat = CultureInfo.GetCultureInfo("es-CO");

    static FacturaService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    private readonly IUnitOfWork _unitOfWork;

    public FacturaService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<(byte[] Pdf, string NombreArchivo)?> GenerarPdfAsync(int pedidoId, string usuarioId, bool esAdmin, CancellationToken ct = default)
    {
        var query = _unitOfWork.Pedidos.Query().Where(p => p.Id == pedidoId);
        if (!esAdmin) query = query.Where(p => p.UsuarioId == usuarioId);

        var pedido = await query
            .Include(p => p.Factura)
            .Include(p => p.Detalles)
            .Include(p => p.DireccionEnvio)
            .FirstOrDefaultAsync(ct);

        if (pedido?.Factura is null) return null;

        var pdfBytes = ConstruirDocumento(pedido, pedido.Factura).GeneratePdf();
        var nombreArchivo = $"{pedido.Factura.Prefijo}-{pedido.Factura.NumeroConsecutivo}.pdf";
        return (pdfBytes, nombreArchivo);
    }

    private static QuestPDF.Fluent.Document ConstruirDocumento(Pedido pedido, FacturaDocumento factura)
    {
        return QuestPDF.Fluent.Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Column(col =>
                {
                    var tituloDocumento = factura.TipoDocumento == TipoDocumentoFacturacion.FacturaElectronica
                        ? "FACTURA ELECTRÓNICA DE VENTA"
                        : "DOCUMENTO EQUIVALENTE POS";

                    col.Item().Text(tituloDocumento).FontSize(16).Bold();
                    col.Item().Text($"{factura.Prefijo}-{factura.NumeroConsecutivo}").FontSize(12);
                    col.Item().PaddingTop(5).Text($"{factura.EmisorRazonSocial} — NIT {factura.EmisorNIT}");
                    col.Item().Text($"Fecha de emisión: {factura.FechaEmision.ToLocalTime().ToString("d MMM yyyy, HH:mm", CopFormat)}");
                });

                page.Content().PaddingTop(15).Column(col =>
                {
                    col.Spacing(8);

                    col.Item().Text($"Cliente: {factura.AdquirienteNombre}");
                    col.Item().Text($"{factura.AdquirienteTipoDocumento} {factura.AdquirienteNumeroDocumento}");
                    col.Item().Text($"Pedido: {pedido.NumeroPedido}");
                    col.Item().Text($"Dirección de envío: {pedido.DireccionEnvio.Direccion}, {pedido.DireccionEnvio.Ciudad}, {pedido.DireccionEnvio.Departamento}");

                    col.Item().PaddingTop(10).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(4);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(2);
                        });

                        table.Header(header =>
                        {
                            header.Cell().Text("Producto").Bold();
                            header.Cell().AlignRight().Text("Cant.").Bold();
                            header.Cell().AlignRight().Text("Precio unitario").Bold();
                            header.Cell().AlignRight().Text("Subtotal").Bold();
                        });

                        foreach (var linea in pedido.Detalles)
                        {
                            table.Cell().Text(linea.NombreProducto);
                            table.Cell().AlignRight().Text(linea.Cantidad.ToString());
                            table.Cell().AlignRight().Text($"${linea.PrecioUnitario.ToString("N0", CopFormat)}");
                            table.Cell().AlignRight().Text($"${linea.Subtotal.ToString("N0", CopFormat)}");
                        }
                    });

                    col.Item().PaddingTop(10).AlignRight().Column(totales =>
                    {
                        totales.Item().Text($"Subtotal: ${factura.Subtotal.ToString("N0", CopFormat)}");
                        totales.Item().Text($"IVA: ${factura.TotalIVA.ToString("N0", CopFormat)}");
                        totales.Item().Text($"Total a pagar: ${factura.TotalAPagar.ToString("N0", CopFormat)}").Bold();
                        totales.Item().Text($"Forma de pago: {factura.FormaPago}");
                    });

                    col.Item().PaddingTop(20).Text(
                        "CUFE: pendiente de timbrado electrónico — la integración con un proveedor tecnológico autorizado por la DIAN está fuera del alcance de este proyecto."
                    ).FontSize(8).Italic();
                });

                page.Footer().AlignCenter().Text($"Documento generado automáticamente el {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC").FontSize(8);
            });
        });
    }
}
