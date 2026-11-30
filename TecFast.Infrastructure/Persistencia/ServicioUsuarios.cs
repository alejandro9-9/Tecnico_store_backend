using Microsoft.EntityFrameworkCore;
using TecFast.Application;
using TecFast.Domain.Entidades;

namespace TecFast.Infrastructure.Persistencia;

public sealed class ServicioUsuarios(ContextoTecFast db) : IServicioUsuarios
{
    public PaginaUsuarios Buscar(string? search, string? role, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = db.Usuarios.AsNoTracking().AsQueryable();
        var term = search?.Trim();
        if (!string.IsNullOrWhiteSpace(term))
        {
            term = term.Length > 100 ? term[..100] : term;
            query = query.Where(user => EF.Functions.ILike(user.Email, $"%{term}%") ||
                EF.Functions.ILike(user.Name, $"%{term}%"));
        }
        if (!string.IsNullOrWhiteSpace(role)) query = query.Where(user => user.Role == role);
        var total = query.Count();
        page = Math.Min(page, Math.Max(1, (total + pageSize - 1) / pageSize));
        var items = query.OrderByDescending(user => user.CreatedAt).ThenBy(user => user.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToList().Select(ToResponse).ToList();
        return new PaginaUsuarios(items, total, page, pageSize);
    }

    public ResultadoOperacion<CuentaAdministrada> CambiarRol(Guid userId, string role, Guid? actorId)
    {
        if (role is not ("client" or "staff" or "admin"))
            return ResultadoOperacion<CuentaAdministrada>.Fail(422, "El rol debe ser cliente, técnico o administrador.");
        var user = db.Usuarios.Find(userId);
        if (user is null) return ResultadoOperacion<CuentaAdministrada>.Fail(404, "No se encontró el usuario.");
        if (user.Role == role) return ResultadoOperacion<CuentaAdministrada>.Ok(ToResponse(user));
        if (user.Id == actorId && user.Role == "admin" && role != "admin")
            return ResultadoOperacion<CuentaAdministrada>.Fail(409, "No puedes retirarte tu propio rol de administrador.");
        if (user.Role == "admin" && role != "admin" && EsUltimoAdminActivo())
            return ResultadoOperacion<CuentaAdministrada>.Fail(409, "Debe quedar al menos un administrador activo.");
        user.CambiarRol(role);
        db.SaveChanges();
        return ResultadoOperacion<CuentaAdministrada>.Ok(ToResponse(user));
    }

    public ResultadoOperacion<CuentaAdministrada> CambiarBloqueo(Guid userId, bool blocked, Guid? actorId)
    {
        var user = db.Usuarios.Find(userId);
        if (user is null) return ResultadoOperacion<CuentaAdministrada>.Fail(404, "No se encontró el usuario.");
        if (user.IsBlocked == blocked) return ResultadoOperacion<CuentaAdministrada>.Ok(ToResponse(user));
        if (blocked && user.Id == actorId)
            return ResultadoOperacion<CuentaAdministrada>.Fail(409, "No puedes bloquear tu propia cuenta.");
        if (blocked && user.Role == "admin" && EsUltimoAdminActivo())
            return ResultadoOperacion<CuentaAdministrada>.Fail(409, "Debe quedar al menos un administrador activo.");
        user.CambiarBloqueo(blocked);
        if (blocked) db.SesionesUsuario.Where(session => session.UserId == userId).ExecuteDelete();
        db.SaveChanges();
        return ResultadoOperacion<CuentaAdministrada>.Ok(ToResponse(user));
    }

    private bool EsUltimoAdminActivo() => db.Usuarios.Count(user => user.Role == "admin" && !user.IsBlocked) <= 1;
    private static CuentaAdministrada ToResponse(Usuario user) => new(user.Id, user.Name, user.Email,
        user.Role, user.IsBlocked, user.GoogleSubject is null ? "email" : "google", user.CreatedAt);
}
