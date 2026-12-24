using System.Net;
using System.Text.Json;
using HospitalAPI.Common;

namespace HospitalAPI.Services
{
    /// <summary>
    /// Crea cuentas y enlaces de acceso en Supabase Auth con la llave secreta
    /// (Supabase__SecretKey), que solo existe en el servidor.
    /// </summary>
    public interface ICuentasSupabase
    {
        Task<EnlaceSupabase> Invitar(string correo);
        Task<EnlaceSupabase> Recuperar(string correo);
        Task Borrar(Guid id);
    }

    /// <param name="Codigo">Código de un solo uso; quien lo tenga puede poner la contraseña de la cuenta.</param>
    public record EnlaceSupabase(Guid IdUsuario, string Codigo);

    public class CuentasSupabase(HttpClient http, IConfiguration config, ILogger<CuentasSupabase> logger) : ICuentasSupabase
    {
        public Task<EnlaceSupabase> Invitar(string correo) => GenerarEnlace("invite", correo);

        public Task<EnlaceSupabase> Recuperar(string correo) => GenerarEnlace("recovery", correo);

        public async Task Borrar(Guid id)
        {
            using var respuesta = await Enviar(HttpMethod.Delete, $"admin/users/{id}", null);
            if (!respuesta.IsSuccessStatusCode)
                logger.LogError("Supabase Auth respondió {Estado} al borrar la cuenta {Id}", (int)respuesta.StatusCode, id);
        }

        private async Task<EnlaceSupabase> GenerarEnlace(string tipo, string correo)
        {
            using var respuesta = await Enviar(HttpMethod.Post, "admin/generate_link", new { type = tipo, email = correo });
            var cuerpo = await respuesta.Content.ReadAsStringAsync();

            if (respuesta.StatusCode == HttpStatusCode.UnprocessableEntity && cuerpo.Contains("email_exists"))
                throw new ConflictoException("Ya existe una cuenta con ese correo en Supabase Auth. Bórrela allí o use otro correo.");
            if (!respuesta.IsSuccessStatusCode)
            {
                logger.LogError("Supabase Auth respondió {Estado} al generar un enlace {Tipo}", (int)respuesta.StatusCode, tipo);
                throw new ServicioNoDisponibleException("No se pudo generar el enlace de acceso. Inténtelo de nuevo.");
            }

            using var json = JsonDocument.Parse(cuerpo);
            return new EnlaceSupabase(
                json.RootElement.GetProperty("id").GetGuid(),
                json.RootElement.GetProperty("hashed_token").GetString()!);
        }

        private async Task<HttpResponseMessage> Enviar(HttpMethod metodo, string ruta, object? cuerpo)
        {
            var llave = config["Supabase:SecretKey"];
            if (string.IsNullOrWhiteSpace(llave))
                throw new ServicioNoDisponibleException("La gestión de cuentas no está configurada: falta la llave secreta de Supabase en el servidor.");

            using var peticion = new HttpRequestMessage(metodo, $"https://{config["Supabase:Proyecto"]}.supabase.co/auth/v1/{ruta}");
            peticion.Headers.Add("apikey", llave);
            peticion.Headers.Authorization = new("Bearer", llave);
            if (cuerpo is not null) peticion.Content = JsonContent.Create(cuerpo);
            try
            {
                return await http.SendAsync(peticion);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                logger.LogError(e, "No se pudo contactar con Supabase Auth");
                throw new ServicioNoDisponibleException("No se pudo contactar con el servicio de cuentas. Inténtelo de nuevo.");
            }
        }
    }
}
