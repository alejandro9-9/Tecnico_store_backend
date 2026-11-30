using TecFast.Application;

namespace TecFast.Api;

internal static class RutasAdministracion
{
    public static void MapearRutasAdministracion(this WebApplication app)
    {
        var group = app.MapGroup("/api/admin")
            .AddEndpointFilter(new FiltroToken("X-Admin-Token", "ADMIN_TOKEN", "admin"));
        group.MapGet("/appointments", (IServicioAdministracion admin) => Results.Ok(admin.ObtenerCitas()));
        group.MapGet("/revenue", (IServicioAdministracion admin) => Results.Ok(admin.ObtenerIngresos()));
        group.MapGet("/model-prices", (IServicioAdministracion admin) => Results.Ok(admin.ObtenerPreciosModelo()));
        group.MapPut("/model-prices", (ActualizarPrecioReparacionModelo request, IServicioAdministracion admin) =>
            Http.Convertir(admin.GuardarPrecioModelo(request)));
        group.MapGet("/blocks", (IServicioAdministracion admin) => Results.Ok(admin.ObtenerBloqueos()));
        group.MapPost("/blocks", (NuevoBloqueHorario request, IServicioAdministracion admin) =>
            Http.Convertir(admin.CrearBloqueo(request), value => $"/api/admin/blocks/{value.Id}"));
        group.MapDelete("/blocks/{blockId:guid}", (Guid blockId, IServicioAdministracion admin) =>
        {
            var result = admin.EliminarBloqueo(blockId);
            return result.Succeeded ? Results.NoContent() : Results.NotFound(new { detail = result.Error });
        });
        group.MapGet("/users", (string? search, string? role, int? page, int? pageSize, IServicioUsuarios users) =>
            !string.IsNullOrWhiteSpace(role) && role is not ("client" or "staff" or "admin")
                ? Results.Json(new { detail = "El rol debe ser cliente, técnico o administrador." }, statusCode: 422)
                : Results.Ok(users.Buscar(search, role, page ?? 1, pageSize ?? 10)));
        group.MapPatch("/users/{userId:guid}/role", (Guid userId, CambiarRolUsuario request,
            IServicioUsuarios users, IServicioIdentidad identity, HttpContext context) =>
            Http.Convertir(users.CambiarRol(userId, request.Role, identity.ObtenerUsuario(RutasIdentidad.LeerBearer(context))?.Id)));
        group.MapPatch("/users/{userId:guid}/block", (Guid userId, CambiarBloqueoUsuario request,
            IServicioUsuarios users, IServicioIdentidad identity, HttpContext context) =>
            Http.Convertir(users.CambiarBloqueo(userId, request.IsBlocked, identity.ObtenerUsuario(RutasIdentidad.LeerBearer(context))?.Id)));
    }
}
