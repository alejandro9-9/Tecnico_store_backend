using System.Net;
using Microsoft.AspNetCore.Http;
using Npgsql;
using TecFast.Api;

namespace TecFast.Tests;

public class ConfiguracionReleaseTests
{
    [Fact]
    public void ProduccionExigeOrigenExplicitoYHttps()
    {
        Assert.Throws<InvalidOperationException>(() => ConfiguracionRelease.OrigenesPermitidos(null, false));
        Assert.Throws<InvalidOperationException>(() => ConfiguracionRelease.OrigenesPermitidos("*", false));
        Assert.Throws<InvalidOperationException>(() => ConfiguracionRelease.OrigenesPermitidos("http://example.com", false));
        Assert.Throws<InvalidOperationException>(() => ConfiguracionRelease.OrigenesPermitidos("https://example.com/path", false));
        Assert.Equal(["https://example.com", "https://preview.example.com"],
            ConfiguracionRelease.OrigenesPermitidos("https://example.com, https://preview.example.com/", false));
    }

    [Fact]
    public void DesarrolloPermiteSoloOrigenesLocalesPorDefecto()
    {
        Assert.Equal(["http://localhost:5173", "http://localhost:5174"],
            ConfiguracionRelease.OrigenesPermitidos(null, true));
    }

    [Fact]
    public void ProduccionExigeTlsYTokensLargos()
    {
        string Connection(SslMode mode) => new NpgsqlConnectionStringBuilder
        {
            Host = "db.example.com", Database = "tecfast", Username = "test", Password = "test", SslMode = mode
        }.ConnectionString;
        Assert.Throws<InvalidOperationException>(() => ConfiguracionRelease.ValidarProduccion(Connection(SslMode.Disable), null, null));
        Assert.Throws<InvalidOperationException>(() => ConfiguracionRelease.ValidarProduccion(Connection(SslMode.Require), new string('x', 31), null));
        Assert.Throws<InvalidOperationException>(() => ConfiguracionRelease.ValidarProduccion(Connection(SslMode.Require), null, new string('x', 31)));
        ConfiguracionRelease.ValidarProduccion(Connection(SslMode.Require), new string('x', 32), null);
    }

    [Fact]
    public void LimitePorIpUsaLaCabeceraDeRenderSoloEnRender()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");
        context.Request.Headers["CF-Connecting-IP"] = "203.0.113.9";
        Assert.Equal("203.0.113.9", ConfiguracionRelease.ClaveLimite(context, true));
        Assert.Equal("10.0.0.1", ConfiguracionRelease.ClaveLimite(context, false));
        context.Request.Headers["CF-Connecting-IP"] = "invalid";
        Assert.Equal("10.0.0.1", ConfiguracionRelease.ClaveLimite(context, true));
    }
}
