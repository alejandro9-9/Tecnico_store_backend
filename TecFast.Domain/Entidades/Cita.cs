using TecFast.Domain.Abstracciones;

namespace TecFast.Domain.Entidades;

public sealed class Cita : Entidad
{
    private Cita() { }

    public Cita(Guid? quoteId, string customerName, string customerPhone, string brand, string model,
        string issue, DateTimeOffset scheduledAt, EstadoCita status, string notes, DateTimeOffset createdAt,
        Guid? userId = null, string? claimTokenHash = null, string? customerEmail = null)
    {
        QuoteId = quoteId;
        CustomerName = customerName.Trim();
        CustomerPhone = customerPhone.Trim();
        CustomerEmail = customerEmail?.Trim();
        Brand = brand.Trim();
        Model = model.Trim();
        Issue = issue.Trim();
        ScheduledAt = scheduledAt;
        Status = status;
        Notes = notes.Trim();
        CreatedAt = createdAt;
        UserId = userId;
        ClaimTokenHash = claimTokenHash;
    }

    public Guid? QuoteId { get; private set; }
    public Guid? UserId { get; private set; }
    public Guid? TechnicianId { get; private set; }
    public string? ClaimTokenHash { get; private set; }
    public string CustomerName { get; private set; } = "";
    public string CustomerPhone { get; private set; } = "";
    public string? CustomerEmail { get; private set; }
    public string Brand { get; private set; } = "";
    public string Model { get; private set; } = "";
    public string Issue { get; private set; } = "";
    public DateTimeOffset ScheduledAt { get; private set; }
    public EstadoCita Status { get; private set; } = EstadoCita.Requested;
    public string Notes { get; private set; } = "";
    public decimal? FinalPrice { get; private set; }
    public string? ServiceDetail { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public string? ReminderMessageId { get; private set; }
    public DateTimeOffset? ReminderSentAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public CotizacionReparacion? Quote { get; private set; }
    public Usuario? Technician { get; private set; }

    public bool Reclamar(Guid userId, string tokenHash)
    {
        if (UserId is not null || ClaimTokenHash != tokenHash) return false;
        UserId = userId;
        ClaimTokenHash = null;
        return true;
    }

}




