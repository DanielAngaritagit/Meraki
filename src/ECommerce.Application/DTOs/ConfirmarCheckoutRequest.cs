using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs;

public class ConfirmarCheckoutRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Selecciona una dirección de envío.")]
    public int DireccionEnvioId { get; set; }

    [Required(ErrorMessage = "Selecciona un medio de pago.")]
    public string MedioPago { get; set; } = string.Empty;
}
