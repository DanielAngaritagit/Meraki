namespace ECommerce.Application.DTOs.Admin;

public class ResultadoOperacion
{
    public bool Exitoso { get; private init; }
    public string? MensajeError { get; private init; }
    public int? Id { get; private init; }

    public static ResultadoOperacion Exito(int? id = null) => new() { Exitoso = true, Id = id };
    public static ResultadoOperacion Fallo(string mensaje) => new() { Exitoso = false, MensajeError = mensaje };
}
