using System.Linq.Expressions;
using HospitalAPI.Common;
using HospitalAPI.Data;
using HospitalAPI.DTOs;
using HospitalAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace HospitalAPI.Services
{
    public class PacienteService(ApplicationDbContext db, IReloj reloj, IUsuarioActual usuario)
    {
        private static readonly Expression<Func<Paciente, PacienteDTO>> ADto = p => new PacienteDTO
        {
            IdPaciente = p.IdPaciente,
            Nombre = p.Nombre,
            Apellido = p.Apellido,
            FechaNacimiento = p.FechaNacimiento,
            Telefono = p.Telefono ?? "",
            Email = p.Email ?? "",
        };

        // Un médico solo ve a los pacientes con los que tiene alguna cita.
        private IQueryable<Paciente> Visibles() =>
            usuario.SoloDoctor is { } propio
                ? db.Pacientes.AsNoTracking().Where(p => p.Citas!.Any(c => c.IdDoctor == propio))
                : db.Pacientes.AsNoTracking();

        /// <param name="buscar">Texto libre: coincide con nombre y apellido, correo o teléfono.</param>
        public Task<ResultadoLista<PacienteDTO>> Listar(string? buscar, PaginacionQuery paginacion)
        {
            var consulta = Visibles();

            var texto = Texto.Limpiar(buscar);
            if (texto.Length > 0)
            {
                var patron = $"%{Texto.EscaparLike(texto)}%";
                consulta = consulta.Where(p =>
                    EF.Functions.ILike(p.Nombre + " " + p.Apellido, patron, "\\") ||
                    EF.Functions.ILike(p.Email ?? "", patron, "\\") ||
                    EF.Functions.ILike(p.Telefono ?? "", patron, "\\"));
            }

            return consulta.OrderBy(p => p.IdPaciente).Select(ADto).PaginarAsync(paginacion);
        }

        public async Task<PacienteDTO> Obtener(int id) =>
            await Visibles().Where(p => p.IdPaciente == id).Select(ADto).FirstOrDefaultAsync()
            ?? throw NoExiste();

        public async Task<PacienteDTO> Crear(PacienteRequest request)
        {
            var paciente = new Paciente();
            Aplicar(paciente, request);
            db.Pacientes.Add(paciente);
            await db.SaveChangesAsync();

            return await Obtener(paciente.IdPaciente);
        }

        public async Task Actualizar(int id, PacienteRequest request)
        {
            var paciente = await db.Pacientes.FindAsync(id) ?? throw NoExiste();
            Aplicar(paciente, request);
            await db.SaveChangesAsync();
        }

        public async Task Borrar(int id)
        {
            var paciente = await db.Pacientes.FindAsync(id) ?? throw NoExiste();

            var citas = await db.Citas.CountAsync(c => c.IdPaciente == id);
            if (citas > 0)
                throw new ConflictoException(citas == 1
                    ? "No se puede eliminar el paciente: tiene 1 cita registrada."
                    : $"No se puede eliminar el paciente: tiene {citas} citas registradas.");

            db.Pacientes.Remove(paciente);
            await db.SaveChangesAsync();
        }

        private void Aplicar(Paciente paciente, PacienteRequest request)
        {
            var nacimiento = request.FechaNacimiento?.Date;
            if (nacimiento > reloj.Hoy)
                throw new DatosInvalidosException("fechaNacimiento", "La fecha de nacimiento no puede ser futura.");

            paciente.Nombre = Texto.Limpiar(request.Nombre);
            paciente.Apellido = Texto.Limpiar(request.Apellido);
            paciente.FechaNacimiento = nacimiento;
            paciente.Telefono = Texto.Limpiar(request.Telefono);
            paciente.Email = Texto.Limpiar(request.Email);
        }

        private static NoEncontradoException NoExiste() => new("El paciente no existe.");
    }
}
