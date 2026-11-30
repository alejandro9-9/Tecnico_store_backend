using System.Security.Cryptography;
using System.Text;
using TecFast.Application;

namespace TecFast.Api;

internal sealed class FiltroToken(string headerName, string configurationKey, string requiredRole) : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.HttpContext.Request;
        var bearer = RutasIdentidad.LeerBearer(context.HttpContext);
        if (bearer is not null)
        {
            var identity = context.HttpContext.RequestServices.GetRequiredService<IServicioIdentidad>();
            var user = identity.ObtenerUsuario(bearer);
            if (user is null) return ValueTask.FromResult<object?>(Results.Unauthorized());
            if (user.Role != "admin" && user.Role != requiredRole)
                return ValueTask.FromResult<object?>(Results.Json(new { detail = "Tu cuenta no tiene permiso para esta sección." }, statusCode: 403));
            return next(context);
        }
        var configuration = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        var provided = request.Headers[headerName].FirstOrDefault();
        var expected = configuration[configurationKey];
        if (string.IsNullOrWhiteSpace(expected) || !Coincide(provided, expected))
            return ValueTask.FromResult<object?>(Results.Unauthorized());
        return next(context);
    }

    private static bool Coincide(string? provided, string expected)
    {
        if (string.IsNullOrEmpty(provided)) return false;
        var left = Encoding.UTF8.GetBytes(provided); var right = Encoding.UTF8.GetBytes(expected);
        return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
    }
}
