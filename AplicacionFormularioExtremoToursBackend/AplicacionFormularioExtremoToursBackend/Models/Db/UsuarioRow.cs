using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;
using System;

namespace AplicacionFormularioExtremoToursBackend.Models.Db
{
    [Table("usuario")]
    public class UsuarioRow : BaseModel
    {
        [PrimaryKey("idUsuario", false)]
        public long IdUsuario { get; set; }

        [Column("idPersona")]
        public long? IdPersona { get; set; }

        [Column("nombreUsuario")]
        public string? NombreUsuario { get; set; }

        // 👇 Importante: mapa a la columna con ñ
        [Column("contraseña")]
        public string? Contrasena { get; set; }

        [Column("correoElectronico")]
        public string? CorreoElectronico { get; set; }

        [Column("estado")]
        public short? Estado { get; set; }

        [Column("fechaActualizacion")]
        public DateTimeOffset? FechaActualizacion { get; set; }

        [Column("rol")]
        public string? Rol { get; set; }
    }
}
