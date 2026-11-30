using TecFast.Domain;

namespace TecFast.Application.Abstracciones.Repositorios;

public interface IRepositorioCitas
{
    IReadOnlyList<RespuestaCita> ObtenerCitas(bool includePrice);
    IReadOnlyList<RespuestaCita> ObtenerParaTecnico(Guid technicianId);
    RespuestaCita? ObtenerCita(Guid id, bool includePrice);
    RespuestaCita Crear(NuevaCita request, string brand, string model, string issue, DateTimeOffset scheduledAt, Guid? userId);
    IReadOnlyList<RespuestaCita> ObtenerDelCliente(Guid userId);
    bool Reclamar(Guid appointmentId, string claimToken, Guid userId);
    bool TomarSolicitudPendiente(Guid id, Guid technicianId);
    bool LiberarSolicitudPendiente(Guid id, Guid technicianId);
    bool ActualizarEstadoPendiente(Guid id, Guid technicianId, EstadoCita status);
    bool CerrarServicioConfirmado(Guid id, Guid technicianId, decimal finalPrice, string serviceDetail);
    bool CerrarSinServicioConfirmado(Guid id, Guid technicianId, string reason);
    IReadOnlyList<RespuestaCita> ObtenerServiciosCerrados();
    bool ExisteConflictoActivo(DateTimeOffset startsAt, DateTimeOffset endsAt, Guid? excludeId = null);
}




