using TecFast.Application;

namespace TecFast.Api;

internal static class RutasPublicas
{
    public static void MapearRutasPublicas(this WebApplication app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "tecfast-api" }));
        app.MapGet("/api/services", (IServicioCatalogo catalog) => Results.Ok(catalog.ObtenerServicios()));
        app.MapGet("/api/symptoms", (IServicioCatalogo catalog) => Results.Ok(catalog.ObtenerSintomas()));
        app.MapGet("/api/models", (IServicioCatalogo catalog) => Results.Ok(catalog.ObtenerModelos()));
        app.MapPost("/api/chat", (SolicitudChat request, IServicioCotizaciones quotes) => Http.Convertir(quotes.CrearCotizacion(request)));
        app.MapPost("/api/appointments", async (NuevaCita request, IServicioCitas appointments,
            IServicioIdentidad identity, INotificadorCitas notifier, HttpContext context) =>
        {
            var authorization = context.Request.Headers.Authorization.ToString();
            var user = string.IsNullOrEmpty(authorization) ? null : identity.ObtenerUsuario(RutasIdentidad.LeerBearer(context));
            if (!string.IsNullOrEmpty(authorization) && user is null) return Results.Unauthorized();
            var result = appointments.Crear(request, user?.Id);
            if (result.Succeeded && user is not null)
                await notifier.EnviarAsync(result.Value!.Id, "Recibimos tu solicitud de cita");
            return Http.Convertir(result, appointment => $"/api/appointments/{appointment.Id}");
        });
    }
}
