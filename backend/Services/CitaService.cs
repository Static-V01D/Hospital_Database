using System.Linq.Expressions;
using HospitalAPI.Common;
using HospitalAPI.Data;
using HospitalAPI.DTOs;
using HospitalAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace HospitalAPI.Services
{
    public class CitaService(ApplicationDbContext db, IReloj reloj, IUsuarioActual usuario)
    {
        private static readonly Expression<Func<Cita, CitaDTO>> ADto = c => new CitaDTO
        {
            IdCita = c.IdCita,
            IdPaciente = c.IdPaciente,
            IdDoctor = c.IdDoctor,
            Fecha = c.Fecha,
            Hora = c.Hora,
            Motivo = c.Motivo ?? "",
            Atendida = c.Consulta != null,
            Paciente = new PacienteDTO
            {
                IdPaciente = c.Paciente!.IdPaciente,
                Nombre = c.Paciente.Nombre,
                Apellido = c.Paciente.Apellido,
                FechaNacimiento = c.Paciente.FechaNacimiento,
                Telefono = c.Paciente.Telefono ?? "",
                Email = c.Paciente.Email ?? "",
            },
            Doctor = new DoctorSimpleDTO
            {
                IdDoctor = c.Doctor!.IdDoctor,
                Nombre = c.Doctor.Nombre,
                Apellido = c.Doctor.Apellido,
                IdEspecialidad = c.Doctor.IdEspecialidad,
            },
        };

        // Un médico solo ve sus citas.
        private IQueryable<Cita> Visibles() =>
            usuario.SoloDoctor is { } propio
                ? db.Citas.AsNoTracking().Where(c => c.IdDoctor == propio)
                : db.Citas.AsNoTracking();

        public Task<ResultadoLista<CitaDTO>> Listar(CitasFiltro filtro, PaginacionQuery paginacion)
        {
            var consulta = Visibles();

            if (filtro.Desde is { } desde) consulta = consulta.Where(c => c.Fecha >= desde.Date);
            if (filtro.Hasta is { } hasta) consulta = consulta.Where(c => c.Fecha <= hasta.Date);
            if (filtro.IdDoctor is { } idDoctor) consulta = consulta.Where(c => c.IdDoctor == idDoctor);
            if (filtro.IdPaciente is { } idPaciente) consulta = consulta.Where(c => c.IdPaciente == idPaciente);

            return consulta
                .OrderBy(c => c.Fecha).ThenBy(c => c.Hora).ThenBy(c => c.IdCita)
                .Select(ADto)
                .PaginarAsync(paginacion);
        }

        public async Task<CitaDTO> Obtener(int id) =>
            await Visibles().Where(c => c.IdCita == id).Select(ADto).FirstOrDefaultAsync()
            ?? throw NoExiste();

        public async Task<CitaDTO> Crear(CitaRequest request)
        {
            await ExigirPaciente(request.IdPaciente);
            await ExigirDoctor(request.IdDoctor);
            await ExigirHorarioLibre(request, idPropio: null);

            var cita = new Cita();
            Aplicar(cita, request);
            db.Citas.Add(cita);
            await db.SaveChangesAsync();

            return await Obtener(cita.IdCita);
        }

        public async Task Actualizar(int id, CitaRequest request)
        {
            var cita = await db.Citas.FindAsync(id) ?? throw NoExiste();

            if (cita.IdPaciente != request.IdPaciente) await ExigirPaciente(request.IdPaciente);
            if (cita.IdDoctor != request.IdDoctor) await ExigirDoctor(request.IdDoctor);
            await ExigirHorarioLibre(request, idPropio: id);

            // Una consulta solo puede existir para una cita de hoy o anterior.
            if (request.Fecha!.Value.Date > reloj.Hoy && await db.Consultas.AnyAsync(c => c.IdCita == id))
                throw new ConflictoException("La cita ya tiene una consulta registrada y no puede moverse a una fecha futura.");

            Aplicar(cita, request);
            await db.SaveChangesAsync();
        }

        public async Task Borrar(int id)
        {
            var cita = await db.Citas.FindAsync(id) ?? throw NoExiste();

            if (await db.Consultas.AnyAsync(c => c.IdCita == id))
                throw new ConflictoException("No se puede eliminar la cita: tiene una consulta registrada. Elimine primero la consulta.");

            db.Citas.Remove(cita);
            await db.SaveChangesAsync();
        }

        private static void Aplicar(Cita cita, CitaRequest request)
        {
            cita.IdPaciente = request.IdPaciente;
            cita.IdDoctor = request.IdDoctor;
            cita.Fecha = request.Fecha!.Value.Date;
            cita.Hora = request.Hora!.Value;
            cita.Motivo = Texto.Limpiar(request.Motivo);
        }

        // Ni el médico ni el paciente pueden tener dos citas en la misma fecha y hora.
        private async Task ExigirHorarioLibre(CitaRequest request, int? idPropio)
        {
            var fecha = request.Fecha!.Value.Date;
            var hora = request.Hora!.Value;

            var choques = await db.Citas.AsNoTracking()
                .Where(c => c.IdCita != idPropio && c.Fecha == fecha && c.Hora == hora
                            && (c.IdDoctor == request.IdDoctor || c.IdPaciente == request.IdPaciente))
                .Select(c => new { c.IdDoctor, c.IdPaciente })
                .ToListAsync();

            if (choques.Any(c => c.IdDoctor == request.IdDoctor))
                throw new ConflictoException("El médico ya tiene una cita en esa fecha y hora.");
            if (choques.Any(c => c.IdPaciente == request.IdPaciente))
                throw new ConflictoException("El paciente ya tiene otra cita en esa fecha y hora.");
        }

        private async Task ExigirPaciente(int idPaciente)
        {
            if (!await db.Pacientes.AnyAsync(p => p.IdPaciente == idPaciente))
                throw new DatosInvalidosException("idPaciente", "El paciente indicado no existe.");
        }

        private async Task ExigirDoctor(int idDoctor)
        {
            if (!await db.Doctores.AnyAsync(d => d.IdDoctor == idDoctor))
                throw new DatosInvalidosException("idDoctor", "El médico indicado no existe.");
        }

        private static NoEncontradoException NoExiste() => new("La cita no existe.");
    }
}
