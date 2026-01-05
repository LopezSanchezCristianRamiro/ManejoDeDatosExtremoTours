using System;
using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace AplicacionFormularioExtremoToursBackend.Models.Db
{
    // Models/Db/ReservaRow.cs
    [Table("reserva")]
    public class ReservaRow : BaseModel
    {
        [PrimaryKey("idReserva")]
        public long IdReserva { get; set; }

        [Column("contacto")] public string? Contacto { get; set; }
        [Column("nota")] public string? Nota { get; set; }
        [Column("total")] public decimal? Total { get; set; }
        [Column("hotel")] public string? Hotel { get; set; }
        [Column("estado")] public short? Estado { get; set; }

        // Respeta camelCase real de la BD
        [Column("fechaInicio")] public DateTime? FechaInicio { get; set; }
        [Column("fechaFin")] public DateTime? FechaFin { get; set; }

        [Column("idUsuario")] public long? IdUsuario { get; set; }

        // (si tu columna realmente se llama así, con esa ortografía)
        [Column("documentoURL")] public string? DocumentoURL { get; set; }
    }
}
