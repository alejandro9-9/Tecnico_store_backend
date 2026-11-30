using TecFast.Domain;

namespace TecFast.Tests;

public class HorarioAtencionTests
{
    [Theory]
    [InlineData(2026, 11, 30, 8, 0, false)]
    [InlineData(2026, 11, 30, 9, 0, true)]
    [InlineData(2026, 11, 30, 20, 0, true)]
    [InlineData(2026, 11, 30, 20, 30, false)]
    [InlineData(2026, 12, 5, 20, 0, true)]
    [InlineData(2026, 12, 6, 10, 0, false)]
    [InlineData(2026, 12, 6, 11, 0, true)]
    [InlineData(2026, 12, 6, 12, 0, true)]
    [InlineData(2026, 12, 6, 12, 30, false)]
    public void CitaDeUnaHoraDebeTerminarDentroDelHorario(int year, int month, int day,
        int hour, int minute, bool expected)
    {
        var start = new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.FromHours(-5));

        Assert.Equal(expected, PoliticaCitas.EstaDentroDelHorario(start, start.AddHours(1)));
        Assert.Equal(expected, PoliticaCitas.EstaDentroDelHorario(start.ToUniversalTime(), start.AddHours(1).ToUniversalTime()));
    }
}
