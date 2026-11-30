namespace TecFast.Application;

public sealed record CuentaAdministrada(Guid Id, string Name, string Email, string Role,
    bool IsBlocked, string Provider, DateTimeOffset CreatedAt);
public sealed record PaginaUsuarios(IReadOnlyList<CuentaAdministrada> Items, int Total, int Page, int PageSize);
public sealed record CambiarRolUsuario(string Role);
public sealed record CambiarBloqueoUsuario(bool IsBlocked);

public interface IServicioUsuarios
{
    PaginaUsuarios Buscar(string? search, string? role, int page, int pageSize);
    ResultadoOperacion<CuentaAdministrada> CambiarRol(Guid userId, string role, Guid? actorId);
    ResultadoOperacion<CuentaAdministrada> CambiarBloqueo(Guid userId, bool blocked, Guid? actorId);
}
