using System.Data;
using System.IO.Compression;
using System.Text.Json;
using Npgsql;

namespace HospitalAPI.Mantenimiento;

/// <summary>
/// Copia todas las tablas a un .zip (un CSV por tabla más un manifiesto) y la
/// restaura. No incluye las contraseñas: esas viven en Supabase Auth.
/// </summary>
public static class Respaldo
{
    // Orden de carga: cada tabla después de las que referencia.
    public static readonly string[] Tablas =
        ["especialidad", "doctor", "paciente", "cita", "consulta", "usuario", "auditoria"];

    public record Manifiesto(DateTime CreadoEn, Dictionary<string, long> Filas);

    public static async Task<Manifiesto> Crear(NpgsqlConnection conexion, string esquema, string archivo)
    {
        // Una sola foto de la base, aunque alguien escriba mientras tanto.
        await using var tx = await conexion.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        await conexion.Ejecutar($"set local search_path to {Sql.Id(esquema)}");

        var filas = new Dictionary<string, long>();
        var temporal = archivo + ".parcial";
        await using (var destino = File.Create(temporal))
        using (var zip = new ZipArchive(destino, ZipArchiveMode.Create))
        {
            foreach (var tabla in Tablas)
            {
                filas[tabla] = await conexion.Valor<long>($"select count(*) from {tabla}");
                await using var salida = new StreamWriter(zip.CreateEntry($"{tabla}.csv").Open());
                using var origen = await conexion.BeginTextExportAsync($"copy {tabla} to stdout (format csv, header)");
                await Copiar(origen, salida);
            }

            var manifiesto = new Manifiesto(DateTime.UtcNow, filas);
            await using var hoja = zip.CreateEntry("manifiesto.json").Open();
            await JsonSerializer.SerializeAsync(hoja, manifiesto);
        }
        // El nombre definitivo solo aparece si la copia terminó.
        File.Move(temporal, archivo, overwrite: true);
        return new Manifiesto(DateTime.UtcNow, filas);
    }

    /// <summary>Carga el respaldo en un esquema ya migrado y vacío. Todo o nada.</summary>
    public static async Task<Manifiesto> Restaurar(NpgsqlConnection conexion, string esquema, string archivo)
    {
        using var zip = ZipFile.OpenRead(archivo);
        await using var hoja = Entrada(zip, "manifiesto.json").Open();
        var manifiesto = await JsonSerializer.DeserializeAsync<Manifiesto>(hoja)
            ?? throw new InvalidDataException("El manifiesto del respaldo está vacío.");

        await using var tx = await conexion.BeginTransactionAsync();
        await conexion.Ejecutar($"set local search_path to {Sql.Id(esquema)}");

        foreach (var tabla in Tablas)
            if (await conexion.Valor<long>($"select count(*) from {tabla}") > 0)
                throw new InvalidOperationException($"La tabla {tabla} ya tiene datos. Solo se restaura sobre tablas vacías.");

        foreach (var tabla in Tablas)
        {
            // Sin triggers: se conservan las fechas y la auditoría originales.
            await conexion.Ejecutar($"alter table {tabla} disable trigger user");

            using var entrada = new StreamReader(Entrada(zip, $"{tabla}.csv").Open());
            var columnas = await entrada.ReadLineAsync() ?? throw new InvalidDataException($"{tabla}.csv está vacío.");
            var lista = string.Join(", ", columnas.Split(',').Select(c => Sql.Id(c.Trim('"'))));
            await using (var destino = await conexion.BeginTextImportAsync($"copy {tabla} ({lista}) from stdin (format csv)"))
                await Copiar(entrada, destino);

            await conexion.Ejecutar($"alter table {tabla} enable trigger user");

            var filas = await conexion.Valor<long>($"select count(*) from {tabla}");
            if (filas != manifiesto.Filas[tabla])
                throw new InvalidDataException($"{tabla}: se esperaban {manifiesto.Filas[tabla]} filas y se cargaron {filas}.");

            if (tabla != "usuario") // su llave es un uuid, sin secuencia
                await conexion.Ejecutar(
                    $"select setval(pg_get_serial_sequence('{tabla}', 'id_{tabla}'), greatest((select max(id_{tabla}) from {tabla}), 1), exists (select from {tabla}))");
        }

        await tx.CommitAsync();
        return manifiesto;
    }

    /// <summary>Prueba que el respaldo sirve: lo restaura en un esquema temporal y lo borra al terminar.</summary>
    public static async Task<Manifiesto> Verificar(NpgsqlConnection conexion, string archivo)
    {
        var esquema = $"verificacion_{Guid.NewGuid():N}";
        await conexion.Ejecutar($"create schema {esquema}");
        try
        {
            await Migrador.Aplicar(conexion, esquema);
            return await Restaurar(conexion, esquema, archivo);
        }
        finally
        {
            await conexion.Ejecutar($"drop schema {esquema} cascade");
        }
    }

    private static ZipArchiveEntry Entrada(ZipArchive zip, string nombre) =>
        zip.GetEntry(nombre) ?? throw new InvalidDataException($"El respaldo no contiene {nombre}.");

    private static async Task Copiar(TextReader origen, TextWriter destino)
    {
        var bloque = new char[16 * 1024];
        int leidos;
        while ((leidos = await origen.ReadAsync(bloque)) > 0)
            await destino.WriteAsync(bloque.AsMemory(0, leidos));
    }
}
