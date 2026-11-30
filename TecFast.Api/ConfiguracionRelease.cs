using Npgsql;
using System.Net;

namespace TecFast.Api;

public static class ConfiguracionRelease
{
    public static string ClaveLimite(HttpContext context, bool isRender)
    {
        // Render's public ingress sets this header; X-Forwarded-For can contain caller-supplied entries.
        if (isRender && IPAddress.TryParse(context.Request.Headers["CF-Connecting-IP"].ToString(), out var clientIp))
            return clientIp.ToString();
        return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }

    public static string[] OrigenesPermitidos(string? configuredOrigins, bool isDevelopment)
    {
        if (string.IsNullOrWhiteSpace(configuredOrigins))
        {
            if (!isDevelopment)
                throw new InvalidOperationException("Configura FRONTEND_ORIGIN con el origen HTTPS del frontend.");
            configuredOrigins = "http://localhost:5173,http://localhost:5174";
        }

        var origins = configuredOrigins
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(origin => origin.TrimEnd('/')).ToArray();
        if (origins.Length == 0 || origins.Any(origin =>
                !Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
                uri.Scheme is not ("http" or "https") || uri.AbsoluteUri.TrimEnd('/') != origin ||
                uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
                uri.UserInfo.Length != 0 || (!isDevelopment && uri.Scheme != "https")))
            throw new InvalidOperationException("FRONTEND_ORIGIN debe contener orígenes HTTP(S) sin rutas, separados por comas; en producción usa HTTPS.");
        return origins;
    }

    public static void ValidarProduccion(string databaseConnection, string? adminToken, string? reminderToken)
    {
        var sslMode = new NpgsqlConnectionStringBuilder(databaseConnection).SslMode;
        if (sslMode is not (SslMode.Require or SslMode.VerifyCA or SslMode.VerifyFull))
            throw new InvalidOperationException("DATABASE_URL debe exigir TLS en producción (sslmode=require o más estricto).");
        if (adminToken is { Length: > 0 and < 32 })
            throw new InvalidOperationException("ADMIN_TOKEN debe tener al menos 32 caracteres o permanecer sin configurar.");
        if (reminderToken is { Length: > 0 and < 32 })
            throw new InvalidOperationException("REMINDER_JOB_TOKEN debe tener al menos 32 caracteres o permanecer sin configurar.");
    }
}
