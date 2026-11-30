using System.Globalization;
using TecFast.Application;
using TecFast.Application.Abstracciones.Repositorios;
using TecFast.Domain;
using TecFast.Domain.Entidades;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace TecFast.Infrastructure.Persistencia;

public sealed class RepositorioCatalogoEf(ContextoTecFast db) : IRepositorioCatalogoReparaciones
{
    private ContextoTecFast Db { get; } = db;

    public IReadOnlyList<ElementoServicio> ObtenerServicios() => Db.ServiciosReparacion.AsNoTracking().OrderBy(x => x.Name)
        .Select(x => new ElementoServicio(x.Code, x.Name, x.Notes)).ToList();

    public IReadOnlyList<RespuestaModeloCatalogo> ObtenerModelos() => Db.ModelosDispositivo.AsNoTracking().Include(x => x.RepairPrices)
        .OrderBy(x => x.Brand).ThenBy(x => x.Model).ToList()
        .Select(x => new RespuestaModeloCatalogo(x.Brand, x.Model,
            x.RepairPrices.ToDictionary(p => p.RepairCode, p => p.Price, StringComparer.OrdinalIgnoreCase))).ToList();

    public ElementoServicio? BuscarServicio(string? code) => string.IsNullOrWhiteSpace(code) ? null :
        Db.ServiciosReparacion.AsNoTracking().Where(x => x.Code == code)
            .Select(x => new ElementoServicio(x.Code, x.Name, x.Notes)).FirstOrDefault();

    public IReadOnlyList<RespuestaPrecioReparacionModeloAdmin> ObtenerPreciosModelo() =>
        (from price in Db.PreciosReparacionModelo.AsNoTracking()
         join device in Db.ModelosDispositivo.AsNoTracking() on price.DeviceModelId equals device.Id
         join service in Db.ServiciosReparacion.AsNoTracking() on price.RepairCode equals service.Code
         orderby device.Brand, device.Model, service.Name
         select new RespuestaPrecioReparacionModeloAdmin(device.Brand, device.Model, price.RepairCode,
             service.Name, price.Price, price.Currency, price.VerifiedOn)).ToList();

    public string? BuscarNombreServicio(string? code) => string.IsNullOrWhiteSpace(code) ? null :
        Db.ServiciosReparacion.AsNoTracking().Where(x => x.Code == code).Select(x => x.Name).FirstOrDefault();

    public PrecioRegistrado? BuscarPrecioExacto(string? brand, string? model, string? repairCode)
    {
        if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(repairCode)) return null;
        var normalizedBrand = NormalizadorTexto.Normalizar(brand);
        var normalizedModel = NormalizadorTexto.NormalizarModelo(model);
        return (from price in Db.PreciosReparacionModelo.AsNoTracking()
                join device in Db.ModelosDispositivo.AsNoTracking() on price.DeviceModelId equals device.Id
                where price.RepairCode == repairCode
                select new { device.Brand, device.Model, price.Price, price.VerifiedOn })
            .AsEnumerable()
            .Where(row => NormalizadorTexto.Normalizar(row.Brand) == normalizedBrand &&
                          NormalizadorTexto.NormalizarModelo(row.Model) == normalizedModel)
            .Select(row => (PrecioRegistrado?)new PrecioRegistrado(row.Price,
                string.Equals(row.VerifiedOn, "SIMULADO", StringComparison.OrdinalIgnoreCase))).FirstOrDefault();
    }

    public ResultadoOperacion<RespuestaPrecioReparacionModeloAdmin> GuardarPrecioModelo(ActualizarPrecioReparacionModelo request, string verifiedOn)
    {
        var service = Db.ServiciosReparacion.AsNoTracking().FirstOrDefault(x => x.Code == request.RepairCode);
        if (service is null) return ResultadoOperacion<RespuestaPrecioReparacionModeloAdmin>.Fail(404, "No se encontró el tipo de reparación.");
        var brand = request.Brand.Trim(); var model = request.Model.Trim();
        var normalizedBrand = NormalizadorTexto.Normalizar(brand); var normalizedModel = NormalizadorTexto.NormalizarModelo(model);
        var device = Db.ModelosDispositivo.FirstOrDefault(x => x.Brand.ToUpper() == brand.ToUpper() && x.Model.ToUpper() == model.ToUpper());
        device ??= Db.ModelosDispositivo.AsEnumerable().FirstOrDefault(x =>
            NormalizadorTexto.Normalizar(x.Brand) == normalizedBrand && NormalizadorTexto.NormalizarModelo(x.Model) == normalizedModel);
        if (device is null) { device = new ModeloDispositivo(brand, model); Db.ModelosDispositivo.Add(device); }
        var price = Db.PreciosReparacionModelo.FirstOrDefault(x => x.DeviceModelId == device.Id && x.RepairCode == request.RepairCode);
        if (price is null) Db.PreciosReparacionModelo.Add(new PrecioReparacionModelo(device.Id, request.RepairCode, request.Price, "PEN", verifiedOn));
        else price.SetPrice(request.Price, "PEN", verifiedOn);
        Db.SaveChanges();
        return ResultadoOperacion<RespuestaPrecioReparacionModeloAdmin>.Ok(new(brand, model, request.RepairCode, service.Name, request.Price, "PEN", verifiedOn));
    }
}

