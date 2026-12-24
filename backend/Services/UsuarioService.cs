using System.Linq.Expressions;
using HospitalAPI.Common;
using HospitalAPI.Data;
using HospitalAPI.DTOs;
using HospitalAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace HospitalAPI.Services
{
    public class UsuarioService(ApplicationDbContext db, ICuentasSupabase cuentas, IUsuarioActual actual, IConfiguration config)
    {
        private static readonly Expression<Func<Usuario, UsuarioDTO>> ADto = u => new UsuarioDTO
        {
            IdUsuario = u.IdUsuario,
            Correo = u.Correo,
            Nombre = u.Nombre,
            Rol = u.Rol,
            Activo = u.Activo,
            IdDoctor = u.IdDoctor,
        };

        public Task<List<UsuarioDTO>> Listar() =>
            db.Usuarios.AsNoTracking().OrderBy(u => u.Nombre).ThenBy(u => u.Correo).Select(ADto).ToListAsync();

        /// <summary>Crea la cuenta y devuelve el enlace con el que la persona pone su contraseña.</summary>
        public async Task<UsuarioCreadoDTO> Crear(UsuarioCrearRequest request)
        {
            var correo = Texto.Limpiar(request.Correo).ToLowerInvariant();
            if (await db.Usuarios.AnyAsync(u => u.Correo.ToLower() == correo))
                throw new ConflictoException("Ya existe una cuenta con ese correo.");
            await ExigirDoctorValido(request, idPropio: null);

            var enlace = await cuentas.Invitar(correo);
            var usuario = new Usuario { IdUsuario = enlace.IdUsuario, Correo = correo };
            Aplicar(usuario, request);
            db.Usuarios.Add(usuario);
            try
            {
                await db.SaveChangesAsync();
            }
            catch
            {
                // Sin su fila aquí, la cuenta de Supabase quedaría huérfana y
                // bloquearía el correo para un segundo intento.
                await cuentas.Borrar(enlace.IdUsuario);
                throw;
            }
            return new UsuarioCreadoDTO { Usuario = ADto.Compile()(usuario), Enlace = Url("invite", enlace) };
        }

        public async Task Actualizar(Guid id, UsuarioEditarRequest request)
        {
            var usuario = await db.Usuarios.FindAsync(id) ?? throw NoExiste();

            // Garantiza que siempre quede al menos un administrador activo.
            if (id == actual.Id && (request.Rol != usuario.Rol || request.Activo != true))
                throw new ConflictoException("No puede cambiar su propio rol ni desactivar su propia cuenta.");
            await ExigirDoctorValido(request, idPropio: id);

            Aplicar(usuario, request);
            usuario.Activo = request.Activo!.Value;
            await db.SaveChangesAsync();
        }

        /// <summary>Enlace para que la persona ponga una contraseña nueva.</summary>
        public async Task<EnlaceDTO> CrearEnlace(Guid id)
        {
            var usuario = await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.IdUsuario == id) ?? throw NoExiste();
            if (!usuario.Activo)
                throw new ConflictoException("La cuenta está desactivada. Actívela antes de generar un enlace.");
            return new EnlaceDTO { Enlace = Url("recovery", await cuentas.Recuperar(usuario.Correo)) };
        }

        // El código va después de "#": el navegador no lo envía a ningún servidor
        // ni queda en sus registros.
        private string Url(string tipo, EnlaceSupabase enlace) =>
            $"{config["App:Url"]?.TrimEnd('/')}/#/acceso?tipo={tipo}&codigo={Uri.EscapeDataString(enlace.Codigo)}";

        private static void Aplicar(Usuario usuario, UsuarioRequest request)
        {
            usuario.Nombre = Texto.Limpiar(request.Nombre);
            usuario.Rol = request.Rol!;
            usuario.IdDoctor = request.IdDoctor;
        }

        private async Task ExigirDoctorValido(UsuarioRequest request, Guid? idPropio)
        {
            if (request.Rol != Roles.Medico)
            {
                if (request.IdDoctor is not null)
                    throw new DatosInvalidosException("idDoctor", "Solo una cuenta de médico se enlaza a una ficha de médico.");
                return;
            }
            if (request.IdDoctor is null || !await db.Doctores.AnyAsync(d => d.IdDoctor == request.IdDoctor))
                throw new DatosInvalidosException("idDoctor", "Seleccione la ficha del médico.");
            if (await db.Usuarios.AnyAsync(u => u.IdDoctor == request.IdDoctor && u.IdUsuario != idPropio))
                throw new ConflictoException("Ese médico ya está enlazado a otra cuenta.");
        }

        private static NoEncontradoException NoExiste() => new("La cuenta no existe.");
    }
}
