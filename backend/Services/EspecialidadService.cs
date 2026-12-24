using System.Linq.Expressions;
using HospitalAPI.Common;
using HospitalAPI.Data;
using HospitalAPI.DTOs;
using HospitalAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace HospitalAPI.Services
{
    public class EspecialidadService(ApplicationDbContext db)
    {
        private static readonly Expression<Func<Especialidad, EspecialidadDTO>> ADto = e => new EspecialidadDTO
        {
            IdEspecialidad = e.IdEspecialidad,
            Nombre = e.Nombre,
        };

        public Task<ResultadoLista<EspecialidadDTO>> Listar(PaginacionQuery paginacion) =>
            db.Especialidades.AsNoTracking()
                .OrderBy(e => e.IdEspecialidad)
                .Select(ADto)
                .PaginarAsync(paginacion);

        public async Task<EspecialidadDTO> Obtener(int id) =>
            await db.Especialidades.AsNoTracking().Where(e => e.IdEspecialidad == id).Select(ADto).FirstOrDefaultAsync()
            ?? throw NoExiste();

        public async Task<EspecialidadDTO> Crear(EspecialidadRequest request)
        {
            var nombre = Texto.Limpiar(request.Nombre);
            await ExigirNombreLibre(nombre, idPropio: null);

            var especialidad = new Especialidad { Nombre = nombre };
            db.Especialidades.Add(especialidad);
            await db.SaveChangesAsync();

            return new EspecialidadDTO { IdEspecialidad = especialidad.IdEspecialidad, Nombre = especialidad.Nombre };
        }

        public async Task Actualizar(int id, EspecialidadRequest request)
        {
            var especialidad = await db.Especialidades.FindAsync(id) ?? throw NoExiste();

            var nombre = Texto.Limpiar(request.Nombre);
            await ExigirNombreLibre(nombre, idPropio: id);

            especialidad.Nombre = nombre;
            await db.SaveChangesAsync();
        }

        public async Task Borrar(int id)
        {
            var especialidad = await db.Especialidades.FindAsync(id) ?? throw NoExiste();

            var medicos = await db.Doctores.CountAsync(d => d.IdEspecialidad == id);
            if (medicos > 0)
                throw new ConflictoException(medicos == 1
                    ? "No se puede eliminar la especialidad: tiene 1 médico asignado."
                    : $"No se puede eliminar la especialidad: tiene {medicos} médicos asignados.");

            db.Especialidades.Remove(especialidad);
            await db.SaveChangesAsync();
        }

        // Dos especialidades no pueden llamarse igual, sin distinguir mayúsculas
        // ni acentos ("Cardiologia" = "Cardiología"). La tabla es pequeña, así
        // que la comparación se hace en memoria.
        private async Task ExigirNombreLibre(string nombre, int? idPropio)
        {
            var buscado = Texto.Normalizar(nombre);
            var existentes = await db.Especialidades.AsNoTracking()
                .Where(e => e.IdEspecialidad != idPropio)
                .Select(e => e.Nombre)
                .ToListAsync();

            var repetida = existentes.FirstOrDefault(n => Texto.Normalizar(n) == buscado);
            if (repetida is not null)
                throw new ConflictoException($"Ya existe una especialidad llamada «{repetida}».");
        }

        private static NoEncontradoException NoExiste() => new("La especialidad no existe.");
    }
}