public sealed class RepositorioCotizacionesEf(ContextoTecFast db) : RepositorioBaseEf<CotizacionReparacion>(db), IRepositorioCotizaciones
{
    public Guid GuardarCotizacion(DateTimeOffset createdAt, string customerMessage, string? brand, string? model,
        string? issueCode, EstadoCotizacion status, decimal? minPrice, decimal? maxPrice, string reply)
    {
        var quote = new CotizacionReparacion(createdAt, customerMessage, brand, model, issueCode, status, minPrice, maxPrice, reply);
        Db.Cotizaciones.Add(quote); Db.SaveChanges(); return quote.Id;
    }

    public CotizacionParaCita? ObtenerCotizacionParaCita(Guid id) => Db.Cotizaciones.AsNoTracking().Where(x => x.Id == id)
        .Select(x => new CotizacionParaCita(x.Brand, x.Model, x.IssueCode, x.Status)).FirstOrDefault();
}

public sealed class RepositorioCitasEf(ContextoTecFast db) : RepositorioBaseEf<Cita>(db), IRepositorioCitas
{
    public IReadOnlyList<RespuestaCita> ObtenerDelCliente(Guid userId) =>
        Db.Citas.AsNoTracking().Where(x => x.UserId == userId).Include(x => x.Quote).Include(x => x.Technician)
            .OrderByDescending(x => x.ScheduledAt).ToList()
            .Select(x => ConvertirRespuesta(x, false)).ToList();

    public IReadOnlyList<RespuestaCita> ObtenerCitas(bool includePrice) =>
        Db.Citas.AsNoTracking().Include(x => x.Quote).Include(x => x.Technician).ToList()
            .OrderBy(x => x.ScheduledAt).Select(x => ConvertirRespuesta(x, includePrice)).ToList();

    public IReadOnlyList<RespuestaCita> ObtenerParaTecnico(Guid technicianId) =>
        FiltrarDisponiblesParaTecnico(technicianId);

    private IReadOnlyList<RespuestaCita> FiltrarDisponiblesParaTecnico(Guid technicianId)
    {
        var appointments = Db.Citas.AsNoTracking()
            .Where(x => (x.Status == EstadoCita.Requested && x.TechnicianId == null) || x.TechnicianId == technicianId)
            .Include(x => x.Technician).OrderBy(x => x.ScheduledAt).ToList();
        var occupied = appointments.Where(x => x.TechnicianId == technicianId &&
            (x.Status == EstadoCita.Requested || PoliticaCitas.EstaActiva(x.Status))).ToList();
        return appointments.Where(x => x.TechnicianId == technicianId || !occupied.Any(assigned =>
            PoliticaCitas.SeSuperponen(x.ScheduledAt, x.ScheduledAt.AddHours(1),
                assigned.ScheduledAt, assigned.ScheduledAt.AddHours(1))))
            .Select(x => ConvertirRespuesta(x, false)).ToList();
    }

    public RespuestaCita? ObtenerCita(Guid id, bool includePrice) => Db.Citas.AsNoTracking()
        .Include(x => x.Quote).Include(x => x.Technician).FirstOrDefault(x => x.Id == id) is { } appointment ? ConvertirRespuesta(appointment, includePrice) : null;

