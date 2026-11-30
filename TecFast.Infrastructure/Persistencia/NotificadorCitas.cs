using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TecFast.Application;

namespace TecFast.Infrastructure.Persistencia;

public sealed class NotificadorCitas(ContextoTecFast db, ICorreoTransaccional correo,
    ILogger<NotificadorCitas> logger) : INotificadorCitas
{
    public async Task EnviarAsync(Guid citaId, string motivo, CancellationToken cancellationToken = default)
    {
        if (!correo.EstaConfigurado) return;
        try
        {
            var cita = await db.Citas.AsNoTracking().Where(x => x.Id == citaId && x.UserId != null)
                .Select(x => new { x.Id, x.UserId, x.Brand, x.Model, x.Issue, x.ScheduledAt })
                .FirstOrDefaultAsync(cancellationToken);
            if (cita is null) return;
            var user = await db.Usuarios.AsNoTracking().Where(x => x.Id == cita.UserId && !x.IsBlocked)
                .Select(x => new { x.Email, x.Name }).FirstOrDefaultAsync(cancellationToken);
            if (user is null) return;
            var fecha = cita.ScheduledAt.ToOffset(TimeSpan.FromHours(-5)).ToString("dd/MM/yyyy 'a las' HH:mm");
            await correo.EnviarAsync(user.Email, user.Name, $"TecFast: {motivo}",
                $"Hola {user.Name},\n\n{motivo} para tu cita #{cita.Id}.\n" +
                $"Equipo: {cita.Brand} {cita.Model}\nServicio: {cita.Issue}\nHorario solicitado: {fecha} (Perú).\n\n" +
                "Ingresa a TecFast para consultar el estado de tus citas.", cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogError(error, "No se pudo enviar el aviso de la cita {CitaId}.", citaId);
        }
    }
}
