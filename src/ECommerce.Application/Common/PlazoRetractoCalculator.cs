namespace ECommerce.Application.Common;

/// <summary>
/// Calcula el plazo del derecho de retracto (Art. 47, Ley 1480 de 2011): 5 días hábiles desde la
/// entrega. Solo excluye sábados y domingos — los festivos colombianos quedan fuera de alcance.
/// </summary>
public static class PlazoRetractoCalculator
{
    private const int DiasHabiles = 5;

    public static DateTime CalcularFechaLimite(DateTime fechaEntregaUtc)
    {
        var fecha = fechaEntregaUtc;
        var diasSumados = 0;

        while (diasSumados < DiasHabiles)
        {
            fecha = fecha.AddDays(1);
            if (fecha.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                diasSumados++;
        }

        return fecha;
    }
}
