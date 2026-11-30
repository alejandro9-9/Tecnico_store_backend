namespace TecFast.Application;

public sealed record PerfilUsuario(Guid Id, string Name, string Email, string Role);
public sealed record SesionCreada(string Token, DateTimeOffset ExpiresAt, PerfilUsuario User);
public sealed record RegistroCorreo(string Name, string Email, string Password);
public sealed record AccesoCorreo(string Email, string Password);
public sealed record ReclamarCita(Guid AppointmentId, string ClaimToken);

public interface IServicioIdentidad
{
    SesionCreada IniciarConGoogle(string subject, string email, string name);
    SesionCreada RegistrarConCorreo(RegistroCorreo request);
    SesionCreada IniciarConCorreo(AccesoCorreo request);
    PerfilUsuario? ObtenerUsuario(string? token);
    void CerrarSesion(string token);
}
