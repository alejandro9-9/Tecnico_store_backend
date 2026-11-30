using System.Globalization;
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
    private const int MaxIntentos = 5;
    private const int MaxCodigosPorHora = 3;

    public bool EstaConfigurado => Encoding.UTF8.GetByteCount(configuration["RESET_CODE_SECRET"] ?? "") >= 32;

    public async Task SolicitarAsync(string? email, CancellationToken cancellationToken = default)
    {
        if (!EstaConfigurado || !correo.EstaConfigurado) return;
        var normalized = NormalizarCorreo(email);
        if (normalized is null) return;
        var user = await db.Usuarios.AsNoTracking().SingleOrDefaultAsync(
            x => x.Email.ToLower() == normalized && x.PasswordHash != null && !x.IsBlocked, cancellationToken);
        if (user is null) return;

        var now = DateTimeOffset.UtcNow;
        var recent = await db.TokensRecuperacion.AsNoTracking().Where(x => x.UserId == user.Id &&
            x.CreatedAt > now.AddHours(-1)).Select(x => new { x.CreatedAt, x.FailedAttempts }).ToListAsync(cancellationToken);
        if (recent.Count >= MaxCodigosPorHora || recent.Sum(x => x.FailedAttempts) >= MaxIntentos ||
            recent.Any(x => x.CreatedAt > now.AddMinutes(-2))) return;

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var hash = CrearHash(user.Id, code);
        await db.TokensRecuperacion.Where(x => x.UserId == user.Id && x.UsedAt == null)
            .ExecuteUpdateAsync(x => x.SetProperty(t => t.UsedAt, (DateTimeOffset?)now), cancellationToken);
        db.TokensRecuperacion.Add(new TokenRecuperacion(user.Id, hash, now.AddMinutes(10)));
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            await correo.EnviarAsync(user.Email, user.Name, "Tu código de recuperación de TecFast",
                $"Hola {user.Name},\n\nTu código para recuperar tu contraseña de TecFast es: {code}\n\n" +
                "Escríbelo en la pantalla de recuperación junto con tu contraseña nueva. " +
                "Vence en 10 minutos y solo se puede usar una vez. Si no lo solicitaste, ignora este mensaje.", cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await db.TokensRecuperacion.Where(x => x.TokenHash == hash).ExecuteDeleteAsync(cancellationToken);
            logger.LogError(error, "No se pudo enviar un correo de recuperación.");
        }
    }

    public bool Restablecer(string? email, string? code, string? password)
    {
        if (password is null || password.Length is < 8 or > 128)
            throw new DatosCuentaInvalidosException("La contraseña debe tener entre 8 y 128 caracteres.");
        var normalized = NormalizarCorreo(email);
        if (!EstaConfigurado || normalized is null || code?.Length != 6 || code.Any(c => c is < '0' or > '9'))
            return false;
        return db.Database.CreateExecutionStrategy().Execute(() => RestablecerEnTransaccion(normalized, code, password));
    }

    private bool RestablecerEnTransaccion(string normalizedEmail, string code, string password)
    {
        using var transaction = db.Database.BeginTransaction();
        var user = db.Usuarios.AsNoTracking().SingleOrDefault(x => x.Email.ToLower() == normalizedEmail &&
            x.PasswordHash != null && !x.IsBlocked);
        if (user is null) return false;
        var now = DateTimeOffset.UtcNow;
        var attemptsLastHour = db.TokensRecuperacion.Where(x => x.UserId == user.Id &&
            x.CreatedAt > now.AddHours(-1)).Sum(x => x.FailedAttempts);
        if (attemptsLastHour >= MaxIntentos) return false;
        var reset = db.TokensRecuperacion.AsNoTracking().Where(x => x.UserId == user.Id &&
            x.UsedAt == null && x.ExpiresAt > now)
            .OrderByDescending(x => x.CreatedAt).FirstOrDefault();
        if (reset is null) return false;

        // Increment atomically before comparing so parallel requests share one attempt budget.
        var consumed = db.TokensRecuperacion.Where(x => x.Id == reset.Id && x.UsedAt == null &&
            x.ExpiresAt > now && x.FailedAttempts < MaxIntentos)
            .ExecuteUpdate(x => x.SetProperty(t => t.FailedAttempts, t => t.FailedAttempts + 1));
        if (consumed != 1) return false;
        if (!VerificarHash(reset.TokenHash, user.Id, code))
        {
            transaction.Commit();
            return false;
        }

        var passwordHash = ServicioIdentidad.HashPassword(password);
        var marked = db.TokensRecuperacion.Where(x => x.Id == reset.Id && x.UsedAt == null)
            .ExecuteUpdate(x => x.SetProperty(t => t.UsedAt, (DateTimeOffset?)DateTimeOffset.UtcNow));
        if (marked != 1) return false;
        var updated = db.Usuarios.Where(x => x.Id == user.Id && x.PasswordHash != null && !x.IsBlocked)
            .ExecuteUpdate(x => x.SetProperty(u => u.PasswordHash, passwordHash));
        if (updated != 1) return false;
        db.SesionesUsuario.Where(x => x.UserId == user.Id).ExecuteDelete();
        db.TokensRecuperacion.Where(x => x.UserId == user.Id && x.Id != reset.Id && x.UsedAt == null)
            .ExecuteUpdate(x => x.SetProperty(t => t.UsedAt, (DateTimeOffset?)DateTimeOffset.UtcNow));
        transaction.Commit();
        return true;
    }

    private string CrearHash(Guid userId, string code)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var tag = CalcularTag(salt, userId, code);
        return Convert.ToHexString(salt) + Convert.ToHexString(tag.AsSpan(0, 16));
    }

    private bool VerificarHash(string stored, Guid userId, string code)
    {
        if (stored.Length != 64) return false;
        try
        {
            var bytes = Convert.FromHexString(stored);
            var expected = CalcularTag(bytes.AsSpan(0, 16).ToArray(), userId, code);
            return CryptographicOperations.FixedTimeEquals(bytes.AsSpan(16, 16), expected.AsSpan(0, 16));
        }
        catch (FormatException) { return false; }
    }

    private byte[] CalcularTag(byte[] salt, Guid userId, string code)
    {
        var message = Encoding.UTF8.GetBytes($"{Convert.ToHexString(salt)}:{userId:N}:{code}");
        return HMACSHA256.HashData(Encoding.UTF8.GetBytes(configuration["RESET_CODE_SECRET"]!), message);
    }

    private static string? NormalizarCorreo(string? email)
    {
        var normalized = email?.Trim().ToLowerInvariant();
        return !string.IsNullOrWhiteSpace(normalized) && normalized.Length <= 320 &&
            MailAddress.TryCreate(normalized, out var parsed) && parsed.Address == normalized ? normalized : null;
    }
}
