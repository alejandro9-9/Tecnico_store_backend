using TecFast.Domain;

namespace TecFast.Application;

public sealed record MensajeChat(string Role, string Content);
public sealed record SolicitudChat(IReadOnlyList<MensajeChat> Messages, string? Brand = null, string? Model = null);
public sealed record RespuestaCotizacion(Guid QuoteId, EstadoCotizacion Status, string Reply, string? Brand, string? Model,
    string? IssueCode, string? IssueName, decimal? MinPrice, decimal? MaxPrice, string Currency = "PEN",
    string Disclaimer = "La cotización final requiere confirmación técnica.", bool IsSimulated = false);
public sealed record RespuestaServicio(string Code, string Name, string Notes);
public sealed record RespuestaModeloCatalogo(string Brand, string Model, Dictionary<string, decimal> Prices);
public sealed record ActualizarPrecioReparacionModelo(string Brand, string Model, string RepairCode, decimal Price);
public sealed record RespuestaPrecioReparacionModeloAdmin(string Brand, string Model, string RepairCode, string RepairName,
    decimal Price, string Currency, string VerifiedOn);
public sealed record NuevaCita(Guid? QuoteId, string CustomerName, string CustomerPhone,
    string Brand, string Model, string Issue, DateTimeOffset ScheduledAt, string Notes = "",
    string? CustomerEmail = null);
public sealed record ActualizarDisponibilidadCita(string Status);
public sealed record CerrarServicioCita(decimal FinalPrice, string ServiceDetail);
public sealed record CerrarSinServicioCita(string Reason);
public sealed record RespuestaCita(Guid Id, Guid? QuoteId, string CustomerName, string CustomerPhone,
    string Brand, string Model, string Issue, DateTimeOffset ScheduledAt, EstadoCita Status, string Notes,
    DateTimeOffset CreatedAt, decimal? QuotePrice = null, bool QuoteIsSimulated = false, string? ClaimToken = null,
    Guid? TechnicianId = null, string? TechnicianName = null, decimal? FinalPrice = null,
    string? ServiceDetail = null, DateTimeOffset? CompletedAt = null, decimal? TechnicianShare = null);
public sealed record IngresosTecnico(Guid TechnicianId, string TechnicianName, int CompletedServices,
    decimal TotalIncome, decimal TechnicianShare);
public sealed record ResumenIngresos(decimal TotalIncome, decimal TechnicianPayouts, decimal WorkshopIncome,
    int CompletedServices, IReadOnlyList<IngresosTecnico> Technicians, IReadOnlyList<RespuestaCita> Services);
public sealed record NuevoBloqueHorario(DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    string Reason = "Horario no disponible");
public sealed record RespuestaBloqueHorario(Guid Id, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    string Reason, DateTimeOffset CreatedAt);
public sealed record ResultadoOperacion<T>(int StatusCode, T? Value = default, string? Error = null)
{
    public bool Succeeded => StatusCode is >= 200 and < 300;
    public static ResultadoOperacion<T> Ok(T value) => new(200, value);
    public static ResultadoOperacion<T> Created(T value) => new(201, value);
    public static ResultadoOperacion<T> Fail(int statusCode, string error) => new(statusCode, default, error);
}
public sealed record CotizacionParaCita(string? Brand, string? Model, string? IssueCode, EstadoCotizacion Status);

public interface IServicioCatalogo
{
    IReadOnlyList<RespuestaServicio> ObtenerServicios();
    IReadOnlyList<RespuestaModeloCatalogo> ObtenerModelos();
    IReadOnlyList<object> ObtenerSintomas();
}
public interface IServicioCotizaciones { ResultadoOperacion<RespuestaCotizacion> CrearCotizacion(SolicitudChat request); }
public interface IServicioCitas
{
    ResultadoOperacion<RespuestaCita> Crear(NuevaCita request, Guid? userId = null);
    IReadOnlyList<RespuestaCita> ObtenerDelCliente(Guid userId);
    bool Reclamar(Guid appointmentId, string claimToken, Guid userId);
    IReadOnlyList<RespuestaCita> ObtenerParaTecnico(Guid technicianId);
    ResultadoOperacion<RespuestaCita> TomarSolicitud(Guid id, Guid technicianId);
    ResultadoOperacion<RespuestaCita> LiberarSolicitud(Guid id, Guid technicianId);
    ResultadoOperacion<RespuestaCita> DecidirDisponibilidad(Guid id, string status, Guid technicianId);
    ResultadoOperacion<RespuestaCita> CerrarServicio(Guid id, CerrarServicioCita request, Guid technicianId);
    ResultadoOperacion<RespuestaCita> CerrarSinServicio(Guid id, CerrarSinServicioCita request, Guid technicianId);
}
public interface IServicioAdministracion
{
    IReadOnlyList<RespuestaCita> ObtenerCitas();
    ResumenIngresos ObtenerIngresos();
    IReadOnlyList<RespuestaPrecioReparacionModeloAdmin> ObtenerPreciosModelo();
    ResultadoOperacion<RespuestaPrecioReparacionModeloAdmin> GuardarPrecioModelo(ActualizarPrecioReparacionModelo request);
    IReadOnlyList<RespuestaBloqueHorario> ObtenerBloqueos();
    ResultadoOperacion<RespuestaBloqueHorario> CrearBloqueo(NuevoBloqueHorario request);
    ResultadoOperacion<bool> EliminarBloqueo(Guid id);
}




