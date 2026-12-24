using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HospitalAPI.Common
{
    // ============================================
    // EXCEPCIONES DE NEGOCIO
    // ============================================
    // Los servicios las lanzan; el manejador global las convierte en una
    // respuesta ProblemDetails con el código HTTP correspondiente.
    //   400 → la petición en sí es inválida (formato, faltantes, referencias inexistentes)
    //   404 → el recurso de la ruta no existe
    //   409 → la petición es válida pero choca con los datos actuales

    public abstract class ApiException : Exception
    {
        protected ApiException(int status, string title, string detail) : base(detail)
        {
            Status = status;
            Title = title;
        }

        public int Status { get; }
        public string Title { get; }
    }

    public class NoEncontradoException(string detail)
        : ApiException(StatusCodes.Status404NotFound, "No encontrado", detail);

    public class ConflictoException(string detail)
        : ApiException(StatusCodes.Status409Conflict, "Conflicto", detail);

    public class ServicioNoDisponibleException(string detail)
        : ApiException(StatusCodes.Status503ServiceUnavailable, "Servicio no disponible", detail);

    public class DatosInvalidosException : ApiException
    {
        public DatosInvalidosException(string campo, string mensaje)
            : base(StatusCodes.Status400BadRequest, RespuestasDeError.TituloDatosInvalidos, mensaje)
        {
            Errores = new Dictionary<string, string[]> { [campo] = [mensaje] };
        }

        public IDictionary<string, string[]> Errores { get; }
    }

    // ============================================
    // MANEJADOR GLOBAL
    // ============================================
    // Ninguna excepción llega al cliente como traza: todo sale como
    // ProblemDetails. Los errores inesperados se registran en el log y el
    // cliente solo recibe un mensaje genérico.

    public class ManejadorGlobalDeErrores(ILogger<ManejadorGlobalDeErrores> logger) : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
        {
            var problema = Traducir(exception);

            if (problema.Status >= 500)
                logger.LogError(exception, "Error no controlado en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            else
                logger.LogInformation("Petición rechazada ({Estado}) en {Metodo} {Ruta}: {Detalle}",
                    problema.Status, context.Request.Method, context.Request.Path, problema.Detail);

            context.Response.StatusCode = problema.Status!.Value;
            await context.Response.WriteAsJsonAsync(problema, problema.GetType(), options: null,
                contentType: "application/problem+json", cancellationToken);
            return true;
        }

        private static ProblemDetails Traducir(Exception exception) => exception switch
        {
            DatosInvalidosException e => new ValidationProblemDetails(e.Errores)
            {
                Status = e.Status,
                Title = e.Title,
                Detail = e.Message,
            },
            ApiException e => Problema(e.Status, e.Title, e.Message),

            // Respaldo por si dos peticiones simultáneas pasan las comprobaciones
            // del servicio: la base de datos tiene la última palabra.
            DbUpdateConcurrencyException => Problema(404, "No encontrado", "El registro ya no existe."),
            PostgresException { SqlState: PostgresErrorCodes.CharacterNotInRepertoire } =>
                Problema(400, RespuestasDeError.TituloDatosInvalidos, "El texto contiene caracteres no permitidos."),
            DbUpdateException { InnerException: PostgresException pg } => pg.SqlState switch
            {
                PostgresErrorCodes.ForeignKeyViolation =>
                    Problema(409, "Conflicto", "La operación choca con registros relacionados."),
                PostgresErrorCodes.UniqueViolation =>
                    Problema(409, "Conflicto", pg.ConstraintName switch
                    {
                        "cita_doctor_horario_key" => "El médico ya tiene una cita en esa fecha y hora.",
                        "cita_paciente_horario_key" => "El paciente ya tiene otra cita en esa fecha y hora.",
                        "consulta_id_cita_key" => "Esta cita ya tiene una consulta registrada.",
                        "especialidad_nombre_key" => "Ya existe una especialidad con ese nombre.",
                        "usuario_correo_key" => "Ya existe una cuenta con ese correo.",
                        "usuario_id_doctor_key" => "Ese médico ya está enlazado a otra cuenta.",
                        _ => "Ya existe un registro con esos datos.",
                    }),
                PostgresErrorCodes.NotNullViolation or PostgresErrorCodes.CheckViolation or PostgresErrorCodes.StringDataRightTruncation =>
                    Problema(400, RespuestasDeError.TituloDatosInvalidos, "Algún dato falta o no tiene un valor permitido."),
                PostgresErrorCodes.CharacterNotInRepertoire =>
                    Problema(400, RespuestasDeError.TituloDatosInvalidos, "El texto contiene caracteres no permitidos."),
                _ => ErrorInterno(),
            },

            BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } =>
                RespuestasDeError.ParaEstado(StatusCodes.Status413PayloadTooLarge),
            BadHttpRequestException => Problema(400, RespuestasDeError.TituloDatosInvalidos, "La petición no se pudo leer."),
            _ => ErrorInterno(),
        };

        private static ProblemDetails ErrorInterno() =>
            Problema(500, "Error interno del servidor", "Ocurrió un error inesperado. Inténtelo de nuevo.");

        private static ProblemDetails Problema(int status, string title, string detail) =>
            new() { Status = status, Title = title, Detail = detail };
    }

    // ============================================
    // ERRORES DE VALIDACIÓN AUTOMÁTICA
    // ============================================
    // Respuesta cuando el cuerpo o la query no pasan la validación de los
    // DTOs. Mismo formato que el resto: "detail" trae el primer mensaje y
    // "errors" el detalle por campo.

    public static class RespuestasDeError
    {
        public const string TituloDatosInvalidos = "Datos no válidos";
        private const string MensajeGenerico = "Valor no válido o con formato incorrecto.";

        /// <summary>Error sin cuerpo propio (sesión, permisos, ruta, límites) en el formato común.</summary>
        public static ProblemDetails ParaEstado(int estado)
        {
            var (titulo, detalle) = estado switch
            {
                401 => ("Sesión requerida", "Inicie sesión para continuar."),
                403 => ("Sin permiso", "Su cuenta no tiene permiso para esta acción."),
                404 => ("No encontrado", "La dirección solicitada no existe."),
                405 => ("Método no permitido", "Esta dirección no admite la operación solicitada."),
                413 => ("Petición demasiado grande", "Los datos enviados superan el tamaño permitido."),
                415 => ("Formato no admitido", "Los datos deben enviarse como JSON."),
                429 => ("Demasiadas peticiones", "Ha hecho demasiadas peticiones. Espere un minuto e inténtelo de nuevo."),
                _ => ("Petición rechazada", "No se pudo procesar la petición."),
            };
            return new() { Status = estado, Title = titulo, Detail = detalle };
        }

        public static Task Escribir(HttpContext http, int estado, CancellationToken cancelacion = default)
        {
            http.Response.StatusCode = estado;
            return http.Response.WriteAsJsonAsync(ParaEstado(estado), options: null, contentType: "application/problem+json", cancelacion);
        }

        public static IActionResult ModeloInvalido(ActionContext context)
        {
            var errores = context.ModelState
                .Where(e => e.Value is { Errors.Count: > 0 })
                .GroupBy(e => Campo(e.Key))
                .ToDictionary(
                    g => g.Key,
                    g => g.SelectMany(e => e.Value!.Errors).Select(e => Mensaje(e.ErrorMessage)).Distinct().ToArray());

            // Cuando el JSON no se puede leer, MVC añade además un error genérico
            // sobre el parámetro completo; sobra si ya hay errores por campo.
            if (errores.Count > 1) errores.Remove("cuerpo");

            var problema = new ValidationProblemDetails(errores)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = TituloDatosInvalidos,
                Detail = errores.Values.SelectMany(m => m).FirstOrDefault() ?? MensajeGenerico,
            };

            return new BadRequestObjectResult(problema) { ContentTypes = { "application/problem+json" } };
        }

        // "$.fecha" → "fecha"; el error sobre el cuerpo entero → "cuerpo".
        private static string Campo(string clave)
        {
            var limpio = clave.StartsWith("$.") ? clave[2..] : clave;
            return limpio is "" or "$" or "request" ? "cuerpo" : limpio;
        }

        // Los mensajes propios están en español; los del framework (en inglés y
        // con detalles internos) se sustituyen por uno genérico.
        private static string Mensaje(string mensaje) =>
            string.IsNullOrWhiteSpace(mensaje) || mensaje.StartsWith("The ") || mensaje.Contains("JSON") ? MensajeGenerico : mensaje;
    }
}
