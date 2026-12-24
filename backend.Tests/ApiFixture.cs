using System.Data.Common;
using HospitalAPI.Data;
using HospitalAPI.Mantenimiento;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace HospitalAPI.Tests;

/// <summary>
/// Arranca la API en memoria apuntando al esquema "test" de la base de datos y
/// lo recrea desde database/schema/init.sql antes de correr las pruebas.
/// Los datos reales (esquema "public") nunca se tocan.
///
/// Conexión: la misma configuración que la app (user-secrets en local, o la
/// variable ConnectionStrings__DefaultConnection en CI).
/// </summary>
public class ApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    // Fijo a propósito: este nombre se usa en un DROP SCHEMA y no debe poder
    // venir de configuración.
    public const string TestSchema = "test";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Database:Schema", TestSchema);
        // Las pruebas hacen cientos de peticiones seguidas desde la misma "IP".
        builder.UseSetting("Limites:PeticionesPorMinuto", "100000");
        builder.UseSetting("Limites:EscriturasPorMinuto", "100000");

        // La API de las pruebas trabaja con los permisos de hospital_api, los
        // mismos que tendrá en producción.
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.AddDbContext<ApplicationDbContext>((sp, options) => options
                .UseNpgsql(Conexion.Administrador(sp.GetRequiredService<IConfiguration>()))
                .AddInterceptors(new ComoRolDelApi()));
            Sesiones.Configurar(services);
        });

        // Varias pruebas provocan errores a propósito; sin esto la salida se
        // llena de trazas esperadas. Cada fallo de prueba ya muestra el cuerpo
        // de la respuesta.
        builder.ConfigureLogging(logging => logging.ClearProviders());
    }

    /// <summary>Conexión del dueño de la base, para preparar el esquema y mirar lo que el API no puede ver.</summary>
    public async Task<NpgsqlConnection> AbrirComoDueno()
    {
        var conexion = new NpgsqlConnection(Conexion.Administrador(Services.GetRequiredService<IConfiguration>()));
        await conexion.OpenAsync();
        await conexion.Ejecutar($"set search_path to {TestSchema}");
        return conexion;
    }

    public async Task InitializeAsync()
    {
        // Seguro: si la API no quedó apuntando al esquema de pruebas, no se ejecuta nada.
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            if (db.Model.GetDefaultSchema() != TestSchema)
                throw new InvalidOperationException(
                    $"La API no está usando el esquema '{TestSchema}'. Se cancelan las pruebas para no tocar datos reales.");
        }

        await using var conexion = await AbrirComoDueno();
        await conexion.Ejecutar($"drop schema if exists {TestSchema} cascade; create schema {TestSchema};");
        await Migrador.Aplicar(conexion, TestSchema);
        await conexion.Ejecutar($"""
            insert into usuario (id_usuario, correo, nombre, rol) values
                ('{Sesiones.AdminId}', 'admin@example.com', 'Admin de Prueba', 'admin'),
                ('{Sesiones.RecepcionId}', 'recepcion@example.com', 'Recepción de Prueba', 'recepcion')
            """);
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;
}

/// <summary>Cambia al rol hospital_api en cada conexión (Npgsql lo restablece al devolverla al pool).</summary>
public class ComoRolDelApi : DbConnectionInterceptor
{
    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default) =>
        await ((NpgsqlConnection)connection).Ejecutar("set role hospital_api");

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) =>
        ((NpgsqlConnection)connection).Ejecutar("set role hospital_api").GetAwaiter().GetResult();
}

// Todas las clases de prueba comparten una sola API y un solo esquema, y
// corren una tras otra.
[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}
