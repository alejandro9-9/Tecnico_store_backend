using TecFast.Domain;

namespace TecFast.Application;

public sealed class ServicioCitas(
    IRepositorioCitas appointments,
    IRepositorioCotizaciones quotes,
    IRepositorioCatalogoReparaciones catalog,
    IServicioDisponibilidad availability) : IServicioCitas
{
    private const string HorarioAtencion = "El horario de atención es de lunes a sábado de 9:00 a 21:00 y domingos de 11:00 a 13:00 (hora de Perú). Cada cita dura una hora.";

    public ResultadoOperacion<RespuestaCita> Crear(NuevaCita request, Guid? userId = null)
    {
        if (string.IsNullOrWhiteSpace(request.CustomerName) || request.CustomerName.Trim().Length < 2 || request.CustomerName.Length > 120)
            return ResultadoOperacion<RespuestaCita>.Fail(422, "Indica el nombre del cliente.");
        if (string.IsNullOrWhiteSpace(request.CustomerPhone) || request.CustomerPhone.Length < 7 || request.CustomerPhone.Length > 30)
            return ResultadoOperacion<RespuestaCita>.Fail(422, "Indica un número de celular válido.");
        if (string.IsNullOrWhiteSpace(request.Brand) || string.IsNullOrWhiteSpace(request.Model) || string.IsNullOrWhiteSpace(request.Issue))
            return ResultadoOperacion<RespuestaCita>.Fail(422, "Completa el teléfono y la reparación antes de solicitar la cita.");

        var scheduled = PoliticaCitas.ConvertirHoraLima(request.ScheduledAt);
        if (scheduled <= PoliticaCitas.ConvertirHoraLima(DateTimeOffset.UtcNow))
            return ResultadoOperacion<RespuestaCita>.Fail(422, "La fecha y hora de la cita deben ser futuras.");
        if (!PoliticaCitas.EstaDentroDelHorario(scheduled, scheduled.AddHours(1)))
            return ResultadoOperacion<RespuestaCita>.Fail(422, HorarioAtencion);
        var brand = request.Brand.Trim(); var model = request.Model.Trim(); var issue = request.Issue.Trim();
        if (request.QuoteId is Guid quoteId)
        {
            var quote = quotes.ObtenerCotizacionParaCita(quoteId);
            if (quote is null) return ResultadoOperacion<RespuestaCita>.Fail(404, "No se encontró la cotización asociada.");
            if (quote.Status is not (EstadoCotizacion.Estimate or EstadoCotizacion.ManualReview))
                return ResultadoOperacion<RespuestaCita>.Fail(409, "Completa primero la información del teléfono y la reparación antes de solicitar una cita.");
            var quoteService = catalog.BuscarNombreServicio(quote.IssueCode);
            if (quote.Brand is null || quote.Model is null || quote.IssueCode is null || quoteService is null)
                return ResultadoOperacion<RespuestaCita>.Fail(409, "La cotización no tiene un teléfono y una reparación identificados. Vuelve al chat para completar esos datos.");
            brand = quote.Brand; model = quote.Model; issue = quoteService;
        }

        if (availability.Validar(scheduled, scheduled.AddHours(1)) is { } error)
            return ResultadoOperacion<RespuestaCita>.Fail(409, error);
        return ResultadoOperacion<RespuestaCita>.Created(appointments.Crear(request, brand, model, issue, scheduled.ToUniversalTime(), userId));
    }

    public IReadOnlyList<RespuestaCita> ObtenerDelCliente(Guid userId) => appointments.ObtenerDelCliente(userId);

    public bool Reclamar(Guid appointmentId, string claimToken, Guid userId) =>
        appointments.Reclamar(appointmentId, claimToken, userId);

    public IReadOnlyList<RespuestaCita> ObtenerParaTecnico(Guid technicianId) => appointments.ObtenerParaTecnico(technicianId);

    public ResultadoOperacion<RespuestaCita> TomarSolicitud(Guid id, Guid technicianId)
    {
        var appointment = appointments.ObtenerCita(id, includePrice: false);
        if (appointment is null) return ResultadoOperacion<RespuestaCita>.Fail(404, "No se encontró la cita.");
        if (!appointments.TomarSolicitudPendiente(id, technicianId))
            return ResultadoOperacion<RespuestaCita>.Fail(409, "La solicitud ya fue tomada o tienes otra cita en ese horario.");
        return ResultadoOperacion<RespuestaCita>.Ok(appointments.ObtenerCita(id, includePrice: false)!);
    }

    public ResultadoOperacion<RespuestaCita> LiberarSolicitud(Guid id, Guid technicianId)
    {
        var appointment = appointments.ObtenerCita(id, includePrice: false);
        if (appointment is null) return ResultadoOperacion<RespuestaCita>.Fail(404, "No se encontró la cita.");
        if (!appointments.LiberarSolicitudPendiente(id, technicianId))
            return ResultadoOperacion<RespuestaCita>.Fail(409, "Solo el técnico asignado puede liberar una solicitud pendiente.");
        return ResultadoOperacion<RespuestaCita>.Ok(appointments.ObtenerCita(id, includePrice: false)!);
    }

    public ResultadoOperacion<RespuestaCita> DecidirDisponibilidad(Guid id, string status, Guid technicianId)
    {
        if (!Estados.TryParseCita(status, out var parsedStatus) || parsedStatus is not (EstadoCita.Confirmed or EstadoCita.Cancelled))
            return ResultadoOperacion<RespuestaCita>.Fail(422, "El técnico solo puede confirmar o rechazar la disponibilidad.");
        var appointment = appointments.ObtenerCita(id, includePrice: false);
        if (appointment is null) return ResultadoOperacion<RespuestaCita>.Fail(404, "No se encontró la cita.");
        if (appointment.Status != EstadoCita.Requested)
            return ResultadoOperacion<RespuestaCita>.Fail(409, "Solo se puede decidir la disponibilidad de solicitudes pendientes.");
        if (appointment.TechnicianId != technicianId)
            return ResultadoOperacion<RespuestaCita>.Fail(409, "Primero debes tomar esta solicitud para decidir su disponibilidad.");
        if (parsedStatus == EstadoCita.Confirmed)
        {
            var start = PoliticaCitas.ConvertirHoraLima(appointment.ScheduledAt);
            if (!PoliticaCitas.EstaDentroDelHorario(start, start.AddHours(1)))
                return ResultadoOperacion<RespuestaCita>.Fail(409, HorarioAtencion);
            if (availability.Validar(start, start.AddHours(1), id) is { } error)
                return ResultadoOperacion<RespuestaCita>.Fail(409, error);
        }
        if (!appointments.ActualizarEstadoPendiente(id, technicianId, parsedStatus))
            return ResultadoOperacion<RespuestaCita>.Fail(409, "La solicitud ya cambió de estado o fue liberada.");
        return ResultadoOperacion<RespuestaCita>.Ok(appointments.ObtenerCita(id, includePrice: false)!);
    }

    public ResultadoOperacion<RespuestaCita> CerrarServicio(Guid id, CerrarServicioCita request, Guid technicianId)
    {
        if (request.FinalPrice <= 0 || request.FinalPrice > 99999999.99m ||
            decimal.Round(request.FinalPrice, 2) != request.FinalPrice)
            return ResultadoOperacion<RespuestaCita>.Fail(422, "Indica un precio final válido en soles, con hasta dos decimales.");
        var detail = request.ServiceDetail?.Trim();
        if (string.IsNullOrWhiteSpace(detail) || detail.Length < 5 || detail.Length > 1000)
            return ResultadoOperacion<RespuestaCita>.Fail(422, "Describe el servicio realizado (entre 5 y 1000 caracteres).");
        var appointment = appointments.ObtenerCita(id, includePrice: false);
        if (appointment is null) return ResultadoOperacion<RespuestaCita>.Fail(404, "No se encontró la cita.");
        if (appointment.TechnicianId != technicianId || appointment.Status != EstadoCita.Confirmed)
            return ResultadoOperacion<RespuestaCita>.Fail(409, "Solo el técnico asignado puede cerrar una cita confirmada.");
        if (!appointments.CerrarServicioConfirmado(id, technicianId, request.FinalPrice, detail))
            return ResultadoOperacion<RespuestaCita>.Fail(409, "El servicio ya fue cerrado o cambió de estado.");
        return ResultadoOperacion<RespuestaCita>.Ok(appointments.ObtenerCita(id, includePrice: false)!);
    }

    public ResultadoOperacion<RespuestaCita> CerrarSinServicio(Guid id, CerrarSinServicioCita request, Guid technicianId)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length < 5 || reason.Length > 1000)
            return ResultadoOperacion<RespuestaCita>.Fail(422, "Indica por qué no se realizó la reparación (entre 5 y 1000 caracteres).");
        var appointment = appointments.ObtenerCita(id, includePrice: false);
        if (appointment is null) return ResultadoOperacion<RespuestaCita>.Fail(404, "No se encontró la cita.");
        if (appointment.TechnicianId != technicianId || appointment.Status != EstadoCita.Confirmed)
            return ResultadoOperacion<RespuestaCita>.Fail(409, "Solo el técnico asignado puede cerrar una cita confirmada sin servicio.");
        if (!appointments.CerrarSinServicioConfirmado(id, technicianId, reason))
            return ResultadoOperacion<RespuestaCita>.Fail(409, "La cita ya fue cerrada o cambió de estado.");
        return ResultadoOperacion<RespuestaCita>.Ok(appointments.ObtenerCita(id, includePrice: false)!);
    }
}
