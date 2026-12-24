using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace HospitalAPI.Mantenimiento;

/// <summary>
/// Aplica en orden los archivos de database/migrations que falten, cada uno en
/// su propia transacción, y los anota en la tabla "migracion".
/// </summary>
public static class Migrador
{
    public static string Carpeta => Path.Combine(AppContext.BaseDirectory, "migrations");

    public static async Task<IReadOnlyList<string>> Aplicar(NpgsqlConnection conexion, string esquema)
    {
        await conexion.Ejecutar($"set search_path to {Sql.Id(esquema)}");
        // Evita que dos personas migren a la vez.
        await conexion.Ejecutar("select pg_advisory_lock(hashtext('novamed.migracion'))");
        try
        {
            await conexion.Ejecutar("""
                create table if not exists migracion (
                    nombre      text primary key,
                    huella      text not null,
                    aplicada_en timestamptz not null default now()
                );
                alter table migracion enable row level security;
                """);

            var aplicadas = new Dictionary<string, string>();
            await using (var comando = new NpgsqlCommand("select nombre, huella from migracion", conexion))
            await using (var lector = await comando.ExecuteReaderAsync())
                while (await lector.ReadAsync()) aplicadas[lector.GetString(0)] = lector.GetString(1);

            var nuevas = new List<string>();
            foreach (var archivo in Directory.GetFiles(Carpeta, "*.sql").Order(StringComparer.Ordinal))
            {
                var nombre = Path.GetFileNameWithoutExtension(archivo);
                var script = (await File.ReadAllTextAsync(archivo)).ReplaceLineEndings("\n");
                var huella = Huella(script);

                if (aplicadas.TryGetValue(nombre, out var anterior))
                {
                    if (anterior != huella)
                        throw new InvalidOperationException(
                            $"La migración {nombre} cambió después de aplicarse. Deshaga el cambio y cree una migración nueva.");
                    continue;
                }

                await using var tx = await conexion.BeginTransactionAsync();
                await conexion.Ejecutar(script);
                await using var anotar = new NpgsqlCommand("insert into migracion (nombre, huella) values ($1, $2)", conexion);
                anotar.Parameters.AddWithValue(nombre);
                anotar.Parameters.AddWithValue(huella);
                await anotar.ExecuteNonQueryAsync();
                await tx.CommitAsync();
                nuevas.Add(nombre);
            }
            return nuevas;
        }
        finally
        {
            await conexion.Ejecutar("select pg_advisory_unlock(hashtext('novamed.migracion'))");
        }
    }

    public static string Huella(string script) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(script.TrimStart('\uFEFF')))).ToLowerInvariant();
}

public static class Sql
{
    /// <summary>Nombre de esquema o tabla, entre comillas.</summary>
    public static string Id(string nombre) => "\"" + nombre.Replace("\"", "\"\"") + "\"";

    public static async Task Ejecutar(this NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync();
    }

    public static async Task<T> Valor<T>(this NpgsqlConnection conexion, string sql, params object[] parametros)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        foreach (var p in parametros) comando.Parameters.AddWithValue(p);
        return (T)(await comando.ExecuteScalarAsync())!;
    }
}
