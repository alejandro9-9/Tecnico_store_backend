using TecFast.Domain.Abstracciones;

namespace TecFast.Domain.Entidades;

public sealed class SesionUsuario : Entidad
{
    private SesionUsuario() { }

    public SesionUsuario(Guid userId, string tokenHash, DateTimeOffset expiresAt)
    {
        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
    }

    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = "";
    public DateTimeOffset ExpiresAt { get; private set; }
    public Usuario User { get; private set; } = null!;
}
