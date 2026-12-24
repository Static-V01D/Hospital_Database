using System.Globalization;
using System.Linq.Expressions;
using HospitalAPI.Common;
using HospitalAPI.Data;
using HospitalAPI.DTOs;
using HospitalAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace HospitalAPI.Services
{
    /// <summary>
    /// Todo lo que muestra el Panel general, calculado en la base de datos y
    /// devuelto en una sola respuesta. Antes el navegador descargaba las cinco
    /// tablas completas y hacía estas cuentas por su lado.
    /// </summary>
    public class PanelService(ApplicationDbContext db, IReloj reloj, IUsuarioActual usuario)
    {
        private const int MaxProximas = 5;
        private const int MaxConsultasRecientes = 4;

        private static readonly Expression<Func<Cita, CitaPanelDTO>> ACitaPanel = c => new CitaPanelDTO
        {
            IdCita = c.IdCita,
            Fecha = c.Fecha,
            Hora = c.Hora,
            Motivo = c.Motivo ?? "",
            Atendida = c.Consulta != null,
            Paciente = new PersonaDTO { Id = c.Paciente!.IdPaciente, Nombre = c.Paciente.Nombre, Apellido = c.Paciente.Apellido },
            Medico = new PersonaDTO { Id = c.Doctor!.IdDoctor, Nombre = c.Doctor.Nombre, Apellido = c.Doctor.Apellido },
        };

        /// <param name="hoy">Fecha que el navegador considera "hoy"; si falta, la de la clínica.</param>
        public async Task<PanelResumenDTO> Resumen(DateTime? hoy)
        {
            var dia = (hoy ?? reloj.Hoy).Date;
            var finSemana = dia.AddDays(7);

            // Un médico ve el panel de su propia agenda; recepción, sin diagnósticos.
            var propio = usuario.SoloDoctor;
            var citas = db.Citas.AsNoTracking().Where(c => propio == null || c.IdDoctor == propio);

            var citasHoy = await citas
                .Where(c => c.Fecha == dia)
                .OrderBy(c => c.Hora).ThenBy(c => c.IdCita)
                .Select(ACitaPanel)
                .ToListAsync();

            // El panel solo enseña las próximas cuando hoy no hay ninguna.
            var proximas = citasHoy.Count > 0
                ? []
                : await citas
                    .Where(c => c.Fecha > dia)
                    .OrderBy(c => c.Fecha).ThenBy(c => c.Hora).ThenBy(c => c.IdCita)
                    .Take(MaxProximas)
                    .Select(ACitaPanel)
                    .ToListAsync();

            var citasProximos7Dias = await citas.CountAsync(c => c.Fecha > dia && c.Fecha <= finSemana);

            var totalPacientes = propio == null
                ? await db.Pacientes.CountAsync()
                : await citas.Select(c => c.IdPaciente).Distinct().CountAsync();
            var pacientesConCitaActiva = await citas
                .Where(c => c.Fecha >= dia && c.Consulta == null)
                .Select(c => c.IdPaciente)
                .Distinct()
                .CountAsync();

            var carga = await db.Especialidades.AsNoTracking()
                .Select(e => new CargaEspecialidadDTO
                {
                    IdEspecialidad = e.IdEspecialidad,
                    Nombre = e.Nombre,
                    Medicos = e.Doctores!.Count(),
                    Citas = e.Doctores!.SelectMany(d => d.Citas!).Count(),
                })
                .ToListAsync();

            var recientes = usuario.Rol == Roles.Recepcion ? [] : await db.Consultas.AsNoTracking()
                .Where(c => propio == null || c.Cita!.IdDoctor == propio)
                .OrderByDescending(c => c.IdConsulta)
                .Take(MaxConsultasRecientes)
                .Select(c => new ConsultaRecienteDTO
                {
                    IdConsulta = c.IdConsulta,
                    Diagnostico = c.Diagnostico ?? "",
                    Fecha = c.Cita!.Fecha,
                    Paciente = new PersonaDTO
                    {
                        Id = c.Cita.Paciente!.IdPaciente,
                        Nombre = c.Cita.Paciente.Nombre,
                        Apellido = c.Cita.Paciente.Apellido,
                    },
                })
                .ToListAsync();

            var porNombre = StringComparer.Create(new CultureInfo("es"), ignoreCase: true);

            return new PanelResumenDTO
            {
                Hoy = dia,
                FinSemana = finSemana,
                CitasHoy = citasHoy,
                Proximas = proximas,
                CitasProximos7Dias = citasProximos7Dias,
                TotalPacientes = totalPacientes,
                PacientesConCitaActiva = pacientesConCitaActiva,
                // Todo médico pertenece a una especialidad (llave obligatoria),
                // así que estos dos totales salen de la misma consulta de carga.
                TotalDoctores = carga.Sum(e => e.Medicos),
                EspecialidadesEnUso = carga.Count(e => e.Medicos > 0),
                CargaPorEspecialidad = [.. carga.OrderByDescending(e => e.Citas).ThenBy(e => e.Nombre, porNombre)],
                ConsultasRecientes = recientes,
            };
        }
    }
}
