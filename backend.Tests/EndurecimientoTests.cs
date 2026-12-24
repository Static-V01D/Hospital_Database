using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAPI.Tests;

public class EndurecimientoTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    private HttpClient ClienteCon(params (string Clave, string Valor)[] ajustes) =>
        Fixture.WithWebHostBuilder(b =>
        {
            foreach (var (clave, valor) in ajustes) b.UseSetting(clave, valor);
        }).CreateClient().ConToken(Sesiones.Token(Sesiones.AdminId));

    // En producción no se leen los user-secrets: se pasa la conexión ya resuelta.
    private HttpClient ClienteProduccion(string direccion = "https://localhost") =>
        Fixture.WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            var config = Fixture.Services.GetRequiredService<IConfiguration>();
            b.UseSetting("ConnectionStrings:DefaultConnection", config.GetConnectionString("DefaultConnection"));
            b.UseSetting("Supabase:DbPassword", config["Supabase:DbPassword"]);
        }).CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(direccion), AllowAutoRedirect = false })
            .ConToken(Sesiones.Token(Sesiones.AdminId));

    [Theory]
    [InlineData("/api/health")]
    [InlineData("/api/Pacientes/99999999")]
    [InlineData("/api/no-existe")]
    public async Task Toda_respuesta_lleva_las_cabeceras_de_seguridad(string ruta)
    {
        var respuesta = await Client.GetAsync(ruta);

        string Cabecera(string nombre) => string.Join(",", respuesta.Headers.GetValues(nombre));
        Assert.Equal("nosniff", Cabecera("X-Content-Type-Options"));
        Assert.Equal("DENY", Cabecera("X-Frame-Options"));
        Assert.Equal("no-referrer", Cabecera("Referrer-Policy"));
        Assert.Contains("frame-ancestors 'none'", Cabecera("Content-Security-Policy"));
        Assert.True(respuesta.Headers.CacheControl?.NoStore);
        Assert.False(respuesta.Headers.Contains("Server"));
    }

    [Fact]
    public async Task Ruta_inexistente_devuelve_404_con_el_formato_comun() =>
        await AssertProblema(await Client.GetAsync("/api/no-existe"), HttpStatusCode.NotFound);

    [Fact]
    public async Task Metodo_no_admitido_devuelve_405_con_el_formato_comun() =>
        await AssertProblema(await Client.DeleteAsync("/api/Pacientes"), HttpStatusCode.MethodNotAllowed);

    [Fact]
    public async Task Pasado_el_limite_general_devuelve_429()
    {
        var cliente = ClienteCon(("Limites:PeticionesPorMinuto", "3"));

        for (var i = 0; i < 3; i++) await AssertEstado(HttpStatusCode.OK, await cliente.GetAsync("/api/health"));
        var respuesta = await cliente.GetAsync("/api/health");

        await AssertProblema(respuesta, HttpStatusCode.TooManyRequests, "Espere un minuto");
        Assert.Equal("60", string.Join("", respuesta.Headers.GetValues("Retry-After")));
    }

    [Fact]
    public async Task Las_escrituras_tienen_su_propio_limite()
    {
        var cliente = ClienteCon(("Limites:EscriturasPorMinuto", "1"));

        await cliente.PostAsJsonAsync("/api/Especialidades", new { nombre = "" });
        var segunda = await cliente.PostAsJsonAsync("/api/Especialidades", new { nombre = "" });

        await AssertProblema(segunda, HttpStatusCode.TooManyRequests);
        await AssertEstado(HttpStatusCode.OK, await cliente.GetAsync("/api/health"));
    }

    [Fact]
    public async Task En_produccion_no_hay_swagger_y_si_HSTS()
    {
        var cliente = ClienteProduccion("https://novamed-jet.vercel.app");

        await AssertEstado(HttpStatusCode.NotFound, await cliente.GetAsync("/swagger/v1/swagger.json"));
        var salud = await cliente.GetAsync("/api/health");
        await AssertEstado(HttpStatusCode.OK, salud);
        Assert.True(salud.Headers.Contains("Strict-Transport-Security"));
    }

    [Fact]
    public async Task En_produccion_http_redirige_a_https()
    {
        var respuesta = await ClienteProduccion("http://localhost").GetAsync("/api/health");

        await AssertEstado(HttpStatusCode.TemporaryRedirect, respuesta);
        Assert.Equal("https", respuesta.Headers.Location?.Scheme);
    }

    [Fact]
    public async Task Un_dominio_no_permitido_se_rechaza() =>
        await AssertEstado(HttpStatusCode.BadRequest,
            await ClienteProduccion("https://sitio-ajeno.example").GetAsync("/api/health"));

    [Theory]
    [InlineData("http://localhost:5173", true)]
    [InlineData("https://sitio-ajeno.example", false)]
    public async Task CORS_solo_admite_los_origenes_configurados(string origen, bool admitido)
    {
        var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        peticion.Headers.Add("Origin", origen);

        var respuesta = await Client.SendAsync(peticion);

        Assert.Equal(admitido, respuesta.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
