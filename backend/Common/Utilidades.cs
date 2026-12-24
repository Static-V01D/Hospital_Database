using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalAPI.Common
{
    // ============================================
    // TEXTO
    // ============================================

    public static class Texto
    {
        /// <summary>Quita espacios al inicio y al final y colapsa los repetidos.</summary>
        public static string Limpiar(string? valor) =>
            string.Join(' ', (valor ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>Para comparar nombres sin distinguir mayúsculas ni acentos.</summary>
        public static string Normalizar(string? valor)
        {
            var descompuesto = Limpiar(valor).Normalize(NormalizationForm.FormD);
            var sinAcentos = descompuesto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
            return new string(sinAcentos.ToArray()).ToLowerInvariant();
        }

        /// <summary>Escapa los comodines de LIKE para buscar el texto tal cual.</summary>
        public static string EscaparLike(string valor) =>
            valor.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
    }

    // ============================================
    // FECHA DE LA CLÍNICA
    // ============================================
    // "Hoy" depende de la zona horaria de la clínica, no de la del servidor.

    public interface IReloj
    {
        DateTime Hoy { get; }
    }

    public class RelojClinica(IConfiguration configuration) : IReloj
    {
        private readonly TimeZoneInfo _zona =
            TimeZoneInfo.FindSystemTimeZoneById(configuration["Clinica:ZonaHoraria"] ?? "America/Puerto_Rico");

        public DateTime Hoy => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _zona).Date;
    }

    // ============================================
    // PAGINACIÓN
    // ============================================
    // Opcional y compatible: sin parámetros se devuelve la lista completa,
    // como siempre. Con ?pagina= o ?tamano= se devuelve solo esa página y el
    // total viaja en la cabecera X-Total-Count. El cuerpo es siempre un arreglo.

    public class PaginacionQuery
    {
        public const int TamanoPorDefecto = 50;
        public const int TamanoMaximo = 200;
        // Tope para que (pagina - 1) * tamano nunca desborde un int.
        public const int PaginaMaxima = 1_000_000;

        [Range(1, PaginaMaxima, ErrorMessage = "La página debe estar entre 1 y 1000000.")]
        public int? Pagina { get; set; }

        [Range(1, TamanoMaximo, ErrorMessage = "El tamaño de página debe estar entre 1 y 200.")]
        public int? Tamano { get; set; }

        public bool Activa => Pagina is not null || Tamano is not null;
    }

    public record ResultadoLista<T>(IReadOnlyList<T> Elementos, int? Total);

    public static class PaginacionExtensions
    {
        public const string CabeceraTotal = "X-Total-Count";

        public static async Task<ResultadoLista<T>> PaginarAsync<T>(this IQueryable<T> consulta, PaginacionQuery paginacion)
        {
            if (!paginacion.Activa)
                return new ResultadoLista<T>(await consulta.ToListAsync(), null);

            var tamano = paginacion.Tamano ?? PaginacionQuery.TamanoPorDefecto;
            var pagina = paginacion.Pagina ?? 1;
            var total = await consulta.CountAsync();
            var elementos = await consulta.Skip((pagina - 1) * tamano).Take(tamano).ToListAsync();
            return new ResultadoLista<T>(elementos, total);
        }

        public static ActionResult<IEnumerable<T>> Lista<T>(this ControllerBase controller, ResultadoLista<T> resultado)
        {
            if (resultado.Total is { } total)
                controller.Response.Headers[CabeceraTotal] = total.ToString(CultureInfo.InvariantCulture);
            return controller.Ok(resultado.Elementos);
        }
    }

    // ============================================
    // VALIDACIONES PROPIAS
    // ============================================

    /// <summary>Correo opcional: vacío es válido; si se escribe, debe tener formato de correo.</summary>
    public class CorreoOpcionalAttribute : ValidationAttribute
    {
        private static readonly EmailAddressAttribute Formato = new();

        public CorreoOpcionalAttribute() => ErrorMessage = "Escriba un correo electrónico válido.";

        public override bool IsValid(object? value) =>
            value is not string texto || string.IsNullOrWhiteSpace(texto) || Formato.IsValid(texto.Trim());
    }

    /// <summary>Teléfono opcional: vacío es válido; si se escribe, entre 7 y 15 dígitos y solo signos habituales.</summary>
    public class TelefonoOpcionalAttribute : ValidationAttribute
    {
        public TelefonoOpcionalAttribute() => ErrorMessage = "Escriba un teléfono válido (de 7 a 15 dígitos).";

        public override bool IsValid(object? value)
        {
            if (value is not string texto || string.IsNullOrWhiteSpace(texto)) return true;
            if (texto.Any(c => !char.IsAsciiDigit(c) && " +-().".IndexOf(c) < 0)) return false;
            var digitos = texto.Count(char.IsAsciiDigit);
            return digitos is >= 7 and <= 15;
        }
    }

    /// <summary>Fecha dentro de un rango razonable (descarta valores por defecto y errores de captura).</summary>
    public class FechaRazonableAttribute : ValidationAttribute
    {
        public int AnioMinimo { get; set; } = 2000;
        public int AnioMaximo { get; set; } = 2100;

        public FechaRazonableAttribute() => ErrorMessage = "Indique una fecha válida.";

        public override bool IsValid(object? value) =>
            value is null || (value is DateTime fecha && fecha.Year >= AnioMinimo && fecha.Year <= AnioMaximo);
    }

    /// <summary>Horas en que la clínica da citas. La base de datos aplica el mismo límite (migración 002).</summary>
    public static class HorarioClinica
    {
        public static readonly TimeSpan Apertura = new(6, 0, 0);
        public static readonly TimeSpan Cierre = new(22, 0, 0);
    }

    /// <summary>Hora de cita: dentro del horario de la clínica y sin segundos.</summary>
    public class HoraDelDiaAttribute : ValidationAttribute
    {
        public HoraDelDiaAttribute() => ErrorMessage = "Indique una hora entre las 6:00 a. m. y las 10:00 p. m.";

        public override bool IsValid(object? value) =>
            value is null || (value is TimeSpan hora && hora >= HorarioClinica.Apertura && hora < HorarioClinica.Cierre && hora.Seconds == 0 && hora.Milliseconds == 0);
    }
}
