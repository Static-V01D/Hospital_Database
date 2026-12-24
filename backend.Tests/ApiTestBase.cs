using System.Net;
using System.Net.Http.Json;
using HospitalAPI.Mantenimiento;

namespace HospitalAPI.Tests;

// Forma del JSON que devuelve la API. Fecha y hora se leen como texto para
// comprobar el formato exacto del que depende el frontend.
public record EspecialidadJson(int IdEspecialidad, string Nombre);
public record DoctorJson(int IdDoctor, string Nombre, string Apellido, int IdEspecialidad, EspecialidadJson? Especialidad);
public record PacienteJson(int IdPaciente, string Nombre, string Apellido, string? FechaNacimiento, string Telefono, string Email);
public record CitaJson(int IdCita, int IdPaciente, int IdDoctor, string Fecha, string Hora, string Motivo, bool Atendida, PacienteJson? Paciente, DoctorJson? Doctor);
public record ConsultaJson(int IdConsulta, int IdCita, string Diagnostico, string Observaciones);
public record ProblemaJson(string? Title, int? Status, string? Detail, Dictionary<string, string[]>? Errors);

[Collection(ApiCollection.Name)]
public abstract class ApiTestBase
{
    /// <summary>Fecha pasada: una cita en este día admite consulta.</summary>
    protected const string FechaPasada = "2025-03-10";

    protected readonly ApiFixture Fixture;
    protected readonly HttpClient Client;

    protected ApiTestBase(ApiFixture fixture)
    {
        Fixture = fixture;
        Client = fixture.CreateClient().ConToken(Sesiones.Token(Sesiones.AdminId));
    }

    /// <summary>Cliente sin sesión, o con el token indicado.</summary>
    protected HttpClient Cliente(string? token = null)
    {
        var cliente = Fixture.CreateClient();
        return token is null ? cliente : cliente.ConToken(token);
    }

    protected HttpClient ComoRecepcion() => Cliente(Sesiones.Token(Sesiones.RecepcionId, aal: "aal1"));

    /// <summary>Crea un médico con su cuenta y devuelve un cliente con su sesión.</summary>
    protected async Task<(DoctorJson Doctor, HttpClient Cliente, Guid Id)> CrearMedicoConSesion()
    {
        var doctor = await CrearDoctor();
        var id = Guid.NewGuid();
        await using var conexion = await Fixture.AbrirComoDueno();
        await conexion.Ejecutar($"""
            insert into usuario (id_usuario, correo, nombre, rol, id_doctor)
            values ('{id}', '{id}@example.com', 'Médico de Prueba', 'medico', {doctor.IdDoctor})
            """);
        return (doctor, Cliente(Sesiones.Token(id, aal: "aal1")), id);
    }

    protected static string Unico(string prefijo) => $"{prefijo} {Guid.NewGuid().ToString("N")[..8]}";

    /// <summary>Una fecha futura respecto al día en que corre la prueba.</summary>
    protected static string FechaFutura(int dias = 30) => DateTime.UtcNow.AddDays(dias).ToString("yyyy-MM-dd");

    protected static async Task<T> Leer<T>(HttpResponseMessage respuesta, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        await AssertEstado(esperado, respuesta);
        return (await respuesta.Content.ReadFromJsonAsync<T>())!;
    }

    protected static async Task AssertEstado(HttpStatusCode esperado, HttpResponseMessage respuesta)
    {
        if (respuesta.StatusCode == esperado) return;
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.Fail($"Se esperaba {(int)esperado} y llegó {(int)respuesta.StatusCode}: {(cuerpo.Length > 300 ? cuerpo[..300] : cuerpo)}");
    }

    /// <summary>
    /// La respuesta es un error con el formato común de la API: código exacto,
    /// tipo problem+json, mensaje en "detail" y ninguna traza interna.
    /// </summary>
    protected static async Task<ProblemaJson> AssertProblema(
        HttpResponseMessage respuesta, HttpStatusCode esperado, string? detalleContiene = null, string? campo = null)
    {
        await AssertEstado(esperado, respuesta);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);

        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Exception", cuerpo);
        Assert.DoesNotContain("   at ", cuerpo);
        Assert.DoesNotContain("Npgsql", cuerpo);

        var problema = (await respuesta.Content.ReadFromJsonAsync<ProblemaJson>())!;
        Assert.Equal((int)esperado, problema.Status);
        Assert.False(string.IsNullOrWhiteSpace(problema.Detail), "El error debe traer un mensaje en 'detail'.");
        if (detalleContiene is not null) Assert.Contains(detalleContiene, problema.Detail);
        if (campo is not null) Assert.True(problema.Errors?.ContainsKey(campo), $"Faltó el error del campo '{campo}': {cuerpo}");
        return problema;
    }

    // ---------- constructores de datos ----------

    protected async Task<EspecialidadJson> CrearEspecialidad(string? nombre = null) =>
        await Leer<EspecialidadJson>(
            await Client.PostAsJsonAsync("/api/Especialidades", new { nombre = nombre ?? Unico("Especialidad") }),
            HttpStatusCode.Created);

    protected async Task<DoctorJson> CrearDoctor(int? idEspecialidad = null)
    {
        var especialidad = idEspecialidad ?? (await CrearEspecialidad()).IdEspecialidad;
        return await Leer<DoctorJson>(
            await Client.PostAsJsonAsync("/api/Doctores", new { nombre = "Doctora", apellido = Unico("Prueba"), idEspecialidad = especialidad }),
            HttpStatusCode.Created);
    }

    protected async Task<PacienteJson> CrearPaciente(string apellido = "Prueba", string? fechaNacimiento = "1990-05-17") =>
        await Leer<PacienteJson>(
            await Client.PostAsJsonAsync("/api/Pacientes", new
            {
                nombre = "Paciente",
                apellido,
                fechaNacimiento,
                telefono = "7875550000",
                email = "paciente.prueba@example.com",
            }),
            HttpStatusCode.Created);

    protected async Task<CitaJson> CrearCita(int? idPaciente = null, int? idDoctor = null, string fecha = FechaPasada, string hora = "09:15:00")
    {
        var paciente = idPaciente ?? (await CrearPaciente()).IdPaciente;
        var doctor = idDoctor ?? (await CrearDoctor()).IdDoctor;
        return await Leer<CitaJson>(
            await Client.PostAsJsonAsync("/api/Citas", new { idPaciente = paciente, idDoctor = doctor, fecha, hora, motivo = "Cita de prueba" }),
            HttpStatusCode.Created);
    }

    protected async Task<ConsultaJson> CrearConsulta(int? idCita = null)
    {
        var cita = idCita ?? (await CrearCita()).IdCita;
        return await Leer<ConsultaJson>(
            await Client.PostAsJsonAsync("/api/Consultas", new { idCita = cita, diagnostico = "Diagnóstico de prueba", observaciones = "Sin observaciones" }),
            HttpStatusCode.Created);
    }
}
