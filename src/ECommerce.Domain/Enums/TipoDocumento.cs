namespace ECommerce.Domain.Enums;

public enum TipoDocumentoIdentidad
{
    CC = 0,
    CE = 1,
    NIT = 2,
    Pasaporte = 3,
    TI = 4
}

public enum TipoDocumentoFacturacion
{
    FacturaElectronica = 0,
    DocumentoEquivalentePOS = 1
}

public enum EstadoRetracto
{
    Solicitado = 0,
    Aprobado = 1,
    Rechazado = 2,
    Reembolsado = 3
}
