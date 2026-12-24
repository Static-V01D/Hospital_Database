using System.Linq.Expressions;
using HospitalAPI.Common;
using HospitalAPI.Data;
using HospitalAPI.DTOs;
using HospitalAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace HospitalAPI.Services
{
    public class DoctorService(ApplicationDbContext db)
    {
        private static readonly Expression<Func<Doctor, DoctorDTO>> ADto = d => new DoctorDTO
        {
            IdDoctor = d.IdDoctor,
            Nombre = d.Nombre,
            Apellido = d.Apellido,
            IdEspecialidad = d.IdEspecialidad,
            Especialidad = new EspecialidadDTO
            {
                IdEspecialidad = d.Especialidad!.IdEspecialidad,
                Nombre = d.Especialidad.Nombre,
            },
        };

        public Task<ResultadoLista<DoctorDTO>> Listar(int? idEspecialidad, PaginacionQuery paginacion)
        {
            var consulta = db.Doctores.AsNoTracking();
            if (idEspecialidad is not null)
                consulta = consulta.Where(d => d.IdEspecialidad == idEspecialidad);

            return consulta.OrderBy(d => d.IdDoctor).Select(ADto).PaginarAsync(paginacion);
        }

        public async Task<DoctorDTO> Obtener(int id) =>
            await db.Doctores.AsNoTracking().Where(d => d.IdDoctor == id).Select(ADto).FirstOrDefaultAsync()
            ?? throw NoExiste();

        public async Task<DoctorDTO> Crear(DoctorRequest request)
        {
            await ExigirEspecialidad(request.IdEspecialidad);

            var doctor = new Doctor();
            Aplicar(doctor, request);
            db.Doctores.Add(doctor);
            await db.SaveChangesAsync();

            return await Obtener(doctor.IdDoctor);
        }

        public async Task Actualizar(int id, DoctorRequest request)
        {
            var doctor = await db.Doctores.FindAsync(id) ?? throw NoExiste();
            if (doctor.IdEspecialidad != request.IdEspecialidad)
                await ExigirEspecialidad(request.IdEspecialidad);

            Aplicar(doctor, request);
            await db.SaveChangesAsync();
        }

        public async Task Borrar(int id)
        {
            var doctor = await db.Doctores.FindAsync(id) ?? throw NoExiste();

            var citas = await db.Citas.CountAsync(c => c.IdDoctor == id);
            if (citas > 0)
                throw new ConflictoException(citas == 1
                    ? "No se puede eliminar el médico: tiene 1 cita registrada."
                    : $"No se puede eliminar el médico: tiene {citas} citas registradas.");

            if (await db.Usuarios.AnyAsync(u => u.IdDoctor == id))
                throw new ConflictoException("No se puede eliminar el médico: tiene una cuenta de acceso enlazada.");

            db.Doctores.Remove(doctor);
            await db.SaveChangesAsync();
        }

        private static void Aplicar(Doctor doctor, DoctorRequest request)
        {
            doctor.Nombre = Texto.Limpiar(request.Nombre);
            doctor.Apellido = Texto.Limpiar(request.Apellido);
            doctor.IdEspecialidad = request.IdEspecialidad;
        }

        private async Task ExigirEspecialidad(int idEspecialidad)
        {
            if (!await db.Especialidades.AnyAsync(e => e.IdEspecialidad == idEspecialidad))
                throw new DatosInvalidosException("idEspecialidad", "La especialidad indicada no existe.");
        }

        private static NoEncontradoException NoExiste() => new("El médico no existe.");
    }
}
