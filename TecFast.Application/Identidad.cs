namespace TecFast.Application;

public sealed record PerfilUsuario(Guid Id, string Name, string Email, string Role);
public sealed record SesionCreada(string Token, DateTimeOffset ExpiresAt, PerfilUsuario User);

public interface IServicioIdentidad
{
    SesionCreada IniciarConGoogle(string subject, string email, string name);
    PerfilUsuario? ObtenerUsuario(string? token);
    void CerrarSesion(string token);
}
