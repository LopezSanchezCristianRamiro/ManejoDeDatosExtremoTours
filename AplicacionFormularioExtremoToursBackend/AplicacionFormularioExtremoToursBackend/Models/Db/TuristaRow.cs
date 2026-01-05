using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;
using System.Text.Json.Serialization;

namespace AplicacionFormularioExtremoToursBackend.Models.Db
{
    [Table("turista")]
    public class TuristaRow : BaseModel
    {
        [PrimaryKey("idTurista")]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public long? IdTurista { get; set; }


        [Column("nacionalidad")] public string? Nacionalidad { get; set; }
        [Column("documentoIdentidad")] public string? DocumentoIdentidad { get; set; }
        [Column("restriccionAlimento")] public string? RestriccionAlimento { get; set; }

        [Column("idPersona")] public long? IdPersona { get; set; }
        [Column("idReserva")] public long? IdReserva { get; set; }
    }
}
