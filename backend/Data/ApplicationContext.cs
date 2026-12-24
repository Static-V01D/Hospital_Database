using Microsoft.EntityFrameworkCore;
using HospitalAPI.Common;
using HospitalAPI.Models;

namespace HospitalAPI.Data
{
    public class ApplicationDbContext : DbContext
    {
        // Esquema de Postgres donde viven las tablas. Vacío = el esquema por
        // defecto de la conexión ("public"). Las pruebas automatizadas usan
        // "test" (configuración Database:Schema) para no tocar los datos reales.
        private readonly string? _schema;

        private readonly IUsuarioActual? _usuario;
        private readonly ILogger<ApplicationDbContext>? _logger;

        // Constructor
        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options,
            IConfiguration? configuration = null,
            IUsuarioActual? usuario = null,
            ILogger<ApplicationDbContext>? logger = null)
            : base(options)
        {
            _schema = configuration?["Database:Schema"];
            _usuario = usuario;
            _logger = logger;
        }

        // ============================================
        // GUARDADO CON AUDITORÍA
        // ============================================
        // Los triggers de la base (migración 003) anotan cada cambio; aquí se les
        // dice quién lo hizo. El valor solo vive dentro de la transacción, así
        // que no puede pasar a otra petición que reutilice la conexión.

        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            var cambios = ChangeTracker.Entries()
                .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                .Select(e => (Entrada: e, Operacion: e.State))
                .ToList();
            if (cambios.Count == 0) return 0;

            await using var tx = await Database.BeginTransactionAsync(cancellationToken);
            var id = _usuario?.Id?.ToString() ?? "";
            await Database.ExecuteSqlAsync($"select set_config('app.usuario', {id}, true)", cancellationToken);
            var filas = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            await tx.CommitAsync(cancellationToken);

            // Quién, qué y cuál; nunca el contenido.
            foreach (var (entrada, operacion) in cambios)
                _logger?.LogInformation("Escritura {Operacion} {Recurso} {Id} por {Usuario}",
                    operacion, entrada.Metadata.ClrType.Name, entrada.Metadata.FindPrimaryKey()!.Properties
                        .Select(p => entrada.CurrentValues[p]).First(), id);
            return filas;
        }

        // ============================================
        // TABLAS (DBSETS)
        // ============================================

        public DbSet<Paciente> Pacientes { get; set; }
        public DbSet<Doctor> Doctores { get; set; }
        public DbSet<Especialidad> Especialidades { get; set; }
        public DbSet<Cita> Citas { get; set; }
        public DbSet<Consulta> Consultas { get; set; }
        public DbSet<Usuario> Usuarios { get; set; }

        // ============================================
        // CONFIGURACIÓN AVANZADA (FLUENT API)
        // ============================================

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            if (!string.IsNullOrWhiteSpace(_schema))
                modelBuilder.HasDefaultSchema(_schema);

            // Relación 1:1 entre Cita y Consulta
            modelBuilder.Entity<Cita>()
                .HasOne(c => c.Consulta)
                .WithOne(c => c.Cita)
                .HasForeignKey<Consulta>(c => c.IdCita);

            // Relación Paciente → Citas
            modelBuilder.Entity<Paciente>()
                .HasMany(p => p.Citas)
                .WithOne(c => c.Paciente)
                .HasForeignKey(c => c.IdPaciente);

            // Relación Doctor → Citas
            modelBuilder.Entity<Doctor>()
                .HasMany(d => d.Citas)
                .WithOne(c => c.Doctor)
                .HasForeignKey(c => c.IdDoctor);
        }
    }
}