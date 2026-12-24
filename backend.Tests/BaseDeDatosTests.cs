using System.Net;
using System.Net.Http.Json;
using HospitalAPI.Data;
using HospitalAPI.Mantenimiento;
using HospitalAPI.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace HospitalAPI.Tests;

public class BaseDeDatosTests(ApiFixture fixture) : ApiTestBase(fixture)
{
    private async Task<PostgresException> FallaComoApi(string sql)
    {
        using var scope = Fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql));
    }

    [Fact]
    public async Task La_API_trabaja_con_el_rol_restringido()
    {
        using var scope = Fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        Assert.Equal("hospital_api", (await db.Database.SqlQuery<string>($"select current_user::text as \"Value\"").ToListAsync()).Single());
    }

    [Theory]
    [InlineData("drop table test.paciente")]
    [InlineData("alter table test.paciente add column x int")]
    [InlineData("truncate test.cita cascade")]
    [InlineData("alter table test.paciente disable trigger auditar")]
    [InlineData("create table test.intrusa (x int)")]
    [InlineData("select 1 from test.auditoria")]
    [InlineData("delete from test.auditoria")]
    [InlineData("insert into test.auditoria (tabla, operacion, id_registro) values ('cita', 'DELETE', '1')")]
    [InlineData("delete from test.usuario")]
    [InlineData("select 1 from test.migracion")]
    public async Task El_rol_del_API_no_puede(string sql) =>
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await FallaComoApi(sql)).SqlState);

    [Fact]
    public async Task Dos_reservas_simultaneas_del_mismo_horario_dejan_una_sola_cita()
    {
        var doctor = await CrearDoctor();
        var pacientes = new List<PacienteJson>();
        for (var i = 0; i < 6; i++) pacientes.Add(await CrearPaciente());

        var respuestas = await Task.WhenAll(pacientes.Select(p => Client.PostAsJsonAsync("/api/Citas",
            new { idPaciente = p.IdPaciente, idDoctor = doctor.IdDoctor, fecha = "2025-05-05", hora = "09:00:00", motivo = "Carrera" })));

        Assert.Single(respuestas, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var r in respuestas.Where(r => r.StatusCode != HttpStatusCode.Created))
            await AssertProblema(r, HttpStatusCode.Conflict, "El médico ya tiene una cita");
    }

    [Fact]
    public async Task La_base_rechaza_la_doble_reserva_aunque_no_pase_por_el_API()
    {
        var cita = await CrearCita(fecha: "2025-05-06");
        using var scope = Fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Citas.Add(new Cita
        {
            IdDoctor = cita.IdDoctor,
            IdPaciente = (await CrearPaciente()).IdPaciente,
            Fecha = new DateTime(2025, 5, 6),
            Hora = new TimeSpan(9, 15, 0),
            Motivo = "Directa",
        });

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal("cita_doctor_horario_key", ((PostgresException)error.InnerException!).ConstraintName);
    }

    [Theory]
    [InlineData("05:45:00")]
    [InlineData("22:00:00")]
    public async Task Cita_fuera_del_horario_de_la_clinica_devuelve_400(string hora)
    {
        var respuesta = await Client.PostAsJsonAsync("/api/Citas", new
        {
            idPaciente = (await CrearPaciente()).IdPaciente,
            idDoctor = (await CrearDoctor()).IdDoctor,
            fecha = FechaPasada,
            hora,
            motivo = "Fuera de horario",
        });

        await AssertProblema(respuesta, HttpStatusCode.BadRequest, "6:00", campo: "hora");
    }

    [Fact]
    public async Task Cada_cambio_queda_en_la_auditoria()
    {
        var paciente = await CrearPaciente("Original");
        await AssertEstado(HttpStatusCode.NoContent, await Client.PutAsJsonAsync($"/api/Pacientes/{paciente.IdPaciente}",
            new { nombre = "Paciente", apellido = "Corregido", telefono = "7875550000", email = "" }));
        await AssertEstado(HttpStatusCode.NoContent, await Client.DeleteAsync($"/api/Pacientes/{paciente.IdPaciente}"));

        await using var conexion = await Fixture.AbrirComoDueno();
        await using var comando = new NpgsqlCommand("""
            select operacion || ':' || coalesce(antes ->> 'apellido', '-') || '>' || coalesce(despues ->> 'apellido', '-')
            from auditoria where tabla = 'paciente' and id_registro = $1 order by id_auditoria
            """, conexion);
        comando.Parameters.AddWithValue(paciente.IdPaciente.ToString());
        var cambios = new List<string>();
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync()) cambios.Add(lector.GetString(0));

        Assert.Equal(["INSERT:->Original", "UPDATE:Original>Corregido", "DELETE:Corregido>-"], cambios);
    }

    [Fact]
    public async Task Volver_a_migrar_no_hace_nada()
    {
        await using var conexion = await Fixture.AbrirComoDueno();

        Assert.Empty(await Migrador.Aplicar(conexion, ApiFixture.TestSchema));
    }

    [Fact]
    public async Task Un_respaldo_se_puede_restaurar_completo()
    {
        await CrearConsulta();
        await CrearPaciente("Coma, \"comillas\"\ny ñ");
        var archivo = Path.Combine(Path.GetTempPath(), $"novamed-prueba-{Guid.NewGuid():N}.zip");
        try
        {
            await using var conexion = await Fixture.AbrirComoDueno();
            var creado = await Respaldo.Crear(conexion, ApiFixture.TestSchema, archivo);
            var restaurado = await Respaldo.Verificar(conexion, archivo);

            Assert.Equal(creado.Filas, restaurado.Filas);
            Assert.True(restaurado.Filas["consulta"] > 0 && restaurado.Filas["auditoria"] > 0);
            Assert.Equal(0, await conexion.Valor<long>("select count(*) from pg_namespace where nspname like 'verificacion_%'"));
        }
        finally
        {
            File.Delete(archivo);
        }
    }
}

public class ConexionTests
{
    private static IConfiguration Config(params (string, string?)[] valores) =>
        new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
            .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Item1, v.Item2)))
            .Build();

    [Fact]
    public void La_API_entra_con_su_propio_rol_y_verifica_el_servidor()
    {
        var csb = new NpgsqlConnectionStringBuilder(Conexion.Api(Config(("Supabase:DbPassword", "x"))));

        Assert.StartsWith("hospital_api.", csb.Username);
        Assert.Equal(SslMode.VerifyFull, csb.SslMode);
        Assert.True(File.Exists(csb.RootCertificate));
    }

    [Fact]
    public void Las_migraciones_no_aceptan_la_clave_del_API() =>
        Assert.Throws<InvalidOperationException>(() => Conexion.Administrador(Config(("Supabase:DbPassword", "x"))));
}
