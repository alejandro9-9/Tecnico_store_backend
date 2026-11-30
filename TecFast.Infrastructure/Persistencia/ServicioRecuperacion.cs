using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TecFast.Application;
using TecFast.Domain.Entidades;

namespace TecFast.Infrastructure.Persistencia;

public sealed class ServicioRecuperacion(ContextoTecFast db, ICorreoTransaccional correo,
    IConfiguration configuration, ILogger<ServicioRecuperacion> logger) : IServicioRecuperacion
{
    public async Task SolicitarAsync(string? email, CancellationToken cancellationToken = default)
    {
        var normalized = email?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 320 ||
            !MailAddress.TryCreate(normalized, out var parsed) || parsed.Address != normalized) return;
        var user = await db.Usuarios.AsNoTracking().SingleOrDefaultAsync(
            x => x.Email.ToLower() == normalized && x.PasswordHash != null && !x.IsBlocked, cancellationToken);
        if (user is null || await db.TokensRecuperacion.AsNoTracking().AnyAsync(
            x => x.UserId == user.Id && x.CreatedAt > DateTimeOffset.UtcNow.AddMinutes(-2), cancellationToken)) return;

        var origin = (configuration["FRONTEND_URL"] ?? configuration["FRONTEND_ORIGIN"] ?? "")
            .Split(',', StringSplitOptions.TrimEntries)[0].TrimEnd('/');
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps && !(baseUri.Scheme == Uri.UriSchemeHttp && baseUri.IsLoopback)))
        {
            logger.LogError("FRONTEND_URL o FRONTEND_ORIGIN debe ser una URL válida para recuperar contraseñas.");
            return;
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        db.TokensRecuperacion.Add(new TokenRecuperacion(user.Id, hash, DateTimeOffset.UtcNow.AddMinutes(30)));
        await db.SaveChangesAsync(cancellationToken);
        var link = $"{origin}/#recuperar={Uri.EscapeDataString(token)}";
        try
        {
            await correo.EnviarAsync(user.Email, user.Name, "Restablece tu contraseña de TecFast",
                $"Hola {user.Name},\n\nAbre este enlace para crear una contraseña nueva:\n{link}\n\n" +
                "El enlace vence en 30 minutos y se puede usar una sola vez. Si no lo solicitaste, ignora este mensaje.", cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await db.TokensRecuperacion.Where(x => x.TokenHash == hash).ExecuteDeleteAsync(cancellationToken);
            logger.LogError(error, "No se pudo enviar un correo de recuperación.");
        }
    }

    public bool Restablecer(string? token, string? password)
    {
        if (password is null || password.Length is < 12 or > 128)
            throw new DatosCuentaInvalidosException("La contraseña debe tener entre 12 y 128 caracteres.");
        if (token?.Length != 43) return false;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        var passwordHash = ServicioIdentidad.HashPassword(password);
        return db.Database.CreateExecutionStrategy().Execute(() => RestablecerEnTransaccion(hash, passwordHash));
    }

    private bool RestablecerEnTransaccion(string hash, string passwordHash)
    {
        using var transaction = db.Database.BeginTransaction();
        var reset = db.TokensRecuperacion.AsNoTracking().FirstOrDefault(x => x.TokenHash == hash &&
            x.UsedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow);
        if (reset is null || !db.Usuarios.Any(x => x.Id == reset.UserId && x.PasswordHash != null && !x.IsBlocked)) return false;
        var updated = db.TokensRecuperacion.Where(x => x.Id == reset.Id && x.UsedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow)
            .ExecuteUpdate(setters => setters.SetProperty(x => x.UsedAt, (DateTimeOffset?)DateTimeOffset.UtcNow));
        if (updated != 1) return false;
        db.Usuarios.Where(x => x.Id == reset.UserId).ExecuteUpdate(
            setters => setters.SetProperty(x => x.PasswordHash, passwordHash));
        db.SesionesUsuario.Where(x => x.UserId == reset.UserId).ExecuteDelete();
        db.TokensRecuperacion.Where(x => x.UserId == reset.UserId && x.Id != reset.Id).ExecuteDelete();
        transaction.Commit();
        return true;
    }
}
