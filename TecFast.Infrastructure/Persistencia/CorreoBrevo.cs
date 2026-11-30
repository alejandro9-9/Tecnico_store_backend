using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using TecFast.Application;

namespace TecFast.Infrastructure.Persistencia;

public sealed class CorreoBrevo(HttpClient client, IConfiguration configuration) : ICorreoTransaccional
{
    public bool EstaConfigurado => !string.IsNullOrWhiteSpace(configuration["BREVO_API_KEY"]) &&
        !string.IsNullOrWhiteSpace(configuration["BREVO_SENDER_EMAIL"]);

    public async Task EnviarAsync(string destinatario, string nombre, string asunto, string texto,
        CancellationToken cancellationToken = default)
    {
        if (!EstaConfigurado) throw new InvalidOperationException("Brevo no está configurado.");
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email");
        request.Headers.Add("api-key", configuration["BREVO_API_KEY"]);
        request.Content = JsonContent.Create(new
        {
            sender = new { email = configuration["BREVO_SENDER_EMAIL"], name = configuration["BREVO_SENDER_NAME"] ?? "TecFast" },
            to = new[] { new { email = destinatario, name = nombre } },
            subject = asunto,
            textContent = texto
        });
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
}
