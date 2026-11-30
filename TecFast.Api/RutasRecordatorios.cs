using System.Security.Cryptography;
using System.Text;
using TecFast.Application;

namespace TecFast.Api;

internal static class RutasRecordatorios
{
    public static void MapearRutasRecordatorios(this WebApplication app)
    {
        app.MapPost("/api/internal/reminders/plan", async (HttpContext context,
            IConfiguration configuration, ICorreoTransaccional correo, IPlanificadorRecordatorios reminders) =>
        {
            var expected = configuration["REMINDER_JOB_TOKEN"];
            if (string.IsNullOrWhiteSpace(expected))
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            var provided = context.Request.Headers["X-Reminder-Token"].ToString();
            var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
            var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
            if (!CryptographicOperations.FixedTimeEquals(expectedHash, providedHash))
                return Results.Unauthorized();
            if (!correo.EstaConfigurado)
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            var processed = await reminders.ProcesarPendientesAsync(context.RequestAborted);
            return Results.Ok(new { processed });
        });
    }
}
