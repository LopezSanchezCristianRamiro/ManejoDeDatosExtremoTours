using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;
using System;

namespace AplicacionFormularioExtremoToursBackend.Models
{
    [Table("usuario")]
    public class Usuario : BaseModel
    {
        [PrimaryKey("idUsuario")]
        public long IdUsuario { get; set; }

        [Column("idPersona")] public long? IdPersona { get; set; }
        [Column("nombreUsuario")] public string NombreUsuario { get; set; } = "";
        [Column("contraseña")] public string ContrasenaHash { get; set; } = "";
        [Column("correoElectronico")] public string CorreoElectronico { get; set; } = "";
        [Column("estado")] public short Estado { get; set; } = 1;
        [Column("fechaActualizacion")] public DateTime FechaActualizacion { get; set; }
    }
}
