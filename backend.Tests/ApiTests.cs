using System.Net;
using System.Net.Http.Json;
using System.Text;
using HospitalAPI.Data;
using HospitalAPI.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAPI.Tests;

public class AislamientoTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public void Todas_las_tablas_usan_el_esquema_de_pruebas()
    {
        using var scope = Fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        foreach (var tipo in new[] { typeof(Especialidad), typeof(Doctor), typeof(Paciente), typeof(Cita), typeof(Consulta) })
            Assert.Equal(ApiFixture.TestSchema, db.Model.FindEntityType(tipo)!.GetSchema());
    }

    [Fact]
    public async Task Health_confirma_la_conexion()
    {
        var respuesta = await Client.GetAsync("/api/health");

        await AssertEstado(HttpStatusCode.OK, respuesta);
        Assert.Contains("\"status\":\"ok\"", await respuesta.Content.ReadAsStringAsync());
    }
}

public class EspecialidadesTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public async Task Crear_devuelve_201_con_id_y_se_puede_leer()
    {
        var nombre = Unico("Cardiología");

        var creada = await CrearEspecialidad(nombre);

        Assert.True(creada.IdEspecialidad > 0);
        var leida = await Leer<EspecialidadJson>(await Client.GetAsync($"/api/Especialidades/{creada.IdEspecialidad}"));
        Assert.Equal(nombre, leida.Nombre);
    }

    [Fact]
    public async Task Listar_incluye_la_creada()
    {
        var creada = await CrearEspecialidad();

        var lista = await Leer<List<EspecialidadJson>>(await Client.GetAsync("/api/Especialidades"));

        Assert.Contains(lista, e => e.IdEspecialidad == creada.IdEspecialidad && e.Nombre == creada.Nombre);
    }

    [Fact]
    public async Task Editar_cambia_el_nombre()
    {
        var creada = await CrearEspecialidad();
        var nuevo = Unico("Neurología");

        var respuesta = await Client.PutAsJsonAsync($"/api/Especialidades/{creada.IdEspecialidad}", new { nombre = nuevo });

        await AssertEstado(HttpStatusCode.NoContent, respuesta);
        var leida = await Leer<EspecialidadJson>(await Client.GetAsync($"/api/Especialidades/{creada.IdEspecialidad}"));
        Assert.Equal(nuevo, leida.Nombre);
    }

    [Fact]
    public async Task Al_editar_manda_el_id_de_la_ruta_y_se_ignora_el_del_cuerpo()
    {
        var objetivo = await CrearEspecialidad();
        var otra = await CrearEspecialidad();
        var nuevo = Unico("Renombrada");

        var respuesta = await Client.PutAsJsonAsync($"/api/Especialidades/{objetivo.IdEspecialidad}",
            new { idEspecialidad = otra.IdEspecialidad, nombre = nuevo });

        await AssertEstado(HttpStatusCode.NoContent, respuesta);
        Assert.Equal(nuevo, (await Leer<EspecialidadJson>(await Client.GetAsync($"/api/Especialidades/{objetivo.IdEspecialidad}"))).Nombre);
        Assert.Equal(otra.Nombre, (await Leer<EspecialidadJson>(await Client.GetAsync($"/api/Especialidades/{otra.IdEspecialidad}"))).Nombre);
    }

    [Fact]
    public async Task Al_crear_se_ignora_el_id_enviado()
    {
        var respuesta = await Client.PostAsJsonAsync("/api/Especialidades", new { idEspecialidad = 987654, nombre = Unico("Con id") });

        var creada = await Leer<EspecialidadJson>(respuesta, HttpStatusCode.Created);
        Assert.NotEqual(987654, creada.IdEspecialidad);
    }

    [Fact]
    public async Task El_nombre_se_guarda_sin_espacios_sobrantes()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];

        var creada = await CrearEspecialidad($"   Medicina    Interna {sufijo}  ");

        Assert.Equal($"Medicina Interna {sufijo}", creada.Nombre);
    }

    [Fact]
    public async Task Nombre_vacio_devuelve_400()
    {
        var respuesta = await Client.PostAsJsonAsync("/api/Especialidades", new { nombre = "   " });

        await AssertProblema(respuesta, HttpStatusCode.BadRequest, "Escriba el nombre", campo: "nombre");
    }

    [Fact]
    public async Task Caracter_nulo_en_el_texto_devuelve_400()
    {
        var respuesta = await Client.PostAsJsonAsync("/api/Especialidades", new { nombre = Unico("Nulo\0") });

        await AssertProblema(respuesta, HttpStatusCode.BadRequest, "caracteres no permitidos");
    }

    [Fact]
    public async Task Nombre_demasiado_largo_devuelve_400()
    {
        var respuesta = await Client.PostAsJsonAsync("/api/Especialidades", new { nombre = new string('a', 101) });

        await AssertProblema(respuesta, HttpStatusCode.BadRequest, "100 caracteres", campo: "nombre");
    }

    [Fact]
    public async Task Nombre_repetido_sin_distinguir_mayusculas_ni_acentos_devuelve_409()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        await CrearEspecialidad($"Oftalmología {sufijo}");

        var respuesta = await Client.PostAsJsonAsync("/api/Especialidades", new { nombre = $"OFTALMOLOGIA {sufijo}" });

        await AssertProblema(respuesta, HttpStatusCode.Conflict, "Ya existe una especialidad");
    }

    [Fact]
    public async Task Renombrar_a_un_nombre_existente_devuelve_409_pero_conservar_el_propio_no()
    {
        var a = await CrearEspecialidad();
        var b = await CrearEspecialidad();

        await AssertProblema(
            await Client.PutAsJsonAsync($"/api/Especialidades/{b.IdEspecialidad}", new { nombre = a.Nombre }),
            HttpStatusCode.Conflict);
        await AssertEstado(HttpStatusCode.NoContent,
            await Client.PutAsJsonAsync($"/api/Especialidades/{a.IdEspecialidad}", new { nombre = a.Nombre }));
    }

    [Fact]
    public async Task Borrar_la_elimina()
    {
        var creada = await CrearEspecialidad();

        await AssertEstado(HttpStatusCode.NoContent, await Client.DeleteAsync($"/api/Especialidades/{creada.IdEspecialidad}"));

        await AssertProblema(await Client.GetAsync($"/api/Especialidades/{creada.IdEspecialidad}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Id_inexistente_devuelve_404_al_leer_editar_y_borrar()
    {
        await AssertProblema(await Client.GetAsync("/api/Especialidades/99999999"), HttpStatusCode.NotFound);
        await AssertProblema(await Client.PutAsJsonAsync("/api/Especialidades/99999999", new { nombre = Unico("No existe") }), HttpStatusCode.NotFound);
        await AssertProblema(await Client.DeleteAsync("/api/Especialidades/99999999"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Borrar_con_doctores_devuelve_409_y_no_borra()
    {
        var especialidad = await CrearEspecialidad();
        await CrearDoctor(especialidad.IdEspecialidad);

        await AssertProblema(await Client.DeleteAsync($"/api/Especialidades/{especialidad.IdEspecialidad}"),
            HttpStatusCode.Conflict, "1 médico asignado");

        await AssertEstado(HttpStatusCode.OK, await Client.GetAsync($"/api/Especialidades/{especialidad.IdEspecialidad}"));
    }
}

public class DoctoresTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public async Task Crear_devuelve_la_especialidad_anidada()
    {
        var especialidad = await CrearEspecialidad();

        var doctor = await CrearDoctor(especialidad.IdEspecialidad);

        Assert.True(doctor.IdDoctor > 0);
        Assert.Equal(especialidad.IdEspecialidad, doctor.IdEspecialidad);
        Assert.Equal(especialidad.Nombre, doctor.Especialidad?.Nombre);
    }

    [Fact]
    public async Task Listar_incluye_la_especialidad_de_cada_doctor()
    {
        var doctor = await CrearDoctor();

        var lista = await Leer<List<DoctorJson>>(await Client.GetAsync("/api/Doctores"));

        var enLista = Assert.Single(lista, d => d.IdDoctor == doctor.IdDoctor);
        Assert.NotNull(enLista.Especialidad);
    }

    [Fact]
    public async Task Filtrar_por_especialidad_devuelve_solo_sus_doctores()
    {
        var especialidad = await CrearEspecialidad();
        var propio = await CrearDoctor(especialidad.IdEspecialidad);
        var ajeno = await CrearDoctor();

        var lista = await Leer<List<DoctorJson>>(await Client.GetAsync($"/api/Doctores?idEspecialidad={especialidad.IdEspecialidad}"));

        Assert.Equal([propio.IdDoctor], lista.Select(d => d.IdDoctor));
        Assert.DoesNotContain(lista, d => d.IdDoctor == ajeno.IdDoctor);
    }

    [Fact]
    public async Task Editar_cambia_apellido_y_especialidad()
    {
        var doctor = await CrearDoctor();
        var otra = await CrearEspecialidad();

        var respuesta = await Client.PutAsJsonAsync($"/api/Doctores/{doctor.IdDoctor}",
            new { idDoctor = doctor.IdDoctor, nombre = doctor.Nombre, apellido = "Editado", idEspecialidad = otra.IdEspecialidad });

        await AssertEstado(HttpStatusCode.NoContent, respuesta);
        var leido = await Leer<DoctorJson>(await Client.GetAsync($"/api/Doctores/{doctor.IdDoctor}"));
        Assert.Equal("Editado", leido.Apellido);
        Assert.Equal(otra.IdEspecialidad, leido.IdEspecialidad);
    }

    [Fact]
    public async Task Nombre_y_apellido_vacios_devuelven_400()
    {
        var especialidad = await CrearEspecialidad();

        var respuesta = await Client.PostAsJsonAsync("/api/Doctores",
            new { nombre = "", apellido = "", idEspecialidad = especialidad.IdEspecialidad });

        var problema = await AssertProblema(respuesta, HttpStatusCode.BadRequest, campo: "nombre");
        Assert.True(problema.Errors!.ContainsKey("apellido"));
    }

    [Fact]
    public async Task Especialidad_inexistente_devuelve_400()
    {
        var respuesta = await Client.PostAsJsonAsync("/api/Doctores",
            new { nombre = "Sin", apellido = "Especialidad", idEspecialidad = 99999999 });

        await AssertProblema(respuesta, HttpStatusCode.BadRequest, "especialidad indicada no existe", campo: "idEspecialidad");
    }

    [Fact]
    public async Task Editar_un_id_inexistente_devuelve_404()
    {
        var especialidad = await CrearEspecialidad();

        var respuesta = await Client.PutAsJsonAsync("/api/Doctores/99999999",
            new { nombre = "No", apellido = "Existe", idEspecialidad = especialidad.IdEspecialidad });

        await AssertProblema(respuesta, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Borrar_lo_elimina()
    {
        var doctor = await CrearDoctor();

        await AssertEstado(HttpStatusCode.NoContent, await Client.DeleteAsync($"/api/Doctores/{doctor.IdDoctor}"));

        await AssertProblema(await Client.GetAsync($"/api/Doctores/{doctor.IdDoctor}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Borrar_con_citas_devuelve_409()
    {
        var doctor = await CrearDoctor();
        await CrearCita(idDoctor: doctor.IdDoctor);

        await AssertProblema(await Client.DeleteAsync($"/api/Doctores/{doctor.IdDoctor}"), HttpStatusCode.Conflict, "1 cita registrada");
    }
}

public class PacientesTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public async Task Crear_conserva_la_fecha_de_nacimiento()
    {
        var paciente = await CrearPaciente(fechaNacimiento: "1990-05-17");

        Assert.True(paciente.IdPaciente > 0);
        Assert.Equal("1990-05-17T00:00:00", paciente.FechaNacimiento);
    }

    [Fact]
    public async Task Crear_solo_con_nombre_y_apellido_deja_los_opcionales_vacios()
    {
        var respuesta = await Client.PostAsJsonAsync("/api/Pacientes", new { nombre = "Solo", apellido = "Nombre" });

        var paciente = await Leer<PacienteJson>(respuesta, HttpStatusCode.Created);
        Assert.Null(paciente.FechaNacimiento);
        Assert.Equal("", paciente.Telefono);
        Assert.Equal("", paciente.Email);
    }

    [Fact]
    public async Task Acentos_y_enie_se_guardan_intactos()
    {
        var creado = await CrearPaciente(apellido: "Quiñones Meléndez");

        var leido = await Leer<PacienteJson>(await Client.GetAsync($"/api/Pacientes/{creado.IdPaciente}"));

        Assert.Equal("Quiñones Meléndez", leido.Apellido);
    }

    [Fact]
    public async Task Listar_incluye_el_creado()
    {
        var creado = await CrearPaciente();

        var lista = await Leer<List<PacienteJson>>(await Client.GetAsync("/api/Pacientes"));

        Assert.Contains(lista, p => p.IdPaciente == creado.IdPaciente);
    }

    [Fact]
    public async Task Buscar_encuentra_por_apellido_sin_distinguir_mayusculas()
    {
        var apellido = $"Zzbuscado{Guid.NewGuid().ToString("N")[..6]}";
        var creado = await CrearPaciente(apellido: apellido);
        await CrearPaciente(apellido: "Otro");

        var lista = await Leer<List<PacienteJson>>(await Client.GetAsync($"/api/Pacientes?buscar={apellido.ToUpperInvariant()}"));

        Assert.Equal([creado.IdPaciente], lista.Select(p => p.IdPaciente));
    }

    [Fact]
    public async Task Buscar_trata_los_comodines_como_texto()
    {
        await CrearPaciente();

        var lista = await Leer<List<PacienteJson>>(await Client.GetAsync("/api/Pacientes?buscar=%25_%25"));

        Assert.Empty(lista);
    }

    [Fact]
    public async Task Editar_actualiza_todos_los_campos()
    {
        var paciente = await CrearPaciente();

        var respuesta = await Client.PutAsJsonAsync($"/api/Pacientes/{paciente.IdPaciente}", new
        {
            nombre = "Ana María",
            apellido = "Editado",
            fechaNacimiento = "1985-01-02",
            telefono = "9395551234",
            email = "ana.editado@example.com",
        });

        await AssertEstado(HttpStatusCode.NoContent, respuesta);
        var leido = await Leer<PacienteJson>(await Client.GetAsync($"/api/Pacientes/{paciente.IdPaciente}"));
        Assert.Equal("Ana María", leido.Nombre);
        Assert.Equal("Editado", leido.Apellido);
        Assert.Equal("1985-01-02T00:00:00", leido.FechaNacimiento);
        Assert.Equal("9395551234", leido.Telefono);
        Assert.Equal("ana.editado@example.com", leido.Email);
    }

    [Fact]
    public async Task Editar_un_id_inexistente_devuelve_404()
    {
        var respuesta = await Client.PutAsJsonAsync("/api/Pacientes/99999999", new { nombre = "No", apellido = "Existe" });

        await AssertProblema(respuesta, HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("no-es-un-correo", "7875550000", "1990-01-01", "email")]
    [InlineData("ok@example.com", "abc", "1990-01-01", "telefono")]
    [InlineData("ok@example.com", "123", "1990-01-01", "telefono")]
    [InlineData("ok@example.com", "7875550000", "1850-01-01", "fechaNacimiento")]
    public async Task Datos_con_formato_invalido_devuelven_400(string email, string telefono, string fechaNacimiento, string campo)
    {
        var respuesta = await Client.PostAsJsonAsync("/api/Pacientes",
            new { nombre = "Paciente", apellido = "Inválido", fechaNacimiento, telefono, email });

        await AssertProblema(respuesta, HttpStatusCode.BadRequest, campo: campo);
    }

    [Fact]
    public async Task Fecha_de_nacimiento_futura_devuelve_400()
    {
        var respuesta = await Client.PostAsJsonAsync("/api/Pacientes",
            new { nombre = "Paciente", apellido = "Futuro", fechaNacimiento = FechaFutura() });

        await AssertProblema(respuesta, HttpStatusCode.BadRequest, "no puede ser futura", campo: "fechaNacimiento");
    }

    [Fact]
    public async Task Fecha_con_formato_ilegible_devuelve_400_sin_detalles_internos()
    {
        var cuerpo = new StringContent("""{"nombre":"Paciente","apellido":"Roto","fechaNacimiento":"ayer"}""", Encoding.UTF8, "application/json");

        var problema = await AssertProblema(await Client.PostAsync("/api/Pacientes", cuerpo), HttpStatusCode.BadRequest, campo: "fechaNacimiento");

        Assert.DoesNotContain("JSON", problema.Detail);
        Assert.DoesNotContain("System.", problema.Detail);
    }

    [Fact]
    public async Task Borrar_lo_elimina()
    {
        var paciente = await CrearPaciente();

        await AssertEstado(HttpStatusCode.NoContent, await Client.DeleteAsync($"/api/Pacientes/{paciente.IdPaciente}"));

        await AssertProblema(await Client.GetAsync($"/api/Pacientes/{paciente.IdPaciente}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Borrar_con_citas_devuelve_409_y_no_borra()
    {
        var paciente = await CrearPaciente();
        await CrearCita(idPaciente: paciente.IdPaciente, hora: "09:00:00");
        await CrearCita(idPaciente: paciente.IdPaciente, hora: "10:00:00");

        await AssertProblema(await Client.DeleteAsync($"/api/Pacientes/{paciente.IdPaciente}"), HttpStatusCode.Conflict, "2 citas registradas");

        await AssertEstado(HttpStatusCode.OK, await Client.GetAsync($"/api/Pacientes/{paciente.IdPaciente}"));
    }
}

public class CitasTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public async Task Crear_guarda_fecha_y_hora_exactas()
    {
        var cita = await CrearCita(fecha: "2026-12-20", hora: "09:15:00");

        Assert.True(cita.IdCita > 0);
        Assert.Equal("2026-12-20T00:00:00", cita.Fecha);
        Assert.Equal("09:15:00", cita.Hora);
    }

    [Fact]
    public async Task Leer_incluye_paciente_y_doctor()
    {
        var paciente = await CrearPaciente(apellido: "Anidado");
        var doctor = await CrearDoctor();
        var creada = await CrearCita(paciente.IdPaciente, doctor.IdDoctor);

        var leida = await Leer<CitaJson>(await Client.GetAsync($"/api/Citas/{creada.IdCita}"));

        Assert.Equal("Anidado", leida.Paciente?.Apellido);
        Assert.Equal(doctor.Apellido, leida.Doctor?.Apellido);
    }

    [Fact]
    public async Task Listar_incluye_la_creada_con_sus_relaciones()
    {
        var creada = await CrearCita();

        var lista = await Leer<List<CitaJson>>(await Client.GetAsync("/api/Citas"));

        var enLista = Assert.Single(lista, c => c.IdCita == creada.IdCita);
        Assert.NotNull(enLista.Paciente);
        Assert.NotNull(enLista.Doctor);
    }

    [Fact]
    public async Task Filtrar_por_doctor_paciente_y_rango_de_fechas()
    {
        var doctor = await CrearDoctor();
        var paciente = await CrearPaciente();
        var enero = await CrearCita(paciente.IdPaciente, doctor.IdDoctor, fecha: "2024-01-10");
        var febrero = await CrearCita(paciente.IdPaciente, doctor.IdDoctor, fecha: "2024-02-10");
        var marzoOtroPaciente = await CrearCita(idDoctor: doctor.IdDoctor, fecha: "2024-03-10");

        async Task<int[]> Ids(string query) =>
            (await Leer<List<CitaJson>>(await Client.GetAsync($"/api/Citas?{query}"))).Select(c => c.IdCita).ToArray();

        Assert.Equal([enero.IdCita, febrero.IdCita, marzoOtroPaciente.IdCita], await Ids($"idDoctor={doctor.IdDoctor}"));
        Assert.Equal([enero.IdCita, febrero.IdCita], await Ids($"idPaciente={paciente.IdPaciente}"));
        Assert.Equal([febrero.IdCita, marzoOtroPaciente.IdCita], await Ids($"idDoctor={doctor.IdDoctor}&desde=2024-02-10"));
        Assert.Equal([enero.IdCita, febrero.IdCita], await Ids($"idDoctor={doctor.IdDoctor}&hasta=2024-02-10"));
        Assert.Equal([febrero.IdCita], await Ids($"idDoctor={doctor.IdDoctor}&desde=2024-02-01&hasta=2024-02-28"));
    }

    [Fact]
    public async Task Editar_cambia_fecha_hora_y_motivo()
    {
        var cita = await CrearCita();

        var respuesta = await Client.PutAsJsonAsync($"/api/Citas/{cita.IdCita}", new
        {
            idCita = cita.IdCita,
            idPaciente = cita.IdPaciente,
            idDoctor = cita.IdDoctor,
            fecha = "2026-12-21",
            hora = "14:45:00",
            motivo = "Cita editada",
        });

        await AssertEstado(HttpStatusCode.NoContent, respuesta);
        var leida = await Leer<CitaJson>(await Client.GetAsync($"/api/Citas/{cita.IdCita}"));
        Assert.Equal("2026-12-21T00:00:00", leida.Fecha);
        Assert.Equal("14:45:00", leida.Hora);
        Assert.Equal("Cita editada", leida.Motivo);
    }

    [Fact]
    public async Task Editar_un_id_inexistente_devuelve_404()
    {
        var cita = await CrearCita();

        var respuesta = await Client.PutAsJsonAsync("/api/Citas/99999999",
            new { idPaciente = cita.IdPaciente, idDoctor = cita.IdDoctor, fecha = "2026-12-23", hora = "08:00:00", motivo = "x" });

        await AssertProblema(respuesta, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Paciente_o_medico_inexistente_devuelve_400()
    {
        var doctor = await CrearDoctor();
        var paciente = await CrearPaciente();

        await AssertProblema(
            await Client.PostAsJsonAsync("/api/Citas", new { idPaciente = 99999999, idDoctor = doctor.IdDoctor, fecha = "2026-12-20", hora = "10:00:00", motivo = "x" }),
            HttpStatusCode.BadRequest, "paciente indicado no existe", campo: "idPaciente");
        await AssertProblema(
            await Client.PostAsJsonAsync("/api/Citas", new { idPaciente = paciente.IdPaciente, idDoctor = 99999999, fecha = "2026-12-20", hora = "10:00:00", motivo = "x" }),
            HttpStatusCode.BadRequest, "médico indicado no existe", campo: "idDoctor");
    }

    [Theory]
    [InlineData("""{"idPaciente":1,"idDoctor":1,"fecha":"2026-12-20","hora":"10:00:00"}""", "motivo")]
    [InlineData("""{"idPaciente":1,"idDoctor":1,"fecha":"2026-12-20","motivo":"x"}""", "hora")]
    [InlineData("""{"idPaciente":1,"idDoctor":1,"hora":"10:00:00","motivo":"x"}""", "fecha")]
    [InlineData("""{"idDoctor":1,"fecha":"2026-12-20","hora":"10:00:00","motivo":"x"}""", "idPaciente")]
    [InlineData("""{"idPaciente":1,"idDoctor":1,"fecha":"2026-12-20","hora":"10:00:30","motivo":"x"}""", "hora")]
    [InlineData("""{"idPaciente":1,"idDoctor":1,"fecha":"2026-12-20","hora":"25:00:00","motivo":"x"}""", "hora")]
    [InlineData("""{"idPaciente":1,"idDoctor":1,"fecha":"0001-01-01","hora":"10:00:00","motivo":"x"}""", "fecha")]
    public async Task Campos_faltantes_o_invalidos_devuelven_400(string json, string campo)
    {
        var respuesta = await Client.PostAsync("/api/Citas", new StringContent(json, Encoding.UTF8, "application/json"));

        await AssertProblema(respuesta, HttpStatusCode.BadRequest, campo: campo);
    }

    [Fact]
    public async Task Doble_reserva_del_mismo_medico_devuelve_409()
    {
        var doctor = await CrearDoctor();
        await CrearCita(idDoctor: doctor.IdDoctor, fecha: "2026-12-22", hora: "10:00:00");
        var otroPaciente = await CrearPaciente();

        var respuesta = await Client.PostAsJsonAsync("/api/Citas",
            new { idPaciente = otroPaciente.IdPaciente, idDoctor = doctor.IdDoctor, fecha = "2026-12-22", hora = "10:00:00", motivo = "Choque" });

        await AssertProblema(respuesta, HttpStatusCode.Conflict, "El médico ya tiene una cita");
    }

    [Fact]
    public async Task Doble_reserva_del_mismo_paciente_devuelve_409()
    {
        var paciente = await CrearPaciente();
        await CrearCita(idPaciente: paciente.IdPaciente, fecha: "2026-12-22", hora: "11:00:00");
        var otroDoctor = await CrearDoctor();

        var respuesta = await Client.PostAsJsonAsync("/api/Citas",
            new { idPaciente = paciente.IdPaciente, idDoctor = otroDoctor.IdDoctor, fecha = "2026-12-22", hora = "11:00:00", motivo = "Choque" });

        await AssertProblema(respuesta, HttpStatusCode.Conflict, "El paciente ya tiene otra cita");
    }

    [Fact]
    public async Task Mismo_medico_a_otra_hora_o_en_otro_dia_si_se_permite()
    {
        var doctor = await CrearDoctor();
        await CrearCita(idDoctor: doctor.IdDoctor, fecha: "2026-12-22", hora: "12:00:00");

        await CrearCita(idDoctor: doctor.IdDoctor, fecha: "2026-12-22", hora: "12:30:00");
        await CrearCita(idDoctor: doctor.IdDoctor, fecha: "2026-12-23", hora: "12:00:00");
    }

    [Fact]
    public async Task Editar_sin_cambiar_el_horario_no_choca_consigo_misma_pero_si_con_otra()
    {
        var doctor = await CrearDoctor();
        var primera = await CrearCita(idDoctor: doctor.IdDoctor, fecha: "2026-12-24", hora: "09:00:00");
        var segunda = await CrearCita(idDoctor: doctor.IdDoctor, fecha: "2026-12-24", hora: "10:00:00");

        object Cuerpo(CitaJson c, string hora) => new { idPaciente = c.IdPaciente, idDoctor = c.IdDoctor, fecha = "2026-12-24", hora, motivo = "Editada" };

        await AssertEstado(HttpStatusCode.NoContent, await Client.PutAsJsonAsync($"/api/Citas/{primera.IdCita}", Cuerpo(primera, "09:00:00")));
        await AssertProblema(await Client.PutAsJsonAsync($"/api/Citas/{segunda.IdCita}", Cuerpo(segunda, "09:00:00")), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Una_cita_con_consulta_no_puede_moverse_al_futuro()
    {
        var cita = await CrearCita();
        await CrearConsulta(cita.IdCita);

        var respuesta = await Client.PutAsJsonAsync($"/api/Citas/{cita.IdCita}",
            new { idPaciente = cita.IdPaciente, idDoctor = cita.IdDoctor, fecha = FechaFutura(), hora = "09:15:00", motivo = "Movida" });

        await AssertProblema(respuesta, HttpStatusCode.Conflict, "consulta registrada");
    }

    [Fact]
    public async Task Borrar_la_elimina()
    {
        var cita = await CrearCita();

        await AssertEstado(HttpStatusCode.NoContent, await Client.DeleteAsync($"/api/Citas/{cita.IdCita}"));

        await AssertProblema(await Client.GetAsync($"/api/Citas/{cita.IdCita}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Borrar_con_consulta_devuelve_409()
    {
        var cita = await CrearCita();
        await CrearConsulta(cita.IdCita);

        await AssertProblema(await Client.DeleteAsync($"/api/Citas/{cita.IdCita}"), HttpStatusCode.Conflict, "Elimine primero la consulta");
    }
}

public class ConsultasTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public async Task Crear_devuelve_201_y_se_puede_leer()
    {
        var cita = await CrearCita();

        var creada = await CrearConsulta(cita.IdCita);

        var leida = await Leer<ConsultaJson>(await Client.GetAsync($"/api/Consultas/{creada.IdConsulta}"));
        Assert.Equal(cita.IdCita, leida.IdCita);
        Assert.Equal("Diagnóstico de prueba", leida.Diagnostico);
    }

    [Fact]
    public async Task Listar_incluye_la_creada()
    {
        var creada = await CrearConsulta();

        var lista = await Leer<List<ConsultaJson>>(await Client.GetAsync("/api/Consultas"));

        Assert.Contains(lista, c => c.IdConsulta == creada.IdConsulta);
    }

    [Fact]
    public async Task Editar_cambia_diagnostico_y_observaciones()
    {
        var consulta = await CrearConsulta();

        var respuesta = await Client.PutAsJsonAsync($"/api/Consultas/{consulta.IdConsulta}",
            new { idConsulta = consulta.IdConsulta, idCita = consulta.IdCita, diagnostico = "Editado", observaciones = "Observación editada" });

        await AssertEstado(HttpStatusCode.NoContent, respuesta);
        var leida = await Leer<ConsultaJson>(await Client.GetAsync($"/api/Consultas/{consulta.IdConsulta}"));
        Assert.Equal("Editado", leida.Diagnostico);
        Assert.Equal("Observación editada", leida.Observaciones);
    }

    [Fact]
    public async Task Editar_un_id_inexistente_devuelve_404()
    {
        var cita = await CrearCita();

        var respuesta = await Client.PutAsJsonAsync("/api/Consultas/99999999",
            new { idCita = cita.IdCita, diagnostico = "x", observaciones = "x" });

        await AssertProblema(respuesta, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Diagnostico_y_observaciones_vacios_devuelven_400()
    {
        var cita = await CrearCita();

        var respuesta = await Client.PostAsJsonAsync("/api/Consultas", new { idCita = cita.IdCita, diagnostico = " ", observaciones = "" });

        var problema = await AssertProblema(respuesta, HttpStatusCode.BadRequest, campo: "diagnostico");
        Assert.True(problema.Errors!.ContainsKey("observaciones"));
    }

    [Fact]
    public async Task Cita_inexistente_devuelve_400()
    {
        var respuesta = await Client.PostAsJsonAsync("/api/Consultas", new { idCita = 99999999, diagnostico = "x", observaciones = "x" });

        await AssertProblema(respuesta, HttpStatusCode.BadRequest, "cita indicada no existe", campo: "idCita");
    }

    [Fact]
    public async Task Segunda_consulta_para_la_misma_cita_devuelve_409()
    {
        var primera = await CrearConsulta();

        var respuesta = await Client.PostAsJsonAsync("/api/Consultas",
            new { idCita = primera.IdCita, diagnostico = "Duplicada", observaciones = "x" });

        await AssertProblema(respuesta, HttpStatusCode.Conflict, "ya tiene una consulta registrada");
    }

    [Fact]
    public async Task Consulta_de_una_cita_futura_devuelve_409()
    {
        var cita = await CrearCita(fecha: FechaFutura());

        var respuesta = await Client.PostAsJsonAsync("/api/Consultas",
            new { idCita = cita.IdCita, diagnostico = "Adelantada", observaciones = "x" });

        await AssertProblema(respuesta, HttpStatusCode.Conflict, "citas de hoy o anteriores");
    }

    [Fact]
    public async Task Borrar_la_elimina_y_libera_la_cita()
    {
        var consulta = await CrearConsulta();

        await AssertEstado(HttpStatusCode.NoContent, await Client.DeleteAsync($"/api/Consultas/{consulta.IdConsulta}"));

        await AssertProblema(await Client.GetAsync($"/api/Consultas/{consulta.IdConsulta}"), HttpStatusCode.NotFound);
        await CrearConsulta(consulta.IdCita);
    }
}

public class PaginacionTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public async Task Sin_parametros_devuelve_todo_y_no_envia_total()
    {
        await CrearEspecialidad();

        var respuesta = await Client.GetAsync("/api/Especialidades");

        await AssertEstado(HttpStatusCode.OK, respuesta);
        Assert.False(respuesta.Headers.Contains("X-Total-Count"));
    }

    [Fact]
    public async Task Con_tamano_devuelve_esa_pagina_y_el_total_en_la_cabecera()
    {
        var doctor = await CrearDoctor();
        var ids = new List<int>();
        foreach (var hora in new[] { "08:00:00", "09:00:00", "10:00:00", "11:00:00", "12:00:00" })
            ids.Add((await CrearCita(idDoctor: doctor.IdDoctor, fecha: "2023-06-01", hora: hora)).IdCita);

        var primera = await Client.GetAsync($"/api/Citas?idDoctor={doctor.IdDoctor}&tamano=2");
        var tercera = await Client.GetAsync($"/api/Citas?idDoctor={doctor.IdDoctor}&tamano=2&pagina=3");
        var fuera = await Client.GetAsync($"/api/Citas?idDoctor={doctor.IdDoctor}&tamano=2&pagina=9");

        Assert.Equal(ids[..2], (await Leer<List<CitaJson>>(primera)).Select(c => c.IdCita));
        Assert.Equal("5", primera.Headers.GetValues("X-Total-Count").Single());
        Assert.Equal(ids[4..], (await Leer<List<CitaJson>>(tercera)).Select(c => c.IdCita));
        Assert.Empty(await Leer<List<CitaJson>>(fuera));
    }

    [Theory]
    [InlineData("tamano=0")]
    [InlineData("tamano=201")]
    [InlineData("pagina=0")]
    [InlineData("pagina=2147483647&tamano=200")]
    [InlineData("buscar=%00")]
    [InlineData("tamano=muchos")]
    public async Task Parametros_fuera_de_rango_devuelven_400(string query)
    {
        await AssertProblema(await Client.GetAsync($"/api/Pacientes?{query}"), HttpStatusCode.BadRequest);
    }
}

public record PersonaJson(int Id, string Nombre, string Apellido);
public record CitaPanelJson(int IdCita, string Fecha, string Hora, string Motivo, bool Atendida, PersonaJson? Paciente, PersonaJson? Medico);
public record CargaJson(int IdEspecialidad, string Nombre, int Citas, int Medicos);
public record ConsultaRecienteJson(int IdConsulta, string Diagnostico, string Fecha, PersonaJson? Paciente);
public record PanelJson(
    string Hoy, string FinSemana, List<CitaPanelJson> CitasHoy, List<CitaPanelJson> Proximas,
    int CitasProximos7Dias, int TotalPacientes, int PacientesConCitaActiva, int TotalDoctores, int EspecialidadesEnUso,
    List<CargaJson> CargaPorEspecialidad, List<ConsultaRecienteJson> ConsultasRecientes);

public class PanelTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    // Fechas que ninguna otra prueba usa, para que las cuentas sean exactas.
    private const string Dia = "2020-02-03";

    [Fact]
    public async Task Resumen_del_dia_trae_agenda_totales_carga_y_consultas()
    {
        var especialidad = await CrearEspecialidad();
        var doctor = await CrearDoctor(especialidad.IdEspecialidad);
        var paciente = await CrearPaciente(apellido: "Panel");
        var tarde = await CrearCita(idDoctor: doctor.IdDoctor, fecha: Dia, hora: "15:00:00");
        var manana = await CrearCita(paciente.IdPaciente, doctor.IdDoctor, fecha: Dia, hora: "08:30:00");
        await CrearCita(idDoctor: doctor.IdDoctor, fecha: "2020-02-05");   // dentro de los 7 días siguientes
        await CrearCita(idDoctor: doctor.IdDoctor, fecha: "2020-02-11");   // fuera (día 8)
        var consulta = await CrearConsulta(manana.IdCita);

        var panel = await Leer<PanelJson>(await Client.GetAsync($"/api/Panel/resumen?hoy={Dia}"));

        Assert.Equal("2020-02-03T00:00:00", panel.Hoy);
        Assert.Equal("2020-02-10T00:00:00", panel.FinSemana);

        Assert.Equal([manana.IdCita, tarde.IdCita], panel.CitasHoy.Select(c => c.IdCita));
        Assert.True(panel.CitasHoy[0].Atendida);
        Assert.False(panel.CitasHoy[1].Atendida);
        Assert.Equal("08:30:00", panel.CitasHoy[0].Hora);
        Assert.Equal("Panel", panel.CitasHoy[0].Paciente?.Apellido);
        Assert.Equal(doctor.Apellido, panel.CitasHoy[0].Medico?.Apellido);
        Assert.Empty(panel.Proximas);

        Assert.Equal(1, panel.CitasProximos7Dias);
        Assert.True(panel.TotalPacientes >= 4);
        Assert.True(panel.PacientesConCitaActiva >= 3);
        Assert.True(panel.TotalDoctores >= 1);
        Assert.True(panel.EspecialidadesEnUso >= 1);

        var carga = Assert.Single(panel.CargaPorEspecialidad, e => e.IdEspecialidad == especialidad.IdEspecialidad);
        Assert.Equal(1, carga.Medicos);
        Assert.Equal(4, carga.Citas);
        Assert.Equal(panel.CargaPorEspecialidad.OrderByDescending(e => e.Citas).Select(e => e.Citas), panel.CargaPorEspecialidad.Select(e => e.Citas));

        Assert.InRange(panel.ConsultasRecientes.Count, 1, 4);
        Assert.Equal(panel.ConsultasRecientes.OrderByDescending(c => c.IdConsulta).Select(c => c.IdConsulta), panel.ConsultasRecientes.Select(c => c.IdConsulta));
        var reciente = panel.ConsultasRecientes.FirstOrDefault(c => c.IdConsulta == consulta.IdConsulta);
        if (reciente is not null)
        {
            Assert.Equal("2020-02-03T00:00:00", reciente.Fecha);
            Assert.Equal("Panel", reciente.Paciente?.Apellido);
        }
    }

    [Fact]
    public async Task Un_dia_sin_citas_trae_las_proximas_en_orden()
    {
        await CrearCita(fecha: "2019-06-02", hora: "10:00:00");
        await CrearCita(fecha: "2019-06-02", hora: "08:00:00");

        var panel = await Leer<PanelJson>(await Client.GetAsync("/api/Panel/resumen?hoy=2019-06-01"));

        Assert.Empty(panel.CitasHoy);
        Assert.InRange(panel.Proximas.Count, 2, 5);
        Assert.Equal(["08:00:00", "10:00:00"], panel.Proximas.Take(2).Select(c => c.Hora));
        Assert.All(panel.Proximas, c => Assert.True(string.CompareOrdinal(c.Fecha, "2019-06-01T00:00:00") > 0));
    }

    [Fact]
    public async Task Fecha_fuera_de_rango_devuelve_400()
    {
        await AssertProblema(await Client.GetAsync("/api/Panel/resumen?hoy=9999-12-31"), HttpStatusCode.BadRequest, campo: "hoy");
    }

    [Fact]
    public async Task Sin_fecha_usa_el_dia_de_la_clinica()
    {
        var panel = await Leer<PanelJson>(await Client.GetAsync("/api/Panel/resumen"));

        var hoy = DateTime.Parse(panel.Hoy);
        Assert.InRange((DateTime.UtcNow.Date - hoy).TotalDays, -1, 1);
    }
}
