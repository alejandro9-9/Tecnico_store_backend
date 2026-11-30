using Google.Apis.Auth;
using TecFast.Application;
using TecFast.Infrastructure.Persistencia;

namespace TecFast.Api;

internal static class RutasIdentidad
{
    internal sealed record CredencialGoogle(string Credential);

    public static void MapearRutasIdentidad(this WebApplication app)
    {
        app.MapPost("/api/auth/google", async (CredencialGoogle request, IConfiguration config,
            IServicioIdentidad identity, HttpContext context) =>
        {
            var clientId = config["GOOGLE_CLIENT_ID"];
            if (string.IsNullOrWhiteSpace(clientId))
                return Results.Problem("Google Auth no está configurado.", statusCode: 503);
            if (string.IsNullOrWhiteSpace(request.Credential) || request.Credential.Length > 10000)
                return Results.BadRequest(new { detail = "Credencial de Google inválida." });

            try
            {
                var payload = await GoogleJsonWebSignature.ValidateAsync(request.Credential,
                    new GoogleJsonWebSignature.ValidationSettings { Audience = [clientId] });
                if (!payload.EmailVerified || string.IsNullOrWhiteSpace(payload.Subject) ||
                    string.IsNullOrWhiteSpace(payload.Email))
                    return Results.Unauthorized();
                context.Response.Headers.CacheControl = "no-store";
                return Results.Ok(identity.IniciarConGoogle(payload.Subject, payload.Email,
                    string.IsNullOrWhiteSpace(payload.Name) ? payload.Email : payload.Name));
            }
            catch (InvalidJwtException)
            {
                return Results.Unauthorized();
            }
            catch (AccesoBloqueadoException)
            {
                return Results.Json(new { detail = "Esta cuenta está bloqueada. Contacta al taller." }, statusCode: 403);
            }
            catch (CuentaExistenteException error)
            {
                return Results.Json(new { detail = error.Message }, statusCode: 409);
            }
        }).RequireRateLimiting("account-access");

        app.MapPost("/api/auth/register", (RegistroCorreo request, IServicioIdentidad identity, HttpContext context) =>
        {
            try
            {
                context.Response.Headers.CacheControl = "no-store";
                return Results.Ok(identity.RegistrarConCorreo(request));
            }
            catch (DatosCuentaInvalidosException error) { return Results.Json(new { detail = error.Message }, statusCode: 422); }
            catch (CuentaExistenteException error) { return Results.Json(new { detail = error.Message }, statusCode: 409); }
        }).RequireRateLimiting("account-access");

        app.MapPost("/api/auth/email", (AccesoCorreo request, IServicioIdentidad identity, HttpContext context) =>
        {
            try
            {
                context.Response.Headers.CacheControl = "no-store";
                return Results.Ok(identity.IniciarConCorreo(request));
            }
            catch (DatosCuentaInvalidosException) { return Results.Unauthorized(); }
            catch (CredencialesInvalidasException) { return Results.Unauthorized(); }
            catch (AccesoBloqueadoException)
            {
                return Results.Json(new { detail = "Esta cuenta está bloqueada. Contacta al taller." }, statusCode: 403);
            }
        }).RequireRateLimiting("account-access");

        app.MapPost("/api/auth/password/forgot", async (SolicitudRecuperacion request,
            IServicioRecuperacion recovery, ICorreoTransaccional correo, HttpContext context,
            CancellationToken cancellationToken) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            if (!correo.EstaConfigurado || !recovery.EstaConfigurado)
                return Results.Json(new { detail = "La recuperación por correo todavía no está configurada." }, statusCode: 503);
            await recovery.SolicitarAsync(request.Email, cancellationToken);
            return Results.Ok(new { message = "Si existe una cuenta con contraseña para ese correo, recibirás un código de seis dígitos." });
        }).RequireRateLimiting("password-recovery");

        app.MapPost("/api/auth/password/reset", (RestablecerPassword request,
            IServicioRecuperacion recovery, HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            if (!recovery.EstaConfigurado)
                return Results.Json(new { detail = "La recuperación por correo todavía no está configurada." }, statusCode: 503);
            try
            {
                return recovery.Restablecer(request.Email, request.Code, request.Password) ? Results.NoContent() :
                    Results.Json(new { detail = "El código no es válido, venció o agotó sus intentos. Solicita uno nuevo." }, statusCode: 400);
            }
            catch (DatosCuentaInvalidosException error)
            {
                return Results.Json(new { detail = error.Message }, statusCode: 422);
            }
        }).RequireRateLimiting("password-recovery");

        app.MapGet("/api/auth/me", (HttpContext context, IServicioIdentidad identity) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return identity.ObtenerUsuario(LeerBearer(context)) is { } user ? Results.Ok(user) : Results.Unauthorized();
        });

        app.MapPost("/api/auth/logout", (HttpContext context, IServicioIdentidad identity) =>
        {
            var token = LeerBearer(context);
            if (token is null) return Results.Unauthorized();
            identity.CerrarSesion(token);
            return Results.NoContent();
        });

        app.MapGet("/api/me/appointments", (HttpContext context, IServicioIdentidad identity,
            IServicioCitas appointments) =>
        {
            var user = identity.ObtenerUsuario(LeerBearer(context));
            return user is null ? Results.Unauthorized() : Results.Ok(appointments.ObtenerDelCliente(user.Id));
        });

        app.MapPost("/api/me/appointments/claim", async (ReclamarCita request, HttpContext context,
            IServicioIdentidad identity, IServicioCitas appointments, INotificadorCitas notifier,
            IPlanificadorRecordatorios reminders) =>
        {
            var user = identity.ObtenerUsuario(LeerBearer(context));
            if (user is null) return Results.Unauthorized();
            if (!appointments.Reclamar(request.AppointmentId, request.ClaimToken ?? "", user.Id))
                return Results.Json(new { detail = "No se pudo vincular esta cita con tu cuenta." }, statusCode: 409);
            await reminders.CancelarCitaAsync(request.AppointmentId);
            await notifier.EnviarAsync(request.AppointmentId, EventoCita.Vinculada);
            await reminders.PlanificarCitaAsync(request.AppointmentId);
            return Results.NoContent();
        });
    }

    public static string? LeerBearer(HttpContext context)
    {
        var value = context.Request.Headers.Authorization.ToString();
        return value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? value[7..].Trim() : null;
    }
}
