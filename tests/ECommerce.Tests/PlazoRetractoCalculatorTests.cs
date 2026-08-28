using ECommerce.Application.Common;

namespace ECommerce.Tests;

/// <summary>
/// CB-013: PlazoRetractoCalculator solo excluye sábado/domingo (ver comentario en el propio archivo
/// de producción) — no conoce festivos colombianos. Este test caracteriza ese comportamiento exacto
/// haciendo que un festivo real (20 de julio, Día de la Independencia) caiga dentro de la ventana de
/// 5 días hábiles, y comparando contra una réplica que solo salta fines de semana. Si algún día se
/// agrega un calendario de festivos, este test debe empezar a fallar — es la señal de que hay que
/// actualizarlo junto con el hallazgo del plan de pruebas.
/// </summary>
public class PlazoRetractoCalculatorTests
{
    private static DateTime SumarDiasHabilesSoloFinDeSemana(DateTime desde, int dias)
    {
        var fecha = desde;
        var sumados = 0;
        while (sumados < dias)
        {
            fecha = fecha.AddDays(1);
            if (fecha.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                sumados++;
        }
        return fecha;
    }

    [Fact]
    public void CalcularFechaLimite_ConFestivoColombianoDentroDeLaVentana_NoLoExcluye()
    {
        // Entrega un viernes 17 de julio de 2026: los 5 días hábiles siguientes (lunes 20 a viernes 24)
        // incluyen el 20 de julio (Día de la Independencia), que el calculador no reconoce como festivo.
        var entrega = new DateTime(2026, 7, 17, 14, 0, 0, DateTimeKind.Utc);

        var limite = PlazoRetractoCalculator.CalcularFechaLimite(entrega);

        var limiteEsperadoSoloFinDeSemana = SumarDiasHabilesSoloFinDeSemana(entrega, 5);
        Assert.Equal(limiteEsperadoSoloFinDeSemana, limite);
        Assert.Equal(new DateTime(2026, 7, 24, 14, 0, 0, DateTimeKind.Utc), limite);
    }

    [Fact]
    public void CalcularFechaLimite_SaltaSabadoYDomingoPeroNoElFestivoQueCaeEntreSemana()
    {
        var entrega = new DateTime(2026, 7, 17, 9, 0, 0, DateTimeKind.Utc); // viernes
        var limite = PlazoRetractoCalculator.CalcularFechaLimite(entrega);

        // Si excluyera el festivo del lunes 20, el límite caería el sábado 25 (o el lunes 27 hábil) —
        // en cambio, cae el viernes 24: el 20 de julio contó como un día hábil más.
        Assert.Equal(DayOfWeek.Friday, limite.DayOfWeek);
        Assert.Equal(24, limite.Day);
    }
}
