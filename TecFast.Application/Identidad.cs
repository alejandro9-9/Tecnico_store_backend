namespace TecFast.Application;

public sealed record PerfilUsuario(Guid Id, string Name, string Email, string Role);
public sealed record SesionCreada(string Token, DateTimeOffset ExpiresAt, PerfilUsuario User);
public sealed record RegistroCorreo(string Name, string Email, string Password);
public sealed record AccesoCorreo(string Email, string Password);
public sealed record SolicitudRecuperacion(string Email);
public sealed record RestablecerPassword(string Email, string Code, string Password);
public sealed record ReclamarCita(Guid AppointmentId, string ClaimToken);
public enum EventoCita { Solicitada, Vinculada, Confirmada, Rechazada, Completada, SinReparacion }

public interface IServicioIdentidad
{
    SesionCreada IniciarConGoogle(string subject, string email, string name);
    SesionCreada RegistrarConCorreo(RegistroCorreo request);
    SesionCreada IniciarConCorreo(AccesoCorreo request);
    PerfilUsuario? ObtenerUsuario(string? token);
    void CerrarSesion(string token);
}

public interface ICorreoTransaccional
{
    bool EstaConfigurado { get; }
    Task EnviarAsync(string destinatario, string nombre, string asunto, string texto, CancellationToken cancellationToken = default);
    Task<string> ProgramarAsync(string destinatario, string nombre, string asunto, string texto,
        DateTimeOffset enviarEn, CancellationToken cancellationToken = default);
    Task CancelarProgramadoAsync(string messageId, CancellationToken cancellationToken = default);
}

public interface IServicioRecuperacion
{
    bool EstaConfigurado { get; }
    Task SolicitarAsync(string? email, CancellationToken cancellationToken = default);
    bool Restablecer(string? email, string? code, string? password);
}

public interface INotificadorCitas
{
    Task EnviarAsync(Guid citaId, EventoCita evento, CancellationToken cancellationToken = default);
}

public interface IPlanificadorRecordatorios
{
    Task PlanificarCitaAsync(Guid citaId, CancellationToken cancellationToken = default);
    Task CancelarCitaAsync(Guid citaId, CancellationToken cancellationToken = default);
    Task<int> ProcesarPendientesAsync(CancellationToken cancellationToken = default);
}
