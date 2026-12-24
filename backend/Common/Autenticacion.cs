using System.Security.Claims;
using HospitalAPI.Data;
using HospitalAPI.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace HospitalAPI.Common
{
    // ============================================
    // SESIÓN Y PERMISOS
    // ============================================
    // Supabase Auth comprueba la contraseña y firma el token. El API valida la
    // firma con las llaves públicas de Supabase y busca la cuenta en la tabla
    // "usuario": de ahí salen el rol y el estado, nunca del token. Por eso
    // desactivar una cuenta la deja fuera de inmediato, y una cuenta creada por
    // fuera en Supabase no puede entrar a nada.
    //
    // Todo endpoint exige una cuenta activa salvo que diga lo contrario; el
    // olvido de un atributo deja el endpoint cerrado, no abierto.

    public static class Roles
    {
        public const string Admin = "admin";
        public const string Recepcion = "recepcion";
        public const string Medico = "medico";

        public const string AdminORecepcion = Admin + "," + Recepcion;
        public const string AdminOMedico = Admin + "," + Medico;

        public static readonly string[] Todos = [Admin, Recepcion, Medico];
    }

    public static class EstadoCuenta
    {
        public const string Activa = "activa";
        public const string SinAcceso = "sin_acceso";
        public const string FaltaSegundoFactor = "falta_segundo_factor";
    }

    public static class Autenticacion
    {
        /// <summary>Solo pide un token válido, aunque la cuenta aún no tenga permisos.</summary>
        public const string SoloSesion = "SoloSesion";

        internal const string Rol = "rol";
        internal const string Estado = "estado";
        internal const string Nombre = "nombre_cuenta";
        internal const string IdDoctor = "id_doctor";

        public static IServiceCollection AddAutenticacion(this IServiceCollection services, IConfiguration config)
        {
            var emisor = $"https://{config["Supabase:Proyecto"]}.supabase.co/auth/v1";

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
            {
                options.Authority = emisor;
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = emisor,
                    ValidAudience = "authenticated",
                    ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                    RoleClaimType = Rol,
                };
                options.Events = new JwtBearerEvents { OnTokenValidated = CargarCuenta };
            });

            services.AddAuthorization(options =>
            {
                var cuentaActiva = new AuthorizationPolicyBuilder()
                    .RequireAuthenticatedUser()
                    .RequireRole(Roles.Todos)
                    .Build();
                options.DefaultPolicy = cuentaActiva;
                options.FallbackPolicy = cuentaActiva;
                options.AddPolicy(SoloSesion, p => p.RequireAuthenticatedUser());
            });

            services.AddHttpContextAccessor();
            services.AddScoped<IUsuarioActual, UsuarioActual>();
            return services;
        }

        // El rol solo se añade a la sesión si la cuenta puede usarlo ahora mismo.
        private static async Task CargarCuenta(TokenValidatedContext contexto)
        {
            var token = contexto.Principal!;
            if (!Guid.TryParse(token.FindFirstValue("sub"), out var id))
            {
                contexto.Fail("El token no identifica a un usuario.");
                return;
            }

            var db = contexto.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
            var cuenta = await db.Usuarios.AsNoTracking()
                .FirstOrDefaultAsync(u => u.IdUsuario == id, contexto.HttpContext.RequestAborted);

            var estado = cuenta is not { Activo: true } ? EstadoCuenta.SinAcceso
                // "aal2": la sesión pasó por el segundo factor.
                : cuenta.Rol == Roles.Admin && token.FindFirstValue("aal") != "aal2" ? EstadoCuenta.FaltaSegundoFactor
                : EstadoCuenta.Activa;

            // Identidad nueva: del token no se arrastra ningún dato que decida permisos.
            var datos = new List<Claim> { new("sub", id.ToString()), new(Estado, estado) };
            if (cuenta is not null) datos.Add(new Claim(Nombre, cuenta.Nombre));
            if (estado == EstadoCuenta.Activa)
            {
                datos.Add(new Claim(Rol, cuenta!.Rol));
                if (cuenta.IdDoctor is { } idDoctor) datos.Add(new Claim(IdDoctor, idDoctor.ToString()));
            }
            contexto.Principal = new ClaimsPrincipal(
                new ClaimsIdentity(datos, contexto.Scheme.Name, "sub", Rol));
        }
    }

    // ============================================
    // USUARIO DE LA PETICIÓN
    // ============================================

    public interface IUsuarioActual
    {
        Guid? Id { get; }
        string Nombre { get; }
        string? Rol { get; }
        string Estado { get; }

        /// <summary>
        /// Si tiene valor, solo puede ver lo relacionado con ese médico.
        /// Null = sin restricción por pertenencia.
        /// </summary>
        int? SoloDoctor { get; }
    }

    public class UsuarioActual(IHttpContextAccessor acceso) : IUsuarioActual
    {
        private ClaimsPrincipal? Sesion => acceso.HttpContext?.User;

        public Guid? Id => Guid.TryParse(Sesion?.FindFirstValue("sub"), out var id) ? id : null;
        public string Nombre => Sesion?.FindFirstValue(Autenticacion.Nombre) ?? "";
        public string? Rol => Sesion?.FindFirstValue(Autenticacion.Rol);
        public string Estado => Sesion?.FindFirstValue(Autenticacion.Estado) ?? EstadoCuenta.SinAcceso;

        // Un médico sin ficha (no debería existir) no ve nada: ningún id es 0.
        public int? SoloDoctor => Rol == Roles.Medico
            ? int.TryParse(Sesion?.FindFirstValue(Autenticacion.IdDoctor), out var id) ? id : 0
            : null;
    }
}
