using TecFast.Application;

namespace TecFast.Tests;

public class ServicioCotizacionesTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    public void RechazaCantidadDeMensajesFueraDeLimite(int count)
    {
        var service = new ServicioCotizaciones(null!, null!, null!, null!, []);
        var request = new SolicitudChat(Enumerable.Range(0, count)
            .Select(_ => new MensajeChat("user", "Pantalla rota")).ToList());
        Assert.Equal(422, service.CrearCotizacion(request).StatusCode);
    }

    [Fact]
    public void RechazaMensajesSinContenidoAntesDeConsultarLaBase()
    {
        var service = new ServicioCotizaciones(null!, null!, null!, null!, []);
        var request = new SolicitudChat([new MensajeChat("user", null!)]);
        Assert.Equal(422, service.CrearCotizacion(request).StatusCode);
    }
}
