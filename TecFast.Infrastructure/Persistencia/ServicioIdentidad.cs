using System.Security.Cryptography;
using System.Text;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TecFast.Application;
using TecFast.Domain.Entidades;

namespace TecFast.Infrastructure.Persistencia;

public sealed class ServicioIdentidad(ContextoTecFast db, IConfiguration configuration) : IServicioIdentidad
{
    public SesionCreada IniciarConGoogle(string subject, string email, string name)
    {
        var user = db.Usuarios.SingleOrDefault(x => x.GoogleSubject == subject);
        if (user is null)
        {
            if (db.Usuarios.Any(x => x.Email.ToLower() == email.Trim().ToLower() && x.PasswordHash != null))
                throw new CuentaExistenteException("Esta dirección ya tiene una cuenta con correo. Inicia sesión con tu contraseña.");
            user = new Usuario(subject, email, name);
            db.Usuarios.Add(user);
        }
        else
        {
            user.UpdateProfile(email, name);
        }
        if (user.IsBlocked) throw new AccesoBloqueadoException();

        var bootstrapEmail = configuration["BOOTSTRAP_ADMIN_EMAIL"]?.Trim();
        if (!string.IsNullOrWhiteSpace(bootstrapEmail) &&
            string.Equals(email.Trim(), bootstrapEmail, StringComparison.OrdinalIgnoreCase) &&
            !db.Usuarios.Any(x => x.Role == "admin"))
            user.CambiarRol("admin");

        return CrearSesion(user);
    }

    public SesionCreada RegistrarConCorreo(RegistroCorreo request)
    {
        var email = NormalizarCorreo(request.Email);
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length < 2 || request.Name.Length > 160)
            throw new DatosCuentaInvalidosException("Escribe un nombre de 2 a 160 caracteres.");
        if (request.Password is null || request.Password.Length < 12 || request.Password.Length > 128)
            throw new DatosCuentaInvalidosException("La contraseña debe tener entre 12 y 128 caracteres.");
        if (db.Usuarios.Any(x => x.Email.ToLower() == email))
            throw new CuentaExistenteException("Esta dirección ya tiene una cuenta. Inicia sesión con su método de acceso.");

        var user = new Usuario(null, email, request.Name.Trim(), HashPassword(request.Password));
        db.Usuarios.Add(user);
        try { return CrearSesion(user); }
        catch (DbUpdateException) { throw new CuentaExistenteException("Esta dirección ya tiene una cuenta."); }
    }

    public SesionCreada IniciarConCorreo(AccesoCorreo request)
    {
        var email = NormalizarCorreo(request.Email);
        var user = db.Usuarios.SingleOrDefault(x => x.Email.ToLower() == email && x.PasswordHash != null);
        if (user is null || !VerificarPassword(request.Password, user.PasswordHash!))
            throw new CredencialesInvalidasException();
        if (user.IsBlocked) throw new AccesoBloqueadoException();
        return CrearSesion(user);
    }

    private SesionCreada CrearSesion(Usuario user)
    {
        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        var expiresAt = DateTimeOffset.UtcNow.AddDays(7);
        db.SesionesUsuario.Add(new SesionUsuario(user.Id, Hash(token), expiresAt));
        db.SaveChanges();
        return new SesionCreada(token, expiresAt, ToProfile(user));
    }

    public PerfilUsuario? ObtenerUsuario(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length != 43) return null;
        var tokenHash = Hash(token);
        var session = db.SesionesUsuario.AsNoTracking().Include(x => x.User)
            .SingleOrDefault(x => x.TokenHash == tokenHash && x.ExpiresAt > DateTimeOffset.UtcNow);
        return session is null || session.User.IsBlocked ? null : ToProfile(session.User);
    }

    public void CerrarSesion(string token)
    {
        if (token.Length != 43) return;
        db.SesionesUsuario.Where(x => x.TokenHash == Hash(token)).ExecuteDelete();
    }

    private static PerfilUsuario ToProfile(Usuario user) => new(user.Id, user.Name, user.Email, user.Role);
    private static string NormalizarCorreo(string? value)
    {
        var email = value?.Trim().ToLowerInvariant() ?? "";
        if (email.Length > 320 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email ||
            !email.Contains('.', StringComparison.Ordinal))
            throw new DatosCuentaInvalidosException("Escribe un correo electrónico válido.");
        return email;
    }
    internal static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 210_000, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2-sha256$210000${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }
    private static bool VerificarPassword(string? password, string stored)
    {
        var parts = stored.Split('$');
        if (password is null || parts.Length != 4 || parts[0] != "pbkdf2-sha256" ||
            !int.TryParse(parts[1], out var iterations) || iterations < 100_000 || iterations > 1_000_000) return false;
        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException) { return false; }
    }
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed class AccesoBloqueadoException : Exception;
public sealed class CredencialesInvalidasException : Exception;
public sealed class DatosCuentaInvalidosException(string message) : Exception(message);
public sealed class CuentaExistenteException(string message) : Exception(message);
