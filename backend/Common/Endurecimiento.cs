using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAPI.Common
{
    // ============================================
    // LÍMITE DE PETICIONES
    // ============================================
    // Por dirección IP, en ventanas de un minuto. Las escrituras cuentan
    // además contra un límite propio, más estricto. El contador vive en la
    // memoria de cada instancia: si la plataforma levanta varias, el tope
    // efectivo es por instancia.

    public class LimitesOptions
    {
        public const string Seccion = "Limites";

        public int PeticionesPorMinuto { get; set; } = 300;
        public int EscriturasPorMinuto { get; set; } = 60;
        public int CuerpoMaximoBytes { get; set; } = 64 * 1024;
    }

    public static class Endurecimiento
    {
        public static IServiceCollection AddLimites(this IServiceCollection services)
        {
            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                    PartitionedRateLimiter.Create<HttpContext, string>(http =>
                        Ventana($"total:{Cliente(http)}", Limites(http).PeticionesPorMinuto)),
                    PartitionedRateLimiter.Create<HttpContext, string>(http =>
                        EsEscritura(http.Request.Method)
                            ? Ventana($"escritura:{Cliente(http)}", Limites(http).EscriturasPorMinuto)
                            : RateLimitPartition.GetNoLimiter("lectura")));

                options.OnRejected = async (contexto, cancelacion) =>
                {
                    contexto.HttpContext.Response.Headers.RetryAfter = "60";
                    await RespuestasDeError.Escribir(contexto.HttpContext, StatusCodes.Status429TooManyRequests, cancelacion);
                };
            });
            return services;
        }

        private static LimitesOptions Limites(HttpContext http) =>
            http.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<LimitesOptions>>().Value;

        private static RateLimitPartition<string> Ventana(string clave, int permisos) =>
            RateLimitPartition.GetFixedWindowLimiter(clave, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permisos,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });

        private static bool EsEscritura(string metodo) =>
            !HttpMethods.IsGet(metodo) && !HttpMethods.IsHead(metodo) && !HttpMethods.IsOptions(metodo);

        private static string Cliente(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "desconocido";

        // ============================================
        // PROXY
        // ============================================
        // Detrás de Vercel la conexión llega por HTTP desde su proxy, que pone
        // la IP y el protocolo reales en X-Forwarded-*. Solo se confía en esas
        // cabeceras si Proxy:Confiar está activo (lo activa el Dockerfile): en
        // un servidor expuesto directamente, cualquiera podría falsificarlas.

        public static IServiceCollection AddProxyDeConfianza(this IServiceCollection services) =>
            services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();
            });

        // ============================================
        // CABECERAS DE SEGURIDAD
        // ============================================
        // Las del frontend están en vercel.json. Estas cubren el API: solo
        // devuelve JSON, así que su CSP lo prohíbe todo, y ninguna respuesta
        // se guarda en caché porque puede llevar datos de pacientes.

        public static IApplicationBuilder UseCabecerasDeSeguridad(this IApplicationBuilder app) =>
            app.Use((http, siguiente) =>
            {
                http.Response.OnStarting(() =>
                {
                    var cabeceras = http.Response.Headers;
                    cabeceras.XContentTypeOptions = "nosniff";
                    cabeceras.XFrameOptions = "DENY";
                    cabeceras["Referrer-Policy"] = "no-referrer";
                    cabeceras.CacheControl = "no-store";
                    if (!http.Request.Path.StartsWithSegments("/swagger"))
                        cabeceras.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
                    return Task.CompletedTask;
                });
                return siguiente(http);
            });
    }
}
