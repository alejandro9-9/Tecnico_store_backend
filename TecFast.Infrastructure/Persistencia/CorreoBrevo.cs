using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using TecFast.Application;

namespace TecFast.Infrastructure.Persistencia;

public sealed class CorreoBrevo(HttpClient client, IConfiguration configuration) : ICorreoTransaccional
{
    private sealed record RespuestaEnvio(string MessageId);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public bool EstaConfigurado => !string.IsNullOrWhiteSpace(configuration["BREVO_API_KEY"]) &&
        !string.IsNullOrWhiteSpace(configuration["BREVO_SENDER_EMAIL"]);

    public async Task EnviarAsync(string destinatario, string nombre, string asunto, string texto,
        CancellationToken cancellationToken = default)
    {
        using var request = CrearSolicitud(destinatario, nombre, asunto, texto);
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<string> ProgramarAsync(string destinatario, string nombre, string asunto, string texto,
        DateTimeOffset enviarEn, CancellationToken cancellationToken = default)
    {
        using var request = CrearSolicitud(destinatario, nombre, asunto, texto, enviarEn);
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<RespuestaEnvio>(cancellationToken);
        if (string.IsNullOrWhiteSpace(result?.MessageId))
            throw new InvalidOperationException("Brevo no devolvió el identificador del recordatorio programado.");
        return result.MessageId;
    }

    public async Task CancelarProgramadoAsync(string messageId, CancellationToken cancellationToken = default)
    {
        if (!EstaConfigurado) throw new InvalidOperationException("Brevo no está configurado.");
        using var request = new HttpRequestMessage(HttpMethod.Delete,
            $"https://api.brevo.com/v3/smtp/email/{Uri.EscapeDataString(messageId)}");
        request.Headers.Add("api-key", configuration["BREVO_API_KEY"]);
        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return;
        response.EnsureSuccessStatusCode();
    }

    private HttpRequestMessage CrearSolicitud(string destinatario, string nombre, string asunto, string texto,
        DateTimeOffset? enviarEn = null)
    {
        if (!EstaConfigurado) throw new InvalidOperationException("Brevo no está configurado.");
        var request = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email");
        request.Headers.Add("api-key", configuration["BREVO_API_KEY"]);
        request.Content = JsonContent.Create(new
        {
            sender = new { email = configuration["BREVO_SENDER_EMAIL"], name = configuration["BREVO_SENDER_NAME"] ?? "TecFast" },
            to = new[] { new { email = destinatario, name = nombre } },
            subject = asunto,
            textContent = texto,
            scheduledAt = enviarEn?.UtcDateTime.ToString("O")
        }, options: JsonOptions);
        return request;
    }
}
