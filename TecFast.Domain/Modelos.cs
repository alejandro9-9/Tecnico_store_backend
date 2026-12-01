namespace TecFast.Domain;

public sealed record ElementoServicio(string Code, string Name, string Notes);
public sealed record PrecioRegistrado(decimal Price, bool IsSimulated);
public sealed record ReglaSintoma(string Kind, string? IssueCode, int Priority, string[] Phrases,
    string Question, string Examples, string Answer = "", bool RequiresManualReview = false, string ManualReviewReply = "");

public static class PoliticaCitas
{
    public const decimal PorcentajeTecnico = 0.30m;
    public static decimal CalcularPagoTecnico(decimal finalPrice) =>
        decimal.Round(finalPrice * PorcentajeTecnico, 2, MidpointRounding.AwayFromZero);

    private static readonly HashSet<EstadoCita> ActiveStatuses = new()
    {
        EstadoCita.Scheduled, EstadoCita.Confirmed, EstadoCita.Arrived, EstadoCita.Diagnosing,
        EstadoCita.AwaitingApproval, EstadoCita.WaitingParts, EstadoCita.InRepair, EstadoCita.ReadyForPickup
    };

    public static bool EstaActiva(EstadoCita status) => ActiveStatuses.Contains(status);
    public static bool SeSuperponen(DateTimeOffset aStart, DateTimeOffset aEnd, DateTimeOffset bStart, DateTimeOffset bEnd)
        => aStart < bEnd && bStart < aEnd;
    public static DateTimeOffset ConvertirHoraLima(DateTimeOffset value) => value.ToOffset(TimeSpan.FromHours(-5));

    public static bool EstaDentroDelHorario(DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        var inicio = ConvertirHoraLima(startsAt);
        var fin = ConvertirHoraLima(endsAt);
        if (fin <= inicio || inicio.Date != fin.Date) return false;

        var domingo = inicio.DayOfWeek == DayOfWeek.Sunday;
        var apertura = TimeSpan.FromHours(domingo ? 11 : 9);
        var cierre = TimeSpan.FromHours(domingo ? 13 : 21);
        return inicio.TimeOfDay >= apertura && fin.TimeOfDay <= cierre;
    }
}




