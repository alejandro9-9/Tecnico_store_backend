using TecFast.Domain.Abstracciones;

namespace TecFast.Domain.Entidades;

public sealed class TokenRecuperacion : Entidad
{
    private TokenRecuperacion() { }

    public TokenRecuperacion(Guid userId, string tokenHash, DateTimeOffset expiresAt)
    {
        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = "";
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }
    public int FailedAttempts { get; private set; }
    public Usuario User { get; private set; } = null!;
}
