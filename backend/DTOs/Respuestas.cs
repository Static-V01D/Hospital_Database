namespace HospitalAPI.DTOs
{
    // ============================================
    // LO QUE DEVUELVE LA API
    // ============================================
    // Los textos nunca son null: un campo opcional vacío llega como "".

    public class EspecialidadDTO
    {
        public int IdEspecialidad { get; set; }
        public string Nombre { get; set; } = "";
    }

    public class DoctorDTO
    {
        public int IdDoctor { get; set; }
        public string Nombre { get; set; } = "";
        public string Apellido { get; set; } = "";
        public int IdEspecialidad { get; set; }
        public EspecialidadDTO? Especialidad { get; set; }
    }

    /// <summary>Doctor sin su especialidad, para ir anidado dentro de una cita.</summary>
    public class DoctorSimpleDTO
    {
        public int IdDoctor { get; set; }
        public string Nombre { get; set; } = "";
        public string Apellido { get; set; } = "";
        public int IdEspecialidad { get; set; }
    }

    public class PacienteDTO
    {
        public int IdPaciente { get; set; }
        public string Nombre { get; set; } = "";
        public string Apellido { get; set; } = "";
        public DateTime? FechaNacimiento { get; set; }
        public string Telefono { get; set; } = "";
        public string Email { get; set; } = "";
    }

    public class CitaDTO
    {
        public int IdCita { get; set; }
        public int IdPaciente { get; set; }
        public int IdDoctor { get; set; }
        public DateTime Fecha { get; set; }
        public TimeSpan Hora { get; set; }
        public string Motivo { get; set; } = "";
        /// <summary>Ya tiene una consulta registrada.</summary>
        public bool Atendida { get; set; }
        public PacienteDTO? Paciente { get; set; }
        public DoctorSimpleDTO? Doctor { get; set; }
    }

    public class ConsultaDTO
    {
        public int IdConsulta { get; set; }
        public int IdCita { get; set; }
        public string Diagnostico { get; set; } = "";
        public string Observaciones { get; set; } = "";
    }

    // ============================================
    // RESUMEN DEL PANEL GENERAL
    // ============================================

    public class PersonaDTO
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = "";
        public string Apellido { get; set; } = "";
    }

    public class CitaPanelDTO
    {
        public int IdCita { get; set; }
        public DateTime Fecha { get; set; }
        public TimeSpan Hora { get; set; }
        public string Motivo { get; set; } = "";
        /// <summary>True si la cita ya tiene una consulta registrada.</summary>
        public bool Atendida { get; set; }
        public PersonaDTO? Paciente { get; set; }
        public PersonaDTO? Medico { get; set; }
    }

    public class CargaEspecialidadDTO
    {
        public int IdEspecialidad { get; set; }
        public string Nombre { get; set; } = "";
        public int Citas { get; set; }
        public int Medicos { get; set; }
    }

    public class ConsultaRecienteDTO
    {
        public int IdConsulta { get; set; }
        public string Diagnostico { get; set; } = "";
        public DateTime Fecha { get; set; }
        public PersonaDTO? Paciente { get; set; }
    }

    public class PanelResumenDTO
    {
        public DateTime Hoy { get; set; }
        public DateTime FinSemana { get; set; }

        public List<CitaPanelDTO> CitasHoy { get; set; } = [];
        /// <summary>Solo se llena cuando no hay citas hoy.</summary>
        public List<CitaPanelDTO> Proximas { get; set; } = [];

        public int CitasProximos7Dias { get; set; }
        public int TotalPacientes { get; set; }
        public int PacientesConCitaActiva { get; set; }
        public int TotalDoctores { get; set; }
        public int EspecialidadesEnUso { get; set; }

        public List<CargaEspecialidadDTO> CargaPorEspecialidad { get; set; } = [];
        public List<ConsultaRecienteDTO> ConsultasRecientes { get; set; } = [];
    }

    // ============================================
    // CUENTAS
    // ============================================

    public class YoDTO
    {
        public string Nombre { get; set; } = "";
        /// <summary>Null mientras la cuenta no pueda trabajar (ver Estado).</summary>
        public string? Rol { get; set; }
        /// <summary>"activa", "sin_acceso" o "falta_segundo_factor".</summary>
        public string Estado { get; set; } = "";
    }

    public class UsuarioDTO
    {
        public Guid IdUsuario { get; set; }
        public string Correo { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string Rol { get; set; } = "";
        public bool Activo { get; set; }
        public int? IdDoctor { get; set; }
    }

    public class EnlaceDTO
    {
        /// <summary>Un solo uso. Quien lo abra pone la contraseña de la cuenta.</summary>
        public string Enlace { get; set; } = "";
    }

    public class UsuarioCreadoDTO : EnlaceDTO
    {
        public UsuarioDTO Usuario { get; set; } = new();
    }
}
