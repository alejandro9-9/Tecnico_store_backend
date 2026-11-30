using TecFast.Application;

namespace TecFast.Api;

internal static class RutasTecnico
{
    public static void MapearRutasTecnico(this WebApplication app)
    {
        var group = app.MapGroup("/api/staff")
            .AddEndpointFilter(new FiltroTecnicoCuenta());
        group.MapGet("/appointments", (HttpContext context, IServicioCitas appointments) =>
            Results.Ok(appointments.ObtenerParaTecnico(FiltroTecnicoCuenta.ObtenerId(context))));
        group.MapPost("/appointments/{appointmentId:guid}/claim", (Guid appointmentId, HttpContext context,
            IServicioCitas appointments) =>
            Http.Convertir(appointments.TomarSolicitud(appointmentId, FiltroTecnicoCuenta.ObtenerId(context))));
        group.MapPost("/appointments/{appointmentId:guid}/release", (Guid appointmentId, HttpContext context,
            IServicioCitas appointments) =>
            Http.Convertir(appointments.LiberarSolicitud(appointmentId, FiltroTecnicoCuenta.ObtenerId(context))));
        group.MapPatch("/appointments/{appointmentId:guid}", async (Guid appointmentId, ActualizarDisponibilidadCita request,
            HttpContext context, IServicioCitas appointments, INotificadorCitas notifier,
            IPlanificadorRecordatorios reminders) =>
        {
            var result = appointments.DecidirDisponibilidad(appointmentId, request.Status, FiltroTecnicoCuenta.ObtenerId(context));
            if (result.Succeeded)
            {
                var confirmed = result.Value!.Status == TecFast.Domain.EstadoCita.Confirmed;
                await notifier.EnviarAsync(appointmentId, confirmed ? EventoCita.Confirmada : EventoCita.Rechazada);
                if (confirmed) await reminders.PlanificarCitaAsync(appointmentId);
            }
            return Http.Convertir(result);
        });
        group.MapPost("/appointments/{appointmentId:guid}/complete", async (Guid appointmentId, CerrarServicioCita request,
            HttpContext context, IServicioCitas appointments, INotificadorCitas notifier,
            IPlanificadorRecordatorios reminders) =>
        {
            var result = appointments.CerrarServicio(appointmentId, request, FiltroTecnicoCuenta.ObtenerId(context));
            if (result.Succeeded)
            {
                await reminders.CancelarCitaAsync(appointmentId);
                await notifier.EnviarAsync(appointmentId, EventoCita.Completada);
            }
            return Http.Convertir(result);
        });
        group.MapPost("/appointments/{appointmentId:guid}/close-without-service", async (Guid appointmentId,
            CerrarSinServicioCita request, HttpContext context, IServicioCitas appointments, INotificadorCitas notifier,
            IPlanificadorRecordatorios reminders) =>
        {
            var result = appointments.CerrarSinServicio(appointmentId, request, FiltroTecnicoCuenta.ObtenerId(context));
            if (result.Succeeded)
            {
                await reminders.CancelarCitaAsync(appointmentId);
                await notifier.EnviarAsync(appointmentId, EventoCita.SinReparacion);
            }
            return Http.Convertir(result);
        });
    }
}

internal sealed class FiltroTecnicoCuenta : IEndpointFilter
{
    private const string TechnicianIdKey = "TecFast.TechnicianId";

    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var identity = http.RequestServices.GetRequiredService<IServicioIdentidad>();
        var user = identity.ObtenerUsuario(RutasIdentidad.LeerBearer(http));
        if (user is null) return ValueTask.FromResult<object?>(Results.Unauthorized());
        if (user.Role != "staff")
            return ValueTask.FromResult<object?>(Results.Json(new { detail = "Solo un técnico puede gestionar estas solicitudes." }, statusCode: 403));
        http.Items[TechnicianIdKey] = user.Id;
        return next(context);
    }

    public static Guid ObtenerId(HttpContext context) => (Guid)context.Items[TechnicianIdKey]!;
}