    public RespuestaCita Crear(NuevaCita request, string brand, string model, string issue, DateTimeOffset scheduledAt, Guid? userId)
    {
        var claimToken = userId is null ? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_') : null;
        var claimHash = claimToken is null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(claimToken)));
        var entity = new Cita(request.QuoteId, request.CustomerName, request.CustomerPhone, brand, model,
            issue, scheduledAt, EstadoCita.Requested, request.Notes ?? "", DateTimeOffset.UtcNow, userId, claimHash,
            userId is null ? request.CustomerEmail?.Trim() : null);
        Db.Citas.Add(entity); Db.SaveChanges();
        return ConvertirRespuesta(entity, false) with { ClaimToken = claimToken };
    }

    public bool Reclamar(Guid appointmentId, string claimToken, Guid userId)
    {
        if (claimToken.Length != 43) return false;
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(claimToken)));
        var appointment = Db.Citas.FirstOrDefault(x => x.Id == appointmentId && x.UserId == null && x.ClaimTokenHash == tokenHash);
        if (appointment is null || !appointment.Reclamar(userId, tokenHash)) return false;
        Db.SaveChanges();
        return true;
    }

    public bool TomarSolicitudPendiente(Guid id, Guid technicianId) =>
        Db.Database.CreateExecutionStrategy().Execute(() => TomarSolicitudPendienteEnTransaccion(id, technicianId));

    private bool TomarSolicitudPendienteEnTransaccion(Guid id, Guid technicianId)
    {
        using var transaction = Db.Database.BeginTransaction();
        // Serializa las tomas del mismo técnico, incluso si llegan desde varias instancias de la API.
        var lockKey = BitConverter.ToInt64(technicianId.ToByteArray());
        Db.Database.ExecuteSqlInterpolated($"SELECT pg_advisory_xact_lock({lockKey})");
        var scheduledAt = Db.Citas.AsNoTracking()
            .Where(x => x.Id == id && x.Status == EstadoCita.Requested && x.TechnicianId == null)
            .Select(x => (DateTimeOffset?)x.ScheduledAt).FirstOrDefault();
        if (scheduledAt is null) return false;

        var from = scheduledAt.Value.AddHours(-1);
        var until = scheduledAt.Value.AddHours(1);
        var occupiedStatuses = new[] { EstadoCita.Requested, EstadoCita.Scheduled, EstadoCita.Confirmed,
            EstadoCita.Arrived, EstadoCita.Diagnosing, EstadoCita.AwaitingApproval, EstadoCita.WaitingParts,
            EstadoCita.InRepair, EstadoCita.ReadyForPickup };
        if (Db.Citas.AsNoTracking().Any(x => x.TechnicianId == technicianId &&
            occupiedStatuses.Contains(x.Status) && x.ScheduledAt > from && x.ScheduledAt < until)) return false;

        var updated = Db.Citas.Where(x => x.Id == id && x.Status == EstadoCita.Requested && x.TechnicianId == null)
            .ExecuteUpdate(setters => setters.SetProperty(x => x.TechnicianId, (Guid?)technicianId));
        if (updated != 1) return false;
        transaction.Commit();
        return true;
    }

    public bool LiberarSolicitudPendiente(Guid id, Guid technicianId) => Db.Citas
        .Where(x => x.Id == id && x.Status == EstadoCita.Requested && x.TechnicianId == technicianId)
        .ExecuteUpdate(setters => setters.SetProperty(x => x.TechnicianId, (Guid?)null)) == 1;

    public bool ActualizarEstadoPendiente(Guid id, Guid technicianId, EstadoCita status) => Db.Citas
        .Where(x => x.Id == id && x.Status == EstadoCita.Requested && x.TechnicianId == technicianId)
        .ExecuteUpdate(setters => setters.SetProperty(x => x.Status, status)) == 1;

    public bool CerrarServicioConfirmado(Guid id, Guid technicianId, decimal finalPrice, string serviceDetail) =>
        Db.Citas.Where(x => x.Id == id && x.TechnicianId == technicianId &&
            x.Status == EstadoCita.Confirmed && x.FinalPrice == null)
            .ExecuteUpdate(setters => setters
                .SetProperty(x => x.FinalPrice, (decimal?)finalPrice)
                .SetProperty(x => x.ServiceDetail, serviceDetail)
                .SetProperty(x => x.CompletedAt, (DateTimeOffset?)DateTimeOffset.UtcNow)
                .SetProperty(x => x.Status, EstadoCita.Completed)) == 1;

    public bool CerrarSinServicioConfirmado(Guid id, Guid technicianId, string reason) =>
        Db.Citas.Where(x => x.Id == id && x.TechnicianId == technicianId &&
            x.Status == EstadoCita.Confirmed && x.FinalPrice == null)
            .ExecuteUpdate(setters => setters
                .SetProperty(x => x.ServiceDetail, reason)
                .SetProperty(x => x.Status, EstadoCita.NoService)) == 1;

    public IReadOnlyList<RespuestaCita> ObtenerServiciosCerrados() => Db.Citas.AsNoTracking()
        .Where(x => x.Status == EstadoCita.Completed && x.FinalPrice != null)
        .Include(x => x.Technician).OrderByDescending(x => x.CompletedAt).ToList()
        .Select(x => ConvertirRespuesta(x, false)).ToList();

    public bool ExisteConflictoActivo(DateTimeOffset startsAt, DateTimeOffset endsAt, Guid? excludeId = null) =>
        Db.Citas.AsNoTracking().Where(x => excludeId == null || x.Id != excludeId)
            .AsEnumerable().Any(x => PoliticaCitas.EstaActiva(x.Status) &&
                PoliticaCitas.SeSuperponen(startsAt, endsAt, PoliticaCitas.ConvertirHoraLima(x.ScheduledAt), PoliticaCitas.ConvertirHoraLima(x.ScheduledAt).AddHours(1)));

    private static RespuestaCita ConvertirRespuesta(Cita x, bool includePrice) => new(x.Id, x.QuoteId,
        x.CustomerName, x.CustomerPhone, x.Brand, x.Model, x.Issue, x.ScheduledAt, x.Status, x.Notes, x.CreatedAt,
        includePrice ? x.Quote?.MinPrice ?? x.Quote?.MaxPrice : null,
        includePrice && x.Quote?.Reply.Contains("ficticio", StringComparison.OrdinalIgnoreCase) == true,
        null, x.TechnicianId, x.Technician?.Name, x.FinalPrice, x.ServiceDetail, x.CompletedAt,
        x.FinalPrice is { } price && x.Status == EstadoCita.Completed
            ? PoliticaCitas.CalcularPagoTecnico(price) : null);
}

