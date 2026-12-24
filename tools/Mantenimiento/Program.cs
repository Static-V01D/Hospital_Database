// Tareas del dueño del proyecto sobre la base de datos. Ver docs/OPERACION.md.
//   dotnet run --project tools/Mantenimiento -- <tarea>

using System.Diagnostics;
using System.Security.Cryptography;
using HospitalAPI.Data;
using HospitalAPI.Mantenimiento;
using Microsoft.Extensions.Configuration;
using Npgsql;

const string AlmacenDeSecretos = "dceeb7ed-cccc-4c4d-921f-e309f0eab81b"; // el mismo que el backend
const string Esquema = "public";
const string Ayuda = """
    Uso: dotnet run --project tools/Mantenimiento -- <tarea>

      migrar                         Aplica las migraciones pendientes
      respaldo [carpeta]             Guarda una copia de los datos y comprueba que se puede restaurar
      verificar-respaldo <archivo>   Restaura una copia en un esquema temporal y lo borra
      restaurar <archivo>            Carga una copia (solo sobre tablas vacías)
      clave-api                      Genera la contraseña del rol hospital_api
      crear-admin <correo> <nombre>  Da acceso de administrador a una cuenta de Supabase Auth
    """;

var config = new ConfigurationBuilder()
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
    .AddUserSecrets(AlmacenDeSecretos)
    .AddEnvironmentVariables()
    .Build();

try
{
    if (args.Length == 0) { Console.WriteLine(Ayuda); return 1; }

    await using var conexion = new NpgsqlConnection(Conexion.Administrador(config));
    await conexion.OpenAsync();

    switch (args)
    {
        case ["migrar"]:
            var nuevas = await Migrador.Aplicar(conexion, Esquema);
            Console.WriteLine(nuevas.Count == 0 ? "La base ya está al día." : $"Aplicadas: {string.Join(", ", nuevas)}");
            break;

        case ["respaldo", .. var resto]:
            // Fuera del repositorio, que es público.
            var carpeta = resto.FirstOrDefault()
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NOVAMED-respaldos");
            Directory.CreateDirectory(carpeta);
            var archivo = Path.Combine(carpeta, $"novamed-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
            await Respaldo.Crear(conexion, Esquema, archivo);
            Mostrar(await Respaldo.Verificar(conexion, archivo));
            Console.WriteLine($"Respaldo verificado: {archivo}");
            break;

        case ["verificar-respaldo", var ruta]:
            Mostrar(await Respaldo.Verificar(conexion, ruta));
            Console.WriteLine("El respaldo se puede restaurar.");
            break;

        case ["restaurar", var ruta]:
            Mostrar(await Respaldo.Restaurar(conexion, Esquema, ruta));
            Console.WriteLine("Datos restaurados.");
            break;

        case ["clave-api"]:
            await CambiarClaveApi(conexion);
            break;

        case ["crear-admin", var correo, var nombre]:
            await CrearAdmin(conexion, correo, nombre);
            break;

        default:
            Console.WriteLine(Ayuda);
            return 1;
    }
    return 0;
}
catch (Exception e) when (e is PostgresException or NpgsqlException or InvalidOperationException or IOException or InvalidDataException)
{
    Console.Error.WriteLine($"Error: {e.Message}");
    return 1;
}

static void Mostrar(Respaldo.Manifiesto manifiesto)
{
    foreach (var (tabla, filas) in manifiesto.Filas) Console.WriteLine($"  {tabla,-14}{filas,8}");
}

// La contraseña no se muestra: queda en user-secrets y en el portapapeles.
static async Task CambiarClaveApi(NpgsqlConnection conexion)
{
    var clave = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
    await conexion.Ejecutar($"alter role hospital_api login password '{clave}'");

    // Por la entrada estándar, para que no aparezca en la lista de procesos.
    Entregar("dotnet", ["user-secrets", "set", "--id", AlmacenDeSecretos],
        $$"""{ "Supabase:DbPassword": "{{clave}}" }""");
    if (OperatingSystem.IsWindows()) Entregar("clip", [], clave);

    Console.WriteLine("""
        Contraseña nueva de hospital_api guardada en este equipo y copiada al portapapeles.
        Péguela en Vercel, en la variable Supabase__DbPassword, y vuelva a desplegar.
        """);
}

static void Entregar(string programa, string[] argumentos, string entrada)
{
    var inicio = new ProcessStartInfo(programa, argumentos) { RedirectStandardInput = true, RedirectStandardOutput = true };
    using var proceso = Process.Start(inicio)!;
    proceso.StandardInput.Write(entrada);
    proceso.StandardInput.Close();
    proceso.WaitForExit();
    if (proceso.ExitCode != 0) throw new InvalidOperationException($"No se pudo guardar la contraseña ({programa}).");
}

static async Task CrearAdmin(NpgsqlConnection conexion, string correo, string nombre)
{
    await using var comando = new NpgsqlCommand($"""
        insert into {Esquema}.usuario (id_usuario, correo, nombre, rol)
        select id, email, $2, 'admin' from auth.users where lower(email) = lower($1)
        on conflict (id_usuario) do update set rol = 'admin', activo = true, id_doctor = null
        """, conexion);
    comando.Parameters.AddWithValue(correo);
    comando.Parameters.AddWithValue(nombre);
    if (await comando.ExecuteNonQueryAsync() == 0)
        throw new InvalidOperationException("No hay ninguna cuenta con ese correo en Supabase Auth. Créela primero en el panel.");
    Console.WriteLine("Listo: la cuenta es administradora. Al entrar se le pedirá configurar el segundo factor.");
}

// .NET 10 la haría pública y chocaría con la del API en las pruebas.
internal partial class Program;
