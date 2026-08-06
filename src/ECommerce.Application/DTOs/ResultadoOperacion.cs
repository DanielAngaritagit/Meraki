namespace ECommerce.Application.DTOs;

public class ResultadoOperacion
{
    public bool Exitoso { get; private init; }
    public string? MensajeError { get; private init; }
    public int? Id { get; private init; }
    public string? UrlPago { get; private init; }

    public static ResultadoOperacion Exito(int? id = null) => new() { Exitoso = true, Id = id };
    public static ResultadoOperacion ExitoConPago(int id, string urlPago) => new() { Exitoso = true, Id = id, UrlPago = urlPago };
    public static ResultadoOperacion Fallo(string mensaje) => new() { Exitoso = false, MensajeError = mensaje };
}
