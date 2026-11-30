using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TecFast.Application;
using TecFast.Domain.Entidades;

namespace TecFast.Infrastructure.Persistencia;

public sealed class ServicioIdentidad(ContextoTecFast db) : IServicioIdentidad
{
    public SesionCreada IniciarConGoogle(string subject, string email, string name)
    {
        var user = db.Usuarios.SingleOrDefault(x => x.GoogleSubject == subject);
        if (user is null)
        {
            user = new Usuario(subject, email, name);
            db.Usuarios.Add(user);
        }
        else
        {
            user.UpdateProfile(email, name);
        }
        if (user.IsBlocked) throw new AccesoBloqueadoException();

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
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed class AccesoBloqueadoException : Exception;
