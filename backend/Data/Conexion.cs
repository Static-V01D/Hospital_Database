using Npgsql;

namespace HospitalAPI.Data
{
    // ============================================
    // CADENA DE CONEXIÓN
    // ============================================
    // appsettings.json contiene solo datos NO secretos. Las contraseñas se leen
    // de user-secrets (desarrollo) o de variables de entorno (producción):
    //
    //   Supabase:DbPassword     la del rol del API (Supabase__DbPassword)
    //   Supabase:AdminPassword  la de "postgres"; solo para migraciones y
    //                           respaldos en el equipo del dueño, nunca en el servidor
    //
    // ConnectionStrings:DefaultConnection se puede sobrescribir entera, por
    // ejemplo para usar un Postgres local; ahí el usuario se toma tal cual.

    public static class Conexion
    {
        public static string Api(IConfiguration config)
        {
            var csb = Base(config);
            if (EsSupabase(csb))
                csb.Username = Cuenta(config, config["Supabase:DbUser"] ?? "hospital_api");
            if (config["Supabase:DbPassword"] is { Length: > 0 } clave)
                csb.Password = clave;

            return Completa(csb, "Supabase:DbPassword", "Supabase__DbPassword");
        }

        public static string Administrador(IConfiguration config)
        {
            var csb = Base(config);
            if (EsSupabase(csb))
                csb.Username = Cuenta(config, "postgres");
            if (config["Supabase:AdminPassword"] is { Length: > 0 } clave)
                csb.Password = clave;

            return Completa(csb, "Supabase:AdminPassword", "Supabase__AdminPassword");
        }

        private static NpgsqlConnectionStringBuilder Base(IConfiguration config)
        {
            var texto = config.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(texto))
                throw new InvalidOperationException("Falta ConnectionStrings:DefaultConnection en la configuración.");

            var csb = new NpgsqlConnectionStringBuilder(texto);
            // El certificado raíz viaja junto al ejecutable.
            if (!string.IsNullOrEmpty(csb.RootCertificate) && !Path.IsPathRooted(csb.RootCertificate))
                csb.RootCertificate = Path.Combine(AppContext.BaseDirectory, csb.RootCertificate);
            return csb;
        }

        private static bool EsSupabase(NpgsqlConnectionStringBuilder csb) =>
            csb.Host?.EndsWith(".pooler.supabase.com", StringComparison.OrdinalIgnoreCase) == true;

        // El pooler distingue el proyecto por el sufijo del usuario.
        private static string Cuenta(IConfiguration config, string rol) => $"{rol}.{config["Supabase:Proyecto"]}";

        private static string Completa(NpgsqlConnectionStringBuilder csb, string clave, string variable)
        {
            if (string.IsNullOrEmpty(csb.Password))
                throw new InvalidOperationException(
                    $"Falta la contraseña de la base de datos ({csb.Username}). Configúrela con:\n" +
                    $"  dotnet user-secrets set \"{clave}\" \"<contraseña>\" --project backend\n" +
                    $"o con la variable de entorno {variable}.");
            return csb.ConnectionString;
        }
    }
}
