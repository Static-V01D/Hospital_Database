using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HospitalAPI.Models
{
    /// <summary>Cuenta con acceso. El id es el de Supabase Auth, que guarda la contraseña.</summary>
    [Table("usuario")]
    public class Usuario
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.None)]
        [Column("id_usuario")]
        public Guid IdUsuario { get; set; }

        [Column("correo")]
        public string Correo { get; set; } = "";

        [Column("nombre")]
        public string Nombre { get; set; } = "";

        [Column("rol")]
        public string Rol { get; set; } = "";

        [Column("activo")]
        public bool Activo { get; set; } = true;

        [Column("id_doctor")]
        public int? IdDoctor { get; set; }
    }
}
