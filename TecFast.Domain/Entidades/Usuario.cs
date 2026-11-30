using TecFast.Domain.Abstracciones;

namespace TecFast.Domain.Entidades;

public sealed class Usuario : Entidad
{
    private Usuario() { }

    public Usuario(string? googleSubject, string email, string name, string? passwordHash = null)
    {
        GoogleSubject = googleSubject;
        Email = email;
        Name = name;
        PasswordHash = passwordHash;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public string? GoogleSubject { get; private set; }
    public string? PasswordHash { get; private set; }
    public string Email { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string Role { get; private set; } = "client";
    public bool IsBlocked { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public void UpdateProfile(string email, string name)
    {
        Email = email;
        Name = name;
    }

    public void CambiarRol(string role) => Role = role;
    public void CambiarBloqueo(bool blocked) => IsBlocked = blocked;
}
