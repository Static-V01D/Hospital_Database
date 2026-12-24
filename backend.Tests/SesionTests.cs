using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using HospitalAPI.Mantenimiento;
using HospitalAPI.Services;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAPI.Tests;

public record YoJson(string Nombre, string? Rol, string Estado);
public record UsuarioJson(Guid IdUsuario, string Correo, string Nombre, string Rol, bool Activo, int? IdDoctor);
public record CreadoJson(UsuarioJson Usuario, string Enlace);
public record PanelDeRolJson(int TotalPacientes, List<ConsultaJson> ConsultasRecientes);

public class SesionTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    // Se arma con las rutas reales: un endpoint nuevo queda cubierto sin tocar la prueba.
    [Fact]
    public async Task Ningun_endpoint_de_datos_responde_sin_sesion()
    {
        var acciones = Fixture.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items;
        Assert.True(acciones.Count > 25);

        foreach (var accion in acciones)
        {
            var metodo = accion.ActionConstraints!.OfType<Microsoft.AspNetCore.Mvc.ActionConstraints.HttpMethodActionConstraint>().Single().HttpMethods.Single();
            var ruta = "/" + accion.AttributeRouteInfo!.Template!.Replace("{id:int}", "1").Replace("{id:guid}", Guid.NewGuid().ToString());
            var peticion = new HttpRequestMessage(new HttpMethod(metodo), ruta);
            if (metodo is "POST" or "PUT") peticion.Content = JsonContent.Create(new { });

            await AssertProblema(await Cliente().SendAsync(peticion), HttpStatusCode.Unauthorized, "Inicie sesión");
        }
    }

    [Fact]
    public async Task Health_es_publico() =>
        await AssertEstado(HttpStatusCode.OK, await Cliente().GetAsync("/api/health"));

    public static TheoryData<string, string> TokensInvalidos() => new()
    {
        { "vencido", Sesiones.Token(Sesiones.AdminId, vence: DateTime.UtcNow.AddMinutes(-5)) },
        { "firmado con otra llave", Sesiones.Token(Sesiones.AdminId, llave: Sesiones.NuevaLlave()) },
        { "de otro emisor", Sesiones.Token(Sesiones.AdminId, emisor: "https://otro.supabase.co/auth/v1") },
        { "de otra audiencia", Sesiones.Token(Sesiones.AdminId, audiencia: "anon") },
        { "sin firma", "eyJhbGciOiJub25lIiwidHlwIjoiSldUIn0." + Sesiones.Token(Sesiones.AdminId).Split('.')[1] + "." },
        { "ilegible", "esto-no-es-un-token" },
    };

    [Theory]
    [MemberData(nameof(TokensInvalidos))]
    public async Task Un_token_invalido_devuelve_401(string caso, string token)
    {
        var respuesta = await Cliente(token).GetAsync("/api/Pacientes");
        Assert.True(respuesta.StatusCode == HttpStatusCode.Unauthorized, $"Token {caso}: {respuesta.StatusCode}");
    }

    [Fact]
    public async Task Una_cuenta_que_no_esta_en_NOVAMED_no_entra()
    {
        // Ni aunque el token diga que es administrador.
        var cliente = Cliente(Sesiones.Token(Guid.NewGuid(), extra: new() { ["rol"] = "admin", ["app_metadata"] = "{\"rol\":\"admin\"}" }));

        await AssertProblema(await cliente.GetAsync("/api/Pacientes"), HttpStatusCode.Forbidden);
        Assert.Equal("sin_acceso", (await Leer<YoJson>(await cliente.GetAsync("/api/Yo"))).Estado);
    }

    [Fact]
    public async Task Desactivar_una_cuenta_la_saca_de_inmediato()
    {
        var (_, medico, id) = await CrearMedicoConSesion();
        await AssertEstado(HttpStatusCode.OK, await medico.GetAsync("/api/Citas"));

        await using var conexion = await Fixture.AbrirComoDueno();
        await conexion.Ejecutar($"update usuario set activo = false where id_usuario = '{id}'");

        await AssertProblema(await medico.GetAsync("/api/Citas"), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Un_administrador_sin_segundo_factor_no_puede_hacer_nada()
    {
        var cliente = Cliente(Sesiones.Token(Sesiones.AdminId, aal: "aal1"));

        await AssertProblema(await cliente.GetAsync("/api/Pacientes"), HttpStatusCode.Forbidden);
        await AssertProblema(await cliente.GetAsync("/api/Usuarios"), HttpStatusCode.Forbidden);
        var yo = await Leer<YoJson>(await cliente.GetAsync("/api/Yo"));
        Assert.Equal("falta_segundo_factor", yo.Estado);
        Assert.Null(yo.Rol);
    }

    [Theory]
    [InlineData("GET", "Consultas")]
    [InlineData("POST", "Consultas")]
    [InlineData("PUT", "Consultas/1")]
    [InlineData("DELETE", "Consultas/1")]
    [InlineData("POST", "Doctores")]
    [InlineData("PUT", "Doctores/1")]
    [InlineData("DELETE", "Doctores/1")]
    [InlineData("POST", "Especialidades")]
    [InlineData("DELETE", "Especialidades/1")]
    [InlineData("GET", "Usuarios")]
    [InlineData("POST", "Usuarios")]
    public async Task Recepcion_no_puede(string metodo, string ruta) => await AssertProhibido(ComoRecepcion(), metodo, ruta);

    [Theory]
    [InlineData("POST", "Citas")]
    [InlineData("PUT", "Citas/1")]
    [InlineData("DELETE", "Citas/1")]
    [InlineData("POST", "Pacientes")]
    [InlineData("PUT", "Pacientes/1")]
    [InlineData("DELETE", "Pacientes/1")]
    [InlineData("DELETE", "Consultas/1")]
    [InlineData("POST", "Doctores")]
    [InlineData("POST", "Especialidades")]
    [InlineData("GET", "Usuarios")]
    public async Task Un_medico_no_puede(string metodo, string ruta) =>
        await AssertProhibido((await CrearMedicoConSesion()).Cliente, metodo, ruta);

    private static async Task AssertProhibido(HttpClient cliente, string metodo, string ruta)
    {
        var peticion = new HttpRequestMessage(new HttpMethod(metodo), $"/api/{ruta}");
        if (metodo is "POST" or "PUT") peticion.Content = JsonContent.Create(new { });
        await AssertProblema(await cliente.SendAsync(peticion), HttpStatusCode.Forbidden, "no tiene permiso");
    }

    [Fact]
    public async Task Recepcion_gestiona_pacientes_y_citas()
    {
        var recepcion = ComoRecepcion();
        var paciente = await Leer<PacienteJson>(await recepcion.PostAsJsonAsync("/api/Pacientes", new { nombre = "Nuevo", apellido = "Ingreso" }), HttpStatusCode.Created);
        var cita = await Leer<CitaJson>(await recepcion.PostAsJsonAsync("/api/Citas", new
        {
            idPaciente = paciente.IdPaciente, idDoctor = (await CrearDoctor()).IdDoctor, fecha = FechaPasada, hora = "10:00:00", motivo = "Ingreso",
        }), HttpStatusCode.Created);

        Assert.False(cita.Atendida);
        await AssertEstado(HttpStatusCode.NoContent, await recepcion.DeleteAsync($"/api/Citas/{cita.IdCita}"));
    }

    [Fact]
    public async Task Recepcion_sabe_si_una_cita_fue_atendida_pero_no_ve_el_diagnostico()
    {
        var consulta = await CrearConsulta();
        var recepcion = ComoRecepcion();

        Assert.True((await Leer<CitaJson>(await recepcion.GetAsync($"/api/Citas/{consulta.IdCita}"))).Atendida);
        Assert.Empty((await Leer<PanelDeRolJson>(await recepcion.GetAsync("/api/Panel/resumen"))).ConsultasRecientes);
        Assert.NotEmpty((await Leer<PanelDeRolJson>(await Client.GetAsync("/api/Panel/resumen"))).ConsultasRecientes);
    }

    [Fact]
    public async Task Un_medico_solo_ve_lo_suyo()
    {
        var (doctor, medico, _) = await CrearMedicoConSesion();
        var propia = await CrearCita(idDoctor: doctor.IdDoctor);
        var ajena = await CrearCita();
        var consultaAjena = await CrearConsulta(ajena.IdCita);

        Assert.Equal(propia.IdCita, Assert.Single(await Leer<List<CitaJson>>(await medico.GetAsync("/api/Citas"))).IdCita);
        Assert.Empty(await Leer<List<CitaJson>>(await medico.GetAsync($"/api/Citas?idDoctor={ajena.IdDoctor}")));
        Assert.Equal(propia.IdPaciente, Assert.Single(await Leer<List<PacienteJson>>(await medico.GetAsync("/api/Pacientes"))).IdPaciente);
        Assert.Empty(await Leer<List<ConsultaJson>>(await medico.GetAsync("/api/Consultas")));
        Assert.Equal(1, (await Leer<PanelDeRolJson>(await medico.GetAsync("/api/Panel/resumen"))).TotalPacientes);

        await AssertProblema(await medico.GetAsync($"/api/Citas/{ajena.IdCita}"), HttpStatusCode.NotFound);
        await AssertProblema(await medico.GetAsync($"/api/Pacientes/{ajena.IdPaciente}"), HttpStatusCode.NotFound);
        await AssertProblema(await medico.GetAsync($"/api/Consultas/{consultaAjena.IdConsulta}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Un_medico_solo_registra_consultas_de_sus_citas()
    {
        var (doctor, medico, _) = await CrearMedicoConSesion();
        var propia = await CrearCita(idDoctor: doctor.IdDoctor);
        var ajena = await CrearCita();
        var consultaAjena = await CrearConsulta();
        object Datos(int idCita) => new { idCita, diagnostico = "Sano", observaciones = "Ninguna" };

        var creada = await Leer<ConsultaJson>(await medico.PostAsJsonAsync("/api/Consultas", Datos(propia.IdCita)), HttpStatusCode.Created);
        await AssertEstado(HttpStatusCode.NoContent, await medico.PutAsJsonAsync($"/api/Consultas/{creada.IdConsulta}", Datos(propia.IdCita)));

        await AssertProblema(await medico.PostAsJsonAsync("/api/Consultas", Datos(ajena.IdCita)), HttpStatusCode.BadRequest, "no existe");
        await AssertProblema(await medico.PutAsJsonAsync($"/api/Consultas/{creada.IdConsulta}", Datos(ajena.IdCita)), HttpStatusCode.BadRequest, "no existe");
        await AssertProblema(await medico.PutAsJsonAsync($"/api/Consultas/{consultaAjena.IdConsulta}", Datos(consultaAjena.IdCita)), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task La_auditoria_dice_quien_hizo_el_cambio()
    {
        var paciente = await Leer<PacienteJson>(
            await ComoRecepcion().PostAsJsonAsync("/api/Pacientes", new { nombre = "Con", apellido = "Autor" }), HttpStatusCode.Created);

        await using var conexion = await Fixture.AbrirComoDueno();
        Assert.Equal(Sesiones.RecepcionId, await conexion.Valor<Guid>(
            "select id_usuario from auditoria where tabla = 'paciente' and id_registro = $1", paciente.IdPaciente.ToString()));
        Assert.Equal(Sesiones.RecepcionId, await conexion.Valor<Guid>(
            "select creado_por from paciente where id_paciente = $1", paciente.IdPaciente));
    }
}

public class UsuariosTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    private static string Correo() => $"{Guid.NewGuid():N}@example.com";

    private async Task<CreadoJson> Crear(object datos) =>
        await Leer<CreadoJson>(await Client.PostAsJsonAsync("/api/Usuarios", datos), HttpStatusCode.Created);

    [Fact]
    public async Task Invitar_crea_la_cuenta_y_devuelve_el_enlace()
    {
        var correo = Correo();

        var creado = await Crear(new { correo = $" {correo.ToUpperInvariant()} ", nombre = "Nueva Persona", rol = "recepcion" });

        Assert.Equal(correo, creado.Usuario.Correo);
        Assert.Contains("/#/acceso?tipo=invite&codigo=codigo-invitacion", creado.Enlace);
        await AssertEstado(HttpStatusCode.OK, await Cliente(Sesiones.Token(creado.Usuario.IdUsuario, aal: "aal1")).GetAsync("/api/Pacientes"));
        Assert.Contains(await Leer<List<UsuarioJson>>(await Client.GetAsync("/api/Usuarios")), u => u.Correo == correo);
    }

    [Fact]
    public async Task Correo_repetido_devuelve_409()
    {
        var correo = Correo();
        await Crear(new { correo, nombre = "Una", rol = "recepcion" });

        await AssertProblema(await Client.PostAsJsonAsync("/api/Usuarios", new { correo, nombre = "Dos", rol = "recepcion" }), HttpStatusCode.Conflict, "correo");
    }

    [Theory]
    [InlineData("jefe", "rol")]
    [InlineData("medico", "idDoctor")]
    public async Task Rol_invalido_o_medico_sin_ficha_devuelve_400(string rol, string campo) =>
        await AssertProblema(await Client.PostAsJsonAsync("/api/Usuarios", new { correo = Correo(), nombre = "X", rol }), HttpStatusCode.BadRequest, campo: campo);

    [Fact]
    public async Task Un_medico_solo_puede_tener_una_cuenta()
    {
        var (doctor, _, _) = await CrearMedicoConSesion();

        await AssertProblema(await Client.PostAsJsonAsync("/api/Usuarios",
            new { correo = Correo(), nombre = "Otro", rol = "medico", idDoctor = doctor.IdDoctor }), HttpStatusCode.Conflict, "ya está enlazado");
        await AssertProblema(await Client.DeleteAsync($"/api/Doctores/{doctor.IdDoctor}"), HttpStatusCode.Conflict, "cuenta de acceso");
    }

    [Theory]
    [InlineData("recepcion", true)]
    [InlineData("admin", false)]
    public async Task Un_administrador_no_puede_quitarse_el_acceso(string rol, bool activo) =>
        await AssertProblema(await Client.PutAsJsonAsync($"/api/Usuarios/{Sesiones.AdminId}", new { nombre = "Yo", rol, activo }),
            HttpStatusCode.Conflict, "su propi");

    [Fact]
    public async Task Cambiar_el_rol_surte_efecto_en_la_sesion_abierta()
    {
        var id = (await Crear(new { correo = Correo(), nombre = "Cambia", rol = "recepcion" })).Usuario.IdUsuario;
        var sesion = Cliente(Sesiones.Token(id, aal: "aal1"));
        await AssertEstado(HttpStatusCode.OK, await sesion.GetAsync("/api/Pacientes"));

        await AssertEstado(HttpStatusCode.NoContent, await Client.PutAsJsonAsync($"/api/Usuarios/{id}", new { nombre = "Cambia", rol = "recepcion", activo = false }));

        await AssertEstado(HttpStatusCode.Forbidden, await sesion.GetAsync("/api/Pacientes"));
        await AssertProblema(await Client.PostAsync($"/api/Usuarios/{id}/enlace", null), HttpStatusCode.Conflict, "desactivada");
    }

    [Fact]
    public async Task Enlace_para_cambiar_la_contrasena()
    {
        var id = (await Crear(new { correo = Correo(), nombre = "Olvida", rol = "recepcion" })).Usuario.IdUsuario;

        var respuesta = await Leer<CreadoJson>(await Client.PostAsync($"/api/Usuarios/{id}/enlace", null));

        Assert.Contains("tipo=recovery&codigo=codigo-recuperacion", respuesta.Enlace);
    }

    [Fact]
    public async Task Si_la_base_rechaza_la_cuenta_se_borra_la_de_Supabase()
    {
        // Dos invitaciones simultáneas al mismo correo: una gana, la otra se deshace.
        var correo = Correo();
        var falsas = (CuentasFalsas)Fixture.Services.GetRequiredService<ICuentasSupabase>();
        var antes = falsas.Borradas.Count;

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            Client.PostAsJsonAsync("/api/Usuarios", new { correo, nombre = "Doble", rol = "recepcion" })));

        Assert.Single(respuestas, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(respuestas, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict));
        Assert.True(falsas.Borradas.Count - antes <= 3);
    }
}
