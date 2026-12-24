using System.Linq.Expressions;
using HospitalAPI.Common;
using HospitalAPI.Data;
using HospitalAPI.DTOs;
using HospitalAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace HospitalAPI.Services
{
    public class ConsultaService(ApplicationDbContext db, IReloj reloj, IUsuarioActual usuario)
    {
        private static readonly Expression<Func<Consulta, ConsultaDTO>> ADto = c => new ConsultaDTO
        {
            IdConsulta = c.IdConsulta,
            IdCita = c.IdCita,
            Diagnostico = c.Diagnostico ?? "",
            Observaciones = c.Observaciones ?? "",
        };

        // Un médico solo ve y edita las consultas de sus propias citas. Las
        // ajenas se tratan como inexistentes, para no revelar que existen.
        private IQueryable<Consulta> Visibles() =>
            usuario.SoloDoctor is { } propio
                ? db.Consultas.Where(c => c.Cita!.IdDoctor == propio)
                : db.Consultas;

        public Task<ResultadoLista<ConsultaDTO>> Listar(PaginacionQuery paginacion) =>
            Visibles().AsNoTracking()
                .OrderBy(c => c.IdConsulta)
                .Select(ADto)
                .PaginarAsync(paginacion);

        public async Task<ConsultaDTO> Obtener(int id) =>
            await Visibles().AsNoTracking().Where(c => c.IdConsulta == id).Select(ADto).FirstOrDefaultAsync()
            ?? throw NoExiste();

        public async Task<ConsultaDTO> Crear(ConsultaRequest request)
        {
            await ExigirCitaDisponible(request.IdCita, idPropio: null);

            var consulta = new Consulta();
            Aplicar(consulta, request);
            db.Consultas.Add(consulta);
            await db.SaveChangesAsync();

            return await Obtener(consulta.IdConsulta);
        }

        public async Task Actualizar(int id, ConsultaRequest request)
        {
            var consulta = await Visibles().FirstOrDefaultAsync(c => c.IdConsulta == id) ?? throw NoExiste();
            if (consulta.IdCita != request.IdCita)
                await ExigirCitaDisponible(request.IdCita, idPropio: id);

            Aplicar(consulta, request);
            await db.SaveChangesAsync();
        }

        public async Task Borrar(int id)
        {
            var consulta = await Visibles().FirstOrDefaultAsync(c => c.IdConsulta == id) ?? throw NoExiste();
            db.Consultas.Remove(consulta);
            await db.SaveChangesAsync();
        }

        private static void Aplicar(Consulta consulta, ConsultaRequest request)
        {
            consulta.IdCita = request.IdCita;
            consulta.Diagnostico = Texto.Limpiar(request.Diagnostico);
            consulta.Observaciones = (request.Observaciones ?? "").Trim();
        }

        // La cita debe existir, ser de hoy o anterior, y no tener ya una consulta.
        private async Task ExigirCitaDisponible(int idCita, int? idPropio)
        {
            var propio = usuario.SoloDoctor;
            var cita = await db.Citas.AsNoTracking()
                .Where(c => c.IdCita == idCita && (propio == null || c.IdDoctor == propio))
                .Select(c => new { c.Fecha, IdConsulta = (int?)c.Consulta!.IdConsulta })
                .FirstOrDefaultAsync()
                ?? throw new DatosInvalidosException("idCita", "La cita indicada no existe.");

            if (cita.IdConsulta is not null && cita.IdConsulta != idPropio)
                throw new ConflictoException("Esta cita ya tiene una consulta registrada.");

            if (cita.Fecha > reloj.Hoy)
                throw new ConflictoException("Solo puede registrar consultas de citas de hoy o anteriores.");
        }

        private static NoEncontradoException NoExiste() => new("La consulta no existe.");
    }
}
