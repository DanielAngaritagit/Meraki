namespace ECommerce.Tests.TestDoubles;

/// <summary>
/// Reloj de prueba con una hora fija, para que los tests que dependen de "ahora" no cambien de
/// resultado según el día u hora en que corran (el CI corre en UTC y a veces en fin de semana).
/// </summary>
public class RelojFijo : TimeProvider
{
    private readonly DateTimeOffset _ahora;

    public RelojFijo(DateTime ahoraUtc) => _ahora = new DateTimeOffset(DateTime.SpecifyKind(ahoraUtc, DateTimeKind.Utc));

    public override DateTimeOffset GetUtcNow() => _ahora;
}
