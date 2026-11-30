using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TecFast.Application;
using TecFast.Domain;

namespace TecFast.Infrastructure.Persistencia;

public sealed class PlanificadorRecordatorios(ContextoTecFast db, ICorreoTransaccional correo,
    ILogger<PlanificadorRecordatorios> logger) : IPlanificadorRecordatorios
{
    // Brevo accepts scheduled messages at most 72 hours ahead. Keep a margin for clock drift.
    private static readonly TimeSpan VentanaProgramacion = TimeSpan.FromHours(70);
    private static readonly SemaphoreSlim Exclusividad = new(1, 1);

    public async Task PlanificarCitaAsync(Guid citaId, CancellationToken cancellationToken = default)
    {
        if (!correo.EstaConfigurado) return;
        await Exclusividad.WaitAsync(cancellationToken);
        try { await PlanificarSinBloqueoAsync(citaId, cancellationToken); }
        finally { Exclusividad.Release(); }
    }

    public async Task CancelarCitaAsync(Guid citaId, CancellationToken cancellationToken = default)
    {
        if (!correo.EstaConfigurado) return;
        await Exclusividad.WaitAsync(cancellationToken);
        try { await CancelarSinBloqueoAsync(citaId, cancellationToken); }
        finally { Exclusividad.Release(); }
    }

    public async Task<int> ProcesarPendientesAsync(CancellationToken cancellationToken = default)
    {
        if (!correo.EstaConfigurado) return 0;
        await Exclusividad.WaitAsync(cancellationToken);
        try
        {
            var ahora = DateTimeOffset.UtcNow;
            var limite = ahora.Add(VentanaProgramacion).AddHours(1);
            var cancelaciones = await db.Citas.AsNoTracking()
                .Where(x => x.ReminderMessageId != null && x.Status != EstadoCita.Confirmed)
                .OrderBy(x => x.ScheduledAt).Select(x => x.Id).Take(100).ToListAsync(cancellationToken);
            foreach (var id in cancelaciones)
                await CancelarSinBloqueoAsync(id, cancellationToken);

            var pendientes = await db.Citas.AsNoTracking()
                .Where(x => x.Status == EstadoCita.Confirmed && (x.UserId != null || x.CustomerEmail != null) &&
                    x.ScheduledAt > ahora && x.ScheduledAt <= limite &&
                    x.ReminderMessageId == null && x.ReminderSentAt == null)
                .OrderBy(x => x.ScheduledAt).Select(x => x.Id).Take(100).ToListAsync(cancellationToken);
            foreach (var id in pendientes)
                await PlanificarSinBloqueoAsync(id, cancellationToken);
            return pendientes.Count;
        }
        finally { Exclusividad.Release(); }
    }

    private async Task PlanificarSinBloqueoAsync(Guid citaId, CancellationToken cancellationToken)
    {
        try
        {
            var ahora = DateTimeOffset.UtcNow;
            var cita = await db.Citas.AsNoTracking().Where(x => x.Id == citaId &&
                x.Status == EstadoCita.Confirmed && (x.UserId != null || x.CustomerEmail != null) &&
                x.ScheduledAt > ahora && x.ReminderMessageId == null && x.ReminderSentAt == null)
                .Select(x => new { x.Id, x.UserId, x.CustomerName, x.CustomerEmail, x.Brand, x.Model, x.Issue, x.ScheduledAt })
                .FirstOrDefaultAsync(cancellationToken);
            if (cita is null) return;
            var enviarEn = cita.ScheduledAt.AddHours(-1);
            if (enviarEn > ahora.Add(VentanaProgramacion)) return;
            string? destinatario;
            string nombreCompleto;
            if (cita.UserId is { } userId)
            {
                var usuario = await db.Usuarios.AsNoTracking()
                    .Where(x => x.Id == userId && !x.IsBlocked)
                    .Select(x => new { x.Name, x.Email }).FirstOrDefaultAsync(cancellationToken);
                if (usuario is null) return;
                destinatario = usuario.Email;
                nombreCompleto = usuario.Name;
            }
            else
            {
                destinatario = cita.CustomerEmail;
                nombreCompleto = cita.CustomerName;
            }
            if (string.IsNullOrWhiteSpace(destinatario)) return;
            var nombre = nombreCompleto.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? nombreCompleto;
            var fecha = cita.ScheduledAt.ToOffset(TimeSpan.FromHours(-5)).ToString("dd/MM/yyyy 'a las' HH:mm");
            var texto = $"Hola {nombre}, te recordamos tu cita de TecFast para {cita.Brand} {cita.Model} " +
                $"({cita.Issue}) el {fecha} (hora de Perú). ¡Te esperamos!\n\nCita: #{cita.Id}";

            if (enviarEn <= ahora)
            {
                await correo.EnviarAsync(destinatario, nombreCompleto, "Tu cita en TecFast empieza pronto", texto, cancellationToken);
                await db.Citas.Where(x => x.Id == citaId && x.Status == EstadoCita.Confirmed &&
                    x.ReminderSentAt == null && x.ReminderMessageId == null)
                    .ExecuteUpdateAsync(x => x.SetProperty(c => c.ReminderSentAt, DateTimeOffset.UtcNow), cancellationToken);
            }
            else
            {
                var messageId = await correo.ProgramarAsync(destinatario, nombreCompleto,
                    "Tu cita en TecFast es en una hora", texto, enviarEn, cancellationToken);
                var updated = await db.Citas.Where(x => x.Id == citaId && x.Status == EstadoCita.Confirmed &&
                    x.ReminderSentAt == null && x.ReminderMessageId == null)
                    .ExecuteUpdateAsync(x => x.SetProperty(c => c.ReminderMessageId, messageId), cancellationToken);
                if (updated == 0) await correo.CancelarProgramadoAsync(messageId, cancellationToken);
            }
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogError(error, "No se pudo programar el recordatorio de la cita {CitaId}.", citaId);
        }
    }

    private async Task CancelarSinBloqueoAsync(Guid citaId, CancellationToken cancellationToken)
    {
        try
        {
            var messageId = await db.Citas.AsNoTracking().Where(x => x.Id == citaId)
                .Select(x => x.ReminderMessageId).FirstOrDefaultAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(messageId)) return;
            await correo.CancelarProgramadoAsync(messageId, cancellationToken);
            await db.Citas.Where(x => x.Id == citaId && x.ReminderMessageId == messageId)
                .ExecuteUpdateAsync(x => x.SetProperty(c => c.ReminderMessageId, (string?)null), cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogError(error, "No se pudo cancelar el recordatorio de la cita {CitaId}.", citaId);
        }
    }
}
