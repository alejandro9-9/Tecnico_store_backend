using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TecFast.Application;

namespace TecFast.Infrastructure.Persistencia;

public sealed class NotificadorCitas(ContextoTecFast db, ICorreoTransaccional correo,
    ILogger<NotificadorCitas> logger) : INotificadorCitas
{
    public async Task EnviarAsync(Guid citaId, EventoCita evento, CancellationToken cancellationToken = default)
    {
        if (!correo.EstaConfigurado) return;
        try
        {
            var cita = await db.Citas.AsNoTracking().Where(x => x.Id == citaId)
                .Select(x => new { x.Id, x.UserId, x.CustomerName, x.CustomerEmail, x.Brand, x.Model, x.Issue, x.ScheduledAt,
                    Tecnico = x.Technician == null ? null : x.Technician.Name, x.FinalPrice, x.ServiceDetail })
                .FirstOrDefaultAsync(cancellationToken);
            if (cita is null) return;
            string? destinatario;
            string nombreCompleto;
            if (cita.UserId is { } userId)
            {
                var user = await db.Usuarios.AsNoTracking().Where(x => x.Id == userId && !x.IsBlocked)
                    .Select(x => new { x.Email, x.Name }).FirstOrDefaultAsync(cancellationToken);
                if (user is null) return;
                destinatario = user.Email;
                nombreCompleto = user.Name;
            }
            else
            {
                destinatario = cita.CustomerEmail;
                nombreCompleto = cita.CustomerName;
            }
            if (string.IsNullOrWhiteSpace(destinatario)) return;
            var fecha = cita.ScheduledAt.ToOffset(TimeSpan.FromHours(-5)).ToString("dd/MM/yyyy 'a las' HH:mm");
            var nombre = nombreCompleto.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? nombreCompleto;
            var datos = $"\n\nCita: #{cita.Id}\nEquipo: {cita.Brand} {cita.Model}\nServicio: {cita.Issue}\nFecha y hora: {fecha} (Perú).";
            var (asunto, mensaje) = evento switch
            {
                EventoCita.Solicitada => ("Recibimos tu solicitud de cita", $"Hola {nombre}, recibimos tu solicitud. Un técnico confirmará si el horario está disponible.{datos}"),
                EventoCita.Vinculada => ("Tu cita ya está en tu cuenta", $"Hola {nombre}, vinculamos tu cita a tu cuenta. Puedes seguir sus cambios en Mis citas.{datos}"),
                EventoCita.Confirmada => ("¡Tu cita en TecFast está confirmada!", $"Hola {nombre}, el técnico {cita.Tecnico ?? "asignado"} tomó tu solicitud y confirmó tu cita. Te esperamos para revisar tu equipo.{datos}"),
                EventoCita.Rechazada => ("No pudimos confirmar el horario de tu cita", $"Hola {nombre}, lamentamos informarte que el técnico no pudo confirmar el horario solicitado. Comunícate con el taller para coordinar otro momento.{datos}"),
                EventoCita.Completada => ("¡Gracias por elegir TecFast!", $"Hola {nombre}, tu reparación ya finalizó. ¡Gracias por preferirnos y confiar en TecFast! Esperamos que tu equipo funcione muy bien.\n\nTrabajo realizado: {cita.ServiceDetail}\nPrecio final: S/ {cita.FinalPrice?.ToString("N2", CultureInfo.GetCultureInfo("es-PE"))}.{datos}"),
                EventoCita.SinReparacion => ("Tu cita terminó sin reparación", $"Hola {nombre}, cerramos tu cita sin realizar la reparación. Gracias por visitarnos; si necesitas ayuda más adelante, estaremos a tu disposición.{datos}"),
                _ => throw new ArgumentOutOfRangeException(nameof(evento))
            };
            await correo.EnviarAsync(destinatario, nombreCompleto, asunto,
                mensaje + "\n\nIngresa a TecFast para consultar el estado de tus citas.", cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogError(error, "No se pudo enviar el aviso de la cita {CitaId}.", citaId);
        }
    }
}
