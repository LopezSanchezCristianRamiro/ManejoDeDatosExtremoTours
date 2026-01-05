// Models/Db/TuristaInsert.cs
using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace AplicacionFormularioExtremoToursBackend.Models.Db
{
    [Table("turista")]
    public class TuristaInsert : BaseModel
    {
        // OJO: aquí NO declaramos idTurista
        [Column("nacionalidad")] public string? Nacionalidad { get; set; }
        [Column("documentoIdentidad")] public string? DocumentoIdentidad { get; set; }
        [Column("restriccionAlimento")] public string? RestriccionAlimento { get; set; }
        [Column("idPersona")] public long IdPersona { get; set; }
        [Column("idReserva")] public long IdReserva { get; set; }
    }
}
