using System.ComponentModel.DataAnnotations;
using HospitalAPI.Common;

namespace HospitalAPI.DTOs
{
    // ============================================
    // LO QUE ACEPTA LA API
    // ============================================
    // La API ya no recibe las entidades de la base de datos: solo estos
    // campos. Cualquier otro que venga en el JSON (ids, objetos anidados) se
    // ignora. El id del registro siempre es el de la ruta.
    //
    // Los límites de longitud son los de las columnas (database/migrations) o, en los
    // textos libres, los de los formularios del frontend.

    public class EspecialidadRequest
    {
        [Required(ErrorMessage = "Escriba el nombre de la especialidad.")]
        [StringLength(100, ErrorMessage = "El nombre no puede pasar de 100 caracteres.")]
        public string? Nombre { get; set; }
    }

    public class DoctorRequest
    {
        [Required(ErrorMessage = "Escriba el nombre del médico.")]
        [StringLength(50, ErrorMessage = "El nombre no puede pasar de 50 caracteres.")]
        public string? Nombre { get; set; }

        [Required(ErrorMessage = "Escriba el apellido del médico.")]
        [StringLength(50, ErrorMessage = "El apellido no puede pasar de 50 caracteres.")]
        public string? Apellido { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Seleccione la especialidad.")]
        public int IdEspecialidad { get; set; }
    }

    public class PacienteRequest
    {
        [Required(ErrorMessage = "Escriba el nombre del paciente.")]
        [StringLength(50, ErrorMessage = "El nombre no puede pasar de 50 caracteres.")]
        public string? Nombre { get; set; }

        [Required(ErrorMessage = "Escriba el apellido del paciente.")]
        [StringLength(50, ErrorMessage = "El apellido no puede pasar de 50 caracteres.")]
        public string? Apellido { get; set; }

        [FechaRazonable(AnioMinimo = 1900, ErrorMessage = "Indique una fecha de nacimiento válida.")]
        public DateTime? FechaNacimiento { get; set; }

        [TelefonoOpcional]
        [StringLength(20, ErrorMessage = "El teléfono no puede pasar de 20 caracteres.")]
        public string? Telefono { get; set; }

        [CorreoOpcional]
        [StringLength(100, ErrorMessage = "El correo no puede pasar de 100 caracteres.")]
        public string? Email { get; set; }
    }

    public class CitaRequest
    {
        [Range(1, int.MaxValue, ErrorMessage = "Seleccione el paciente.")]
        public int IdPaciente { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Seleccione el médico.")]
        public int IdDoctor { get; set; }

        [Required(ErrorMessage = "Indique la fecha de la cita.")]
        [FechaRazonable]
        public DateTime? Fecha { get; set; }

        [Required(ErrorMessage = "Indique la hora de la cita.")]
        [HoraDelDia]
        public TimeSpan? Hora { get; set; }

        [Required(ErrorMessage = "Describa el motivo de la cita.")]
        [StringLength(500, ErrorMessage = "El motivo no puede pasar de 500 caracteres.")]
        public string? Motivo { get; set; }
    }

    public class ConsultaRequest
    {
        [Range(1, int.MaxValue, ErrorMessage = "Seleccione la cita atendida.")]
        public int IdCita { get; set; }

        [Required(ErrorMessage = "Escriba el diagnóstico.")]
        [StringLength(500, ErrorMessage = "El diagnóstico no puede pasar de 500 caracteres.")]
        public string? Diagnostico { get; set; }

        [Required(ErrorMessage = "Escriba las observaciones. Si no aplica, indique «Ninguna».")]
        [StringLength(4000, ErrorMessage = "Las observaciones no pueden pasar de 4000 caracteres.")]
        public string? Observaciones { get; set; }
    }

    public abstract class UsuarioRequest
    {
        [Required(ErrorMessage = "Escriba el nombre de la persona.")]
        [StringLength(100, ErrorMessage = "El nombre no puede pasar de 100 caracteres.")]
        public string? Nombre { get; set; }

        [Required(ErrorMessage = "Seleccione el rol.")]
        [RegularExpression("^(admin|recepcion|medico)$", ErrorMessage = "Seleccione un rol válido.")]
        public string? Rol { get; set; }

        /// <summary>Obligatorio para el rol "medico"; vacío en los demás.</summary>
        public int? IdDoctor { get; set; }
    }

    public class UsuarioCrearRequest : UsuarioRequest
    {
        [Required(ErrorMessage = "Escriba el correo.")]
        [CorreoOpcional]
        [StringLength(100, ErrorMessage = "El correo no puede pasar de 100 caracteres.")]
        public string? Correo { get; set; }
    }

    public class UsuarioEditarRequest : UsuarioRequest
    {
        [Required(ErrorMessage = "Indique si la cuenta está activa.")]
        public bool? Activo { get; set; }
    }

    // ============================================
    // FILTROS DE LISTADO (query string)
    // ============================================

    public class CitasFiltro
    {
        /// <summary>Fecha mínima, inclusive (YYYY-MM-DD).</summary>
        public DateTime? Desde { get; set; }
        /// <summary>Fecha máxima, inclusive (YYYY-MM-DD).</summary>
        public DateTime? Hasta { get; set; }
        public int? IdDoctor { get; set; }
        public int? IdPaciente { get; set; }
    }
}
