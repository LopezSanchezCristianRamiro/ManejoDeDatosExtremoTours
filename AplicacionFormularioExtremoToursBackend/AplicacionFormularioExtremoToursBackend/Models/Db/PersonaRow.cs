using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace AplicacionFormularioExtremoToursBackend.Models.Db
{
    [Table("persona")]
    public class PersonaRow : BaseModel
    {
        [PrimaryKey("idPersona")]
        public long IdPersona { get; set; }

        [Column("nombres")]
        public string? Nombres { get; set; }

        [Column("primerApellido")]
        public string? PrimerApellido { get; set; }

        [Column("segundoApellido")]
        public string? SegundoApellido { get; set; }

        [Column("ci")]
        public string? Ci { get; set; }
    }
}
