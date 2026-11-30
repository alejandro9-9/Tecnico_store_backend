using TecFast.Application;
using TecFast.Api;
using TecFast.Infrastructure;
using TecFast.Infrastructure.Persistencia;
using TecFast.Domain;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 256 * 1024);
var isRender = string.Equals(builder.Configuration["RENDER"], "true", StringComparison.OrdinalIgnoreCase);
string RateLimitKey(HttpContext context) => ConfiguracionRelease.ClaveLimite(context, isRender);
var allowedOrigins = ConfiguracionRelease.OrigenesPermitidos(
    builder.Configuration["FRONTEND_ORIGIN"], builder.Environment.IsDevelopment());

builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
}));
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("account-access", context => RateLimitPartition.GetFixedWindowLimiter(
        RateLimitKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    options.AddPolicy("password-recovery", context => RateLimitPartition.GetFixedWindowLimiter(
        RateLimitKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(15),
            QueueLimit = 0
        }));
    options.AddPolicy("public-booking", context => RateLimitPartition.GetFixedWindowLimiter(
        RateLimitKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromHours(1),
            QueueLimit = 0
        }));
    options.AddPolicy("public-chat", context => RateLimitPartition.GetFixedWindowLimiter(
        RateLimitKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});

var databaseConnection = ConexionPostgresTecFast.Resolver(builder.Configuration);
if (!builder.Environment.IsDevelopment())
    ConfiguracionRelease.ValidarProduccion(databaseConnection,
        builder.Configuration["ADMIN_TOKEN"], builder.Configuration["REMINDER_JOB_TOKEN"]);
builder.Services.AgregarInfraestructuraTecFast(databaseConnection);
builder.Services.AddHttpClient<ICorreoTransaccional, CorreoBrevo>(client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddSingleton(_ => ProveedorReglasIngreso.CargarDesdeCsv(Path.Combine(AppContext.BaseDirectory, "symptom_rules.csv")));
builder.Services.AddSingleton(_ => ProveedorDispositivos.CargarDesdeCsv(Path.Combine(AppContext.BaseDirectory, "device_rules.csv")));
builder.Services.AddSingleton<ExtractorDispositivo>();
builder.Services.AddScoped<ResolutorDispositivo>();
builder.Services.AddScoped<IEstrategiaRespuestaCotizacion, EstrategiaPreguntaFrecuente>();
builder.Services.AddScoped<IEstrategiaRespuestaCotizacion, EstrategiaDiagnosticoManualSinDispositivo>();
builder.Services.AddScoped<IEstrategiaRespuestaCotizacion, EstrategiaDiagnosticoManual>();
builder.Services.AddScoped<IEstrategiaRespuestaCotizacion, EstrategiaFallaNoIdentificada>();
builder.Services.AddScoped<IEstrategiaRespuestaCotizacion, EstrategiaDispositivoIncompleto>();
builder.Services.AddScoped<IEstrategiaRespuestaCotizacion, EstrategiaRevisionManualPorRegla>();
builder.Services.AddScoped<IEstrategiaRespuestaCotizacion, EstrategiaSinPrecio>();
builder.Services.AddScoped<IEstrategiaRespuestaCotizacion, EstrategiaEstimacion>();
builder.Services.AddScoped<IServicioCatalogo, ServicioCatalogo>();
builder.Services.AddScoped<IServicioCotizaciones, ServicioCotizaciones>();
builder.Services.AddScoped<IServicioCitas, ServicioCitas>();
builder.Services.AddScoped<IServicioAdministracion, ServicioAdministracion>();
builder.Services.AddScoped<IServicioDisponibilidad, ServicioDisponibilidad>();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
    options.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
});

var app = builder.Build();
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    if (context.Request.Path.StartsWithSegments("/api"))
        context.Response.Headers.CacheControl = "no-store";
    await next(context);
});
app.UseCors();
app.UseRateLimiter();
using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<InicializadorBaseDatos>().Inicializar();
app.MapearRutasTecFast();
app.Run();




