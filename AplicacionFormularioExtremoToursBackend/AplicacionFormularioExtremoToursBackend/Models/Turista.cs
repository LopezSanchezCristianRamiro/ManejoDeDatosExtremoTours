using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace AplicacionFormularioExtremoToursBackend.Models
{
    [Table("turista")]
    public class Turista : BaseModel
    {
        [PrimaryKey("idTurista")]
        public long IdTurista { get; set; }

        [Column("idPersona")] public long? IdPersona { get; set; }
        [Column("nacionalidad")] public string? Nacionalidad { get; set; }
        [Column("documentoIdentidad")] public string? DocumentoIdentidad { get; set; }
        [Column("restriccionAlimento")] public string? RestriccionAlimento { get; set; }
        [Column("idReserva")] public long? IdReserva { get; set; }
    }
}