public sealed class RepositorioBloqueosHorarioEf(ContextoTecFast db) : RepositorioBaseEf<BloqueHorario>(db), IRepositorioBloqueosHorario
{
    public IReadOnlyList<RespuestaBloqueHorario> ObtenerBloqueos() => Db.BloqueosHorario.AsNoTracking().ToList()
        .OrderBy(x => x.StartsAt)
        .Select(x => new RespuestaBloqueHorario(x.Id, x.StartsAt, x.EndsAt, x.Reason, x.CreatedAt)).ToList();

    public bool SeSuperpone(DateTimeOffset startsAt, DateTimeOffset endsAt) => Db.BloqueosHorario.AsNoTracking().AsEnumerable()
        .Any(x => PoliticaCitas.SeSuperponen(startsAt, endsAt, x.StartsAt, x.EndsAt));

    public RespuestaBloqueHorario Crear(DateTimeOffset startsAt, DateTimeOffset endsAt, string reason)
    {
        var entity = new BloqueHorario(startsAt, endsAt, reason, DateTimeOffset.UtcNow);
        Db.BloqueosHorario.Add(entity); Db.SaveChanges();
        return new(entity.Id, entity.StartsAt, entity.EndsAt, entity.Reason, entity.CreatedAt);
    }

    public bool Eliminar(Guid id)
    {
        var entity = Db.BloqueosHorario.FirstOrDefault(x => x.Id == id);
        if (entity is null) return false;
        Db.BloqueosHorario.Remove(entity); Db.SaveChanges(); return true;
    }
}




